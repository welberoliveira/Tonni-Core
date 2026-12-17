using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record ClimateProcedureSection(string Title, string[] Steps);
public sealed record ClimateProcedureInput(Guid Operation, int Version, string Name, string Service, string Kind,
    string? Source, string? Instructions, ClimateProcedureSection[] Sections, bool RequirePhoto);
public sealed record ClimateProcedureChoice(Guid Id, string Name, string Service, string Kind);
public sealed record ClimateProcedureEntry
{
    public required ClimateProcedure Template { get; init; }
    public required ClimateProcedureRevision Revision { get; init; }
}
public sealed record ClimateProcedureSpec(Guid ProcedureId, int Revision, string Name, string Service, string Kind,
    string Source, string Instructions, ClimateProcedureSection[] Sections, bool RequirePhoto)
{
    public string Summary => $"{Name} · {Service} · revisão {Revision}" + (Instructions.Length == 0 ? "" : "\n" + Instructions);
    public Field[] Fields => Sections.SelectMany(section => section.Steps.Select(step => (section.Title, Step: step)))
        .Select((step, index) => new Field("procedimento_" + (index + 1), step.Step, "answer", Group: step.Title)).ToArray();

    public Stage Apply(Stage stage) => stage.Key == "ordens"
        ? stage with { Fields = [.. stage.Fields, .. Fields], PhotoRequired = stage.PhotoRequired || RequirePhoto } : stage;

    public static ClimateProcedureSpec Read(ClimateProcedureRevision row) => new(row.ProcedureId, row.Revision, row.Name,
        row.Service, row.Kind, row.Source, row.Instructions, JsonSerializer.Deserialize<ClimateProcedureSection[]>(row.Sections) ?? [], row.RequirePhoto);
}

public sealed class ClimateProcedures(TonniDb db, Access access, AccessService audit, Product product)
{
    public static string[] Kinds { get; } = ["Corretiva", "Preventiva"];

    public void Require(bool manage = false)
    {
        if (product.Slug != "climatizacao") throw new MissingRecord();
        access.Require(Permission.Operations);
        if (manage) access.RequireAdmin();
    }

    public bool CanManage => access.Unit.Administrator;

    private static IQueryable<ClimateProcedureEntry> Rows(TonniDb db, Guid company, Guid branch) =>
        from item in db.ClimateProcedures.AsNoTracking()
        where item.CompanyId == company && item.BranchId == branch
        join revision in db.ClimateProcedureRevisions.AsNoTracking()
            on new { item.CompanyId, item.BranchId, Id = item.Id } equals new { revision.CompanyId, revision.BranchId, Id = revision.ProcedureId }
        select new ClimateProcedureEntry { Template = item, Revision = revision };

    private IQueryable<ClimateProcedureEntry> Local() => Rows(db, access.CompanyId, access.BranchId);

    public async Task<IReadOnlyList<ClimateProcedureEntry>> ListAsync(string? term, string? kind, bool archived, int page, int size, CancellationToken ct)
    {
        Require();
        var search = CompanyService.Text(term, "Busca", 120, false);
        var query = Local().Where(row => !row.Template.FromMaintenancePlan && row.Template.Active != archived && row.Template.CurrentRevision == row.Revision.Revision);
        if (search.Length > 0) query = query.Where(row => row.Revision.Name.Contains(search) || row.Revision.Service.Contains(search));
        if (Kinds.Contains(kind)) query = query.Where(row => row.Revision.Kind == kind);
        size = Math.Clamp(size, 1, 100);
        var rows = await query.OrderBy(row => row.Revision.Name).ThenBy(row => row.Template.Id)
            .Skip((Math.Clamp(page, 1, 10000) - 1) * size).Take(size).ToListAsync(ct);
        return rows;
    }

    public async Task<ClimateProcedureEntry> GetAsync(Guid id, int? revision, CancellationToken ct)
    {
        Require();
        return await Local().SingleOrDefaultAsync(row => row.Template.Id == id
            && row.Revision.Revision == (revision ?? row.Template.CurrentRevision), ct) ?? throw new MissingRecord();
    }

    public async Task<IReadOnlyList<int>> HistoryAsync(Guid id, CancellationToken ct)
    {
        Require();
        return await Local().Where(row => row.Template.Id == id).OrderByDescending(row => row.Revision.Revision)
            .Select(row => row.Revision.Revision).ToListAsync(ct);
    }

    public async Task<IReadOnlyList<ClimateProcedureChoice>> ChoicesAsync(string? kind, CancellationToken ct)
    {
        Require();
        return await Local().Where(row => !row.Template.FromMaintenancePlan && row.Template.Active && row.Template.CurrentRevision == row.Revision.Revision
                && (kind == null || row.Revision.Kind == kind))
            .OrderBy(row => row.Revision.Name).ThenBy(row => row.Template.Id)
            .Select(row => new ClimateProcedureChoice(row.Template.Id, row.Revision.Name, row.Revision.Service, row.Revision.Kind)).ToListAsync(ct);
    }

