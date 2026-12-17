using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record SstChecklistInput(string? Name, string? Kind, string? Questions, bool EvidenceRequired, int Version = 0, Guid? Operation = null);
public readonly record struct SstChecklistSelection(Guid Id, int Version);
public sealed record SstChecklistView(SstChecklist Template, SstChecklistRevision Revision)
{
    public string Code => RecordCode.Format(Template.Number, "CL");
    public string[] Questions => JsonSerializer.Deserialize<string[]>(Revision.Questions) ?? [];
}

public sealed record SstInspectionInput
{
    public Guid? Establishment { get; init; }
    public Guid? Group { get; init; }
    public Guid? Checklist { get; init; }
    public Guid? Responsible { get; init; }
    public string? Kind { get; init; }
    public string? Location { get; init; }
    public DateOnly? Day { get; init; }
    public string? Deviation { get; init; }
    public Guid? DeviationCategory { get; init; }
    public string? ObservedEmployment { get; init; }
    public Guid? ObservedContractor { get; init; }
    public bool UpdateDeviationContext { get; init; }
    public Dictionary<int, string?>? Answers { get; init; }
    public int Version { get; init; }
    public Guid? Operation { get; init; }
    public bool Complete { get; init; }
}

public sealed record SstInspectionView
{
    public required SstInspection Record { get; init; }
    public string Employer { get; init; } = "";
    public string Establishment { get; init; } = "";
    public string? Group { get; init; }
    public string? DeviationCategory { get; init; }
    public string? DeviationParent { get; init; }
    public string? Contractor { get; init; }
    public string Code => RecordCode.Format(Record.Number, "IN");
    public string Situation => !Record.Active ? "Arquivada"
        : Record.Completed.HasValue ? Record.Deviation.Length > 0 ? "Desvio encontrado" : "Concluída"
        : Record.Day > SstTrainings.Today ? "Programada" : "Em andamento";
    public SstChecklistRevision? Checklist { get; init; }
    public string[] Questions => Checklist is null ? [] : JsonSerializer.Deserialize<string[]>(Checklist.Questions) ?? [];
    public Dictionary<int, string?> Answers => JsonSerializer.Deserialize<Dictionary<int, string?>>(Record.Answers) ?? [];
    public IReadOnlyList<SstEvidenceRow> Evidence { get; init; } = [];
}

public sealed record SstInspectionTotals(string Kind, int Total, int Open, int Deviations, int Clear, int Scheduled = 0);

public sealed partial class SstInspections(TonniDb db, SstStructure structure, SstPrevention prevention, Access access, AccessService audit,
    IObjectStore storage, FileVerification verifier)
{
    public const int PageSize = 25;
    public const string ScheduledFilter = "programadas";
    public static IReadOnlyList<string> Kinds { get; } = ["Checklist", "Visual", "Fotográfica"];
    public static IReadOnlyList<string> TemplateKinds { get; } = ["Inspeção de campo", "Inspeção visual", "Inspeção fotográfica"];
    public static IReadOnlyList<string> Answers { get; } = ["Sim", "Não", "Não se aplica"];
    private IQueryable<SstChecklist> Templates => Local(db.SstChecklists);
    private IQueryable<SstChecklistRevision> Revisions => Local(db.SstChecklistRevisions);
    internal IQueryable<SstInspection> Assigned => Local(db.SstInspections).Where(row => Administrator || row.ResponsibleId == access.User.Id);
    internal IQueryable<SstInspection> Visible => VisibleRows(db, access);
    private IQueryable<SstInspectionEvidence> Files => Local(db.SstInspectionEvidence);
    public bool Administrator => access.Unit.Administrator;
    public bool MayEdit(SstInspectionView view) => view.Record.Active && !view.Record.Completed.HasValue
        && (Administrator || view.Record.ResponsibleId == access.User.Id);
    public bool MayOpenAction(SstInspectionView view) => view.Record.Active && view.Record.Completed.HasValue && view.Record.Deviation.Length > 0
        && (Administrator || view.Record.ResponsibleId == access.User.Id);
    public void Require() => structure.Require();

    internal static IQueryable<SstInspection> VisibleRows(TonniDb db, Access access)
    {
        var company = access.CompanyId;
        var branch = access.BranchId;
        var actor = access.User.Id;
        var local = db.SstInspections.Where(row => row.CompanyId == company && row.BranchId == branch);
        if (access.Unit.Administrator) return local;
        return local.Where(row => row.ResponsibleId == actor || db.SstPreventionActions.Any(action => action.CompanyId == company
            && action.BranchId == branch && action.InspectionId == row.Id && action.ResponsibleId == actor && action.Active));
    }

    public async Task<IReadOnlyList<SstChecklistView>> ListChecklistsAsync(string? search, bool archived, int page, CancellationToken ct)
    {
        Require();
        var term = CompanyService.Text(search, "Busca", 150, false);
        var number = RecordCode.Parse(term, "CL");
        var query = from template in Templates.AsNoTracking()
                    join revision in Revisions.AsNoTracking() on new { Id = template.Id, template.Revision } equals new { Id = revision.ChecklistId, revision.Revision }
                    where template.Active != archived && (term == "" || (number.HasValue ? template.Number == number : template.Name.Contains(term) || template.Kind.Contains(term)))
                    orderby template.Name, template.Number
                    select new SstChecklistView(template, revision);
        var results = await query.Skip(Offset(page)).Take(PageSize).ToArrayAsync(ct);
        await AuditAsync(access.BranchId, "sst.checklist_listar", ct);
        return results;
    }

    public async Task<SstChecklistView> ChecklistAsync(Guid id, int? revision, CancellationToken ct)
    {
        Require();
        var template = await Templates.AsNoTracking().SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
        var pinned = await RevisionAsync(id, revision ?? template.Revision, ct);
        await AuditAsync(id, "sst.checklist_consultar", ct);
        return new(template, pinned);
    }

    public async Task<IReadOnlyList<int>> RevisionNumbersAsync(Guid id, CancellationToken ct)
    {
        Require();
        return await Revisions.Where(row => row.ChecklistId == id).OrderByDescending(row => row.Revision).Select(row => row.Revision).ToArrayAsync(ct);
    }

    public async Task<IReadOnlyList<SstChecklist>> TemplateOptionsAsync(CancellationToken ct)
    {
        Require();
        return await Templates.AsNoTracking().Where(row => row.Active).OrderBy(row => row.Kind).ThenBy(row => row.Name).ToArrayAsync(ct);
    }

    public async Task<IReadOnlyList<SstChoice>> GroupOptionsAsync(CancellationToken ct)
    {
        Require();
        var rows = await Local(db.SstGroups).AsNoTracking().Where(row => row.Active).OrderBy(row => row.Name).ToArrayAsync(ct);
        return rows.Select(row => new SstChoice(row.Id, $"{RecordCode.Format(row.SequenceNumber, "GH")} · {row.Name}", row.EstablishmentId)).ToArray();
    }

    public async Task<Guid> SaveChecklistAsync(Guid? id, SstChecklistInput input, CancellationToken ct)
    {
        Require();
        access.RequireAdmin();
        await LockAsync(ct);
        var operation = Operation(input.Operation);
        if (!id.HasValue && await Templates.Where(row => row.OperationId == operation).Select(row => (Guid?)row.Id).SingleOrDefaultAsync(ct) is Guid old)
            return old;
        var kind = Choice(input.Kind, TemplateKinds, "Selecione o tipo de checklist.");
        var name = CompanyService.Text(input.Name, "Nome do checklist", 150);
        var questions = ChecklistSpec.ParseQuestions(input.Questions);
        var template = id is Guid record ? await FindAsync(Templates, record, ct) : new SstChecklist { CompanyId = access.CompanyId,
            BranchId = access.BranchId, OperationId = operation, Kind = kind };
        if (id.HasValue)
        {
            CheckVersion(template, input.Version);
            if (template.Kind != kind) throw new InvalidData("O tipo é definido na criação do checklist.");
            var current = await RevisionAsync(template.Id, template.Revision, ct);
            if (current.Name == name && current.EvidenceRequired == input.EvidenceRequired &&
                (JsonSerializer.Deserialize<string[]>(current.Questions) ?? []).SequenceEqual(questions)) return template.Id;
            template.Version++;
            template.Revision++;
        }
        else
        {
            template.Number = await NextAsync(Templates.Select(row => (int?)row.Number), ct);
            db.SstChecklists.Add(template);
        }
        if (await Templates.AnyAsync(row => row.Id != template.Id && row.Kind == kind && row.Name == name, ct))
            throw new InvalidData("Já existe um checklist deste tipo com esse nome.");
        template.Name = name;
        db.SstChecklistRevisions.Add(new SstChecklistRevision { CompanyId = access.CompanyId, BranchId = access.BranchId, ChecklistId = template.Id,
            Revision = template.Revision, Name = name, Questions = JsonSerializer.Serialize(questions), EvidenceRequired = input.EvidenceRequired,
            Created = DateTimeOffset.UtcNow, Author = Author() });
        await AuditAsync(template.Id, "sst.checklist_publicar", ct);
        return template.Id;
    }

    public Task SetChecklistActiveAsync(Guid id, bool active, int version, CancellationToken ct) =>
        SetChecklistsActiveAsync([new(id, version)], active, ct);

    public async Task<int> SetChecklistsActiveAsync(SstChecklistSelection[]? selection, bool active, CancellationToken ct)
    {
        Require();
        access.RequireAdmin();
        if (selection is not { Length: >= 1 and <= PageSize } || selection.Any(item => item.Id == Guid.Empty || item.Version < 1))
            throw new InvalidData("Selecione de 1 a 25 checklists com a versão atual.");
        var ids = selection.Select(item => item.Id).ToArray();
        if (ids.Distinct().Count() != ids.Length)
            throw new InvalidData("A seleção contém checklists repetidos.");

        await LockAsync(ct);
        var templates = await Templates.Where(row => ids.Contains(row.Id)).ToDictionaryAsync(row => row.Id, ct);
        if (templates.Count != ids.Length) throw new MissingRecord();
        if (selection.Any(item => templates[item.Id].Version != item.Version))
            throw new ConcurrentEdit("A lista mudou. Confira os checklists antes de refazer a seleção.");

        var changed = templates.Values.Where(row => row.Active != active).ToArray();
        foreach (var template in changed)
        {
            template.Active = active;
            template.Version++;
            audit.Log(template.Id, active ? "sst.checklist_restaurar" : "sst.checklist_arquivar");
        }
        if (changed.Length > 0) await db.SaveChangesAsync(ct);
        return changed.Length;
    }

    public async Task<IReadOnlyList<SstInspectionView>> ListAsync(string? search, Guid? establishment, string? kind, string? state,
        bool archived, int page, CancellationToken ct, DateOnly? from = null, DateOnly? to = null)
    {
        Require();
        var rows = FilterState(Filtered(establishment, kind, archived, from, to), state);
        var term = CompanyService.Text(search, "Busca", 150, false);
        if (term.Length > 0)
        {
            var number = RecordCode.Parse(term, "IN");
            rows = number.HasValue ? rows.Where(row => row.Record.Number == number) : rows.Where(row => row.Record.Location.Contains(term) || row.Employer.Contains(term)
                || row.Establishment.Contains(term) || row.Record.Responsible.Contains(term) || row.Record.Deviation.Contains(term));
        }
        var result = await rows.OrderByDescending(row => row.Record.Number).Skip(Offset(page)).Take(PageSize).ToArrayAsync(ct);
        await AuditAsync(access.BranchId, "sst.inspecao_listar", ct);
        return result;
    }

    public async Task<IReadOnlyList<SstInspectionTotals>> TotalsAsync(Guid? establishment, DateOnly? from, DateOnly? to, CancellationToken ct)
    {
        Require();
        access.Require(Permission.Reports);
        var today = SstTrainings.Today;
        var rows = await Filtered(establishment, null, false, from, to).GroupBy(row => row.Record.Kind)
            .Select(batch => new SstInspectionTotals(batch.Key, batch.Count(), batch.Count(row => !row.Record.Completed.HasValue),
                batch.Count(row => row.Record.Completed.HasValue && row.Record.Deviation != ""),
                batch.Count(row => row.Record.Completed.HasValue && row.Record.Deviation == ""),
                batch.Count(row => !row.Record.Completed.HasValue && row.Record.Day > today))).ToArrayAsync(ct);
        await AuditAsync(access.BranchId, "sst.inspecao_painel", ct);
        return Kinds.Select(kind => rows.SingleOrDefault(item => item.Kind == kind) ?? new(kind, 0, 0, 0, 0)).ToArray();
    }

    private IQueryable<SstInspectionView> Filtered(Guid? establishment, string? kind, bool archived, DateOnly? from, DateOnly? to)
    {
        if (from is { Year: < 1000 } || to is { Year: < 1000 } || from.HasValue && to.HasValue && from > to)
            throw new InvalidData("Informe um período de inspeção válido.");
        var rows = Views().Where(row => row.Record.Active != archived);
        if (establishment.HasValue) rows = rows.Where(row => row.Record.EstablishmentId == establishment);
        if (!string.IsNullOrWhiteSpace(kind)) rows = rows.Where(row => row.Record.Kind == kind);
        if (from.HasValue) rows = rows.Where(row => row.Record.Day >= from);
        if (to.HasValue) rows = rows.Where(row => row.Record.Day <= to);
        return rows;
    }

    private static IQueryable<SstInspectionView> FilterState(IQueryable<SstInspectionView> rows, string? state)
    {
        var today = SstTrainings.Today;
        return state switch
        {
            ScheduledFilter => rows.Where(row => !row.Record.Completed.HasValue && row.Record.Day > today),
            "em-andamento" => rows.Where(row => !row.Record.Completed.HasValue),
            "desvios" => rows.Where(row => row.Record.Completed.HasValue && row.Record.Deviation != ""),
            "concluidas" => rows.Where(row => row.Record.Completed.HasValue),
            "sem-desvio" => rows.Where(row => row.Record.Completed.HasValue && row.Record.Deviation == ""),
            _ => rows
        };
    }

    public async Task<SstInspectionView> ReadAsync(Guid id, CancellationToken ct)
    {
        Require();
        var view = await Views().SingleOrDefaultAsync(row => row.Record.Id == id, ct) ?? throw new MissingRecord();
        var template = view.Record.ChecklistId is Guid checklist && view.Record.ChecklistRevision is int revision ? await RevisionAsync(checklist, revision, ct) : null;
        var files = await Files.Where(row => row.InspectionId == id).OrderBy(row => row.Created).ThenBy(row => row.Id)
            .Select(row => new SstEvidenceRow(row.Id, row.Name, row.Author, row.Created)).ToArrayAsync(ct);
        await AuditAsync(id, "sst.inspecao_consultar", ct);
        return view with { Checklist = template, Evidence = files };
    }

    private IQueryable<SstInspectionView> Views() => from row in Visible.AsNoTracking()
        join establishment in Local(db.SstEstablishments) on row.EstablishmentId equals establishment.Id
        join unit in Local(db.ClientUnits) on establishment.ClientUnitId equals unit.Id
        join client in db.Clients on unit.ClientId equals client.Id
        join exposure in Local(db.SstGroups) on row.GroupId equals (Guid?)exposure.Id into exposureGroups
        from exposure in exposureGroups.DefaultIfEmpty()
        join category in Local(db.SstDeviationCategories) on row.DeviationCategoryId equals (Guid?)category.Id into categories
        from category in categories.DefaultIfEmpty()
        join parent in Local(db.SstDeviationCategories) on category.ParentId equals (Guid?)parent.Id into parents
        from parent in parents.DefaultIfEmpty()
        join contractor in Local(db.ClientUnits) on row.ObservedContractorId equals (Guid?)contractor.Id into contractors
        from contractor in contractors.DefaultIfEmpty()
        join contractorClient in db.Clients on contractor.ClientId equals contractorClient.Id into contractorClients
        from contractorClient in contractorClients.DefaultIfEmpty()
        select new SstInspectionView { Record = row, Employer = client.Name, Establishment = establishment.Name, Group = exposure.Name,
            DeviationCategory = category.Name, DeviationParent = parent.Name, Contractor = contractorClient.Name };

    private async Task<SstChecklistRevision> RevisionAsync(Guid checklist, int revision, CancellationToken ct) =>
        await Revisions.AsNoTracking().SingleOrDefaultAsync(row => row.ChecklistId == checklist && row.Revision == revision, ct) ?? throw new MissingRecord();

    private IQueryable<T> Local<T>(DbSet<T> set) where T : class, IBranchRecord => set.Where(row => row.CompanyId == access.CompanyId && row.BranchId == access.BranchId);

    private static async Task<T> FindAsync<T>(IQueryable<T> rows, Guid id, CancellationToken ct) where T : class, ISstActiveRecord =>
        await rows.SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();

    private static int Offset(int page) => (Math.Clamp(page, 1, 10000) - 1) * PageSize;
    private static Guid Operation(Guid? operation) => operation is Guid id && id != Guid.Empty ? id : Guid.NewGuid();
    private string Author() => access.User.Name[..Math.Min(150, access.User.Name.Length)];
    private static string Choice(string? value, IReadOnlyList<string> options, string error) => value is not null && options.Contains(value) ? value : throw new InvalidData(error);

    private static void CheckVersion(ISstActiveRecord row, int version)
    {
        if (row.Version != version) throw new ConcurrentEdit();
        if (!row.Active) throw new InvalidData("Restaure o registro antes de editar.");
    }

    private static async Task<ushort> NextAsync(IQueryable<int?> numbers, CancellationToken ct)
    {
        var next = (await numbers.MaxAsync(ct) ?? 0) + 1;
        if (next > ushort.MaxValue) throw new InvalidData("A sequência de registros da filial atingiu o limite.");
        return (ushort)next;
    }

    private async Task LockAsync(CancellationToken ct)
    {
        if (!await DbScope.LockActiveBranchAsync(db, access.CompanyId, access.BranchId, ct)) throw new MissingRecord();
    }

    private async Task AuditAsync(Guid id, string action, CancellationToken ct)
    {
        audit.Log(id, action);
        await db.SaveChangesAsync(ct);
    }
}