    public async Task<Guid> SaveAsync(Guid? id, ClimateProcedureInput input, CancellationToken ct)
    {
        await LockAsync(ct);
        var key = id ?? input.Operation;
        if (key == Guid.Empty) throw new InvalidData("Reabra o formulário do procedimento.");
        var name = CompanyService.Text(input.Name, "Nome do procedimento", 120);
        var service = CompanyService.Text(input.Service, "Serviço vinculado", 120);
        if (!Kinds.Contains(input.Kind)) throw new InvalidData("Escolha o tipo de manutenção.");
        var source = CompanyService.Text(input.Source, "Fonte", 150, false);
        var instructions = CompanyService.Text(input.Instructions, "Instruções", 1100, false);
        var sections = ValidateSections(input.Sections);
        var row = await db.ClimateProcedures.SingleOrDefaultAsync(row => row.CompanyId == access.CompanyId
            && row.BranchId == access.BranchId && row.Id == key, ct);
        if (row is null)
        {
            if (id.HasValue) throw new MissingRecord();
            row = new() { Id = key, CompanyId = access.CompanyId, BranchId = access.BranchId };
            db.ClimateProcedures.Add(row);
        }
        else
        {
            if (row.FromMaintenancePlan) throw new InvalidData("As instruções são fixadas pela revisão do plano.");
            var old = (await GetAsync(key, null, ct)).Revision;
            if (old.Kind != input.Kind) throw new InvalidData("O tipo de manutenção é definido no cadastro do procedimento.");
            var same = row.Active && old.Name == name && old.Service == service && old.Source == source
                && old.Instructions == instructions && old.RequirePhoto == input.RequirePhoto
                && JsonSerializer.Serialize(ClimateProcedureSpec.Read(old).Sections) == sections;
            if (!id.HasValue) return same ? key : throw new ConcurrentEdit("Este cadastro já foi utilizado.");
            if (row.Version != input.Version || !row.Active) throw new ConcurrentEdit();
            if (same) return key;
            row.CurrentRevision++;
            row.Version++;
        }
        db.ClimateProcedureRevisions.Add(new() { CompanyId = row.CompanyId, BranchId = row.BranchId, ProcedureId = key,
            Revision = row.CurrentRevision, Name = name, Service = service, Kind = input.Kind, Source = source, Instructions = instructions,
            Sections = sections, RequirePhoto = input.RequirePhoto, AuthorId = access.User.Id, Published = DateTimeOffset.UtcNow });
        audit.Log(key, "clima.procedimento_publicar");
        await db.SaveChangesAsync(ct);
        return key;
    }

    public async Task SetActiveAsync(Guid id, int version, bool active, CancellationToken ct)
    {
        await LockAsync(ct);
        var row = await db.ClimateProcedures.SingleOrDefaultAsync(row => row.CompanyId == access.CompanyId
            && row.BranchId == access.BranchId && row.Id == id, ct) ?? throw new MissingRecord();
        if (row.FromMaintenancePlan) throw new InvalidData("A situação destas instruções acompanha a aplicação do plano.");
        if (row.Version != version) throw new ConcurrentEdit();
        if (row.Active == active) return;
        if (!active && await db.ClimateRoutines.AnyAsync(routine => routine.CompanyId == row.CompanyId && routine.BranchId == row.BranchId
                && routine.Active && routine.ProcedureId == id, ct))
            throw new InvalidData("Atualize ou arquive as rotinas ativas cadastradas com este procedimento.");
        row.Active = active;
        row.Version++;
        audit.Log(id, active ? "clima.procedimento_restaurar" : "clima.procedimento_arquivar");
        await db.SaveChangesAsync(ct);
    }

    internal static async Task<ClimateProcedureRevision> CurrentAsync(TonniDb db, Guid company, Guid branch, Guid procedure,
        string? kind, CancellationToken ct) => await Rows(db, company, branch)
        .Where(row => row.Template.Id == procedure && row.Template.Active && row.Template.CurrentRevision == row.Revision.Revision
            && (kind == null || row.Revision.Kind == kind)).Select(row => row.Revision).SingleOrDefaultAsync(ct)
        ?? throw new InvalidData("Escolha um procedimento ativo do tipo de manutenção indicado nesta filial.");

    internal static async Task<ClimateProcedureSpec?> ForOrderAsync(TonniDb db, WorkOrder order, CancellationToken ct)
    {
        var row = await (from link in db.ClimateOrderProcedures.AsNoTracking()
                         where link.CompanyId == order.CompanyId && link.BranchId == order.BranchId && link.OrderId == order.Id
                         join revision in db.ClimateProcedureRevisions.AsNoTracking()
                            on new { link.CompanyId, link.BranchId, Id = link.RevisionId } equals new { revision.CompanyId, revision.BranchId, Id = revision.Id }
                         select revision).SingleOrDefaultAsync(ct);
        return row is null ? null : ClimateProcedureSpec.Read(row);
    }

    private async Task LockAsync(CancellationToken ct)
    {
        Require(true);
        if (!await DbScope.LockActiveBranchAsync(db, access.CompanyId, access.BranchId, ct)) throw new MissingRecord();
    }

    private static string ValidateSections(ClimateProcedureSection[]? sections)
    {
        if (sections is null || sections.Length is < 1 or > 8 || sections.Any(section => section is null))
            throw new InvalidData("Informe de 1 a 8 seções.");
        var prepared = sections.Select(section => new ClimateProcedureSection(
            CompanyService.Text(section.Title, "Título da seção", 60),
            ChecklistSpec.ParseQuestions(string.Join('\n', section.Steps ?? [])))).ToArray();
        if (prepared.Sum(section => section.Steps.Length) > 24) throw new InvalidData("Informe até 24 passos ao todo.");
        return JsonSerializer.Serialize(prepared);
    }
}
