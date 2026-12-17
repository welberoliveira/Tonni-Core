using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record SecurityChecklistInput(string Name, string SystemKind, string? Questions, bool RequirePhoto, bool RequireSignature,
    int Version = 0, string? Description = null, SecurityChecklistItem[]? Items = null);

public sealed record SecurityChecklistItem(string Question, string Kind, bool Required, string[]? Options = null)
{
    public static IReadOnlyDictionary<string, string> Types { get; } = new Dictionary<string, string>
    {
        ["answer"] = "Sim, Não ou Não se aplica", ["decimal"] = "Número", ["textarea"] = "Texto", ["select"] = "Seleção"
    };

    public static SecurityChecklistItem Standard(string question) => new(question, "answer", true);

    internal SecurityChecklistItem Normalize()
    {
        var question = CompanyService.Text(Question, "Descrição da pergunta", 180);
        if (question.Contains('\n') || question.Contains('\r')) throw new InvalidData("Informe cada pergunta em uma única linha.");
        if (Kind is not ("answer" or "decimal" or "textarea" or "select")) throw new InvalidData("Selecione um tipo de resposta válido.");
        if (Kind != "select")
        {
            if (Options is { Length: > 0 }) throw new InvalidData("Informe opções somente nas perguntas do tipo Seleção.");
            return this with { Question = question, Options = null };
        }

        if (Options is not { Length: >= 2 and <= 12 }) throw new InvalidData("Informe de 2 a 12 opções de resposta para " + question + ".");
        var options = Options.Select(option => CompanyService.Text(option, "Opção de resposta", 120)).ToArray();
        if (options.Any(option => option.Contains('\n') || option.Contains('\r')) ||
            options.Distinct(StringComparer.OrdinalIgnoreCase).Count() != options.Length)
            throw new InvalidData("Informe opções diferentes, uma por linha, para " + question + ".");
        return this with { Question = question, Options = options };
    }
}

internal sealed record SecurityChecklistDefinition(string? Description, SecurityChecklistItem[] Items)
{
    internal static SecurityChecklistDefinition Read(SecurityChecklistRevision row) => row.Definition is { } json
        ? JsonSerializer.Deserialize<SecurityChecklistDefinition>(json)!
        : new(null, (JsonSerializer.Deserialize<string[]>(row.Questions) ?? []).Select(SecurityChecklistItem.Standard).ToArray());

    internal static SecurityChecklistDefinition FromInput(SecurityChecklistInput input, SecurityChecklistRevision? previous)
    {
        var description = CompanyService.Text(input.Description, "Descrição do modelo", 500, false);
        if (input.Items is null)
        {
            var questions = ChecklistSpec.ParseQuestions(input.Questions);
            if (previous?.Definition is null)
                return new(description.Length == 0 ? null : description, questions.Select(SecurityChecklistItem.Standard).ToArray());
            var current = Read(previous);
            if (!questions.SequenceEqual(current.Items.Select(item => item.Question)))
                throw new InvalidData("Envie os itens com tipo e obrigatoriedade para alterar as perguntas deste modelo.");
            return current with { Description = input.Description is null ? current.Description : description.Length == 0 ? null : description };
        }

        if (input.Items.Length is < 1 or > 20 || input.Items.Any(item => item is null))
            throw new InvalidData("Informe de 1 a 20 perguntas no checklist.");
        var items = input.Items.Select(item => item.Normalize()).ToArray();
        var labels = items.Select(item => item.Question).ToArray();
        if (labels.Distinct(StringComparer.OrdinalIgnoreCase).Count() != labels.Length)
            throw new InvalidData("Informe perguntas diferentes no checklist.");
        if (!string.IsNullOrWhiteSpace(input.Questions) && !ChecklistSpec.ParseQuestions(input.Questions).SequenceEqual(labels))
            throw new InvalidData("As perguntas e os itens enviados precisam coincidir.");
        return new(description.Length == 0 ? null : description, items);
    }

    internal string? Store() => Description is null && Items.All(item => item.Kind == "answer" && item.Required)
        ? null : JsonSerializer.Serialize(this);
}

public sealed record ChecklistSpec(string Name, int Revision, SecurityChecklistItem[] Items, bool RequirePhoto, bool RequireSignature, string? Description)
{
    public string[] Questions => Items.Select(item => item.Question).ToArray();
    public Field[] Fields => Items.Select((item, index) => new Field("item_" + (index + 1), item.Question, item.Kind, item.Required, item.Options)).ToArray();
    public static ChecklistSpec Read(SecurityChecklistRevision row)
    {
        var definition = SecurityChecklistDefinition.Read(row);
        return new(row.Name, row.Revision, definition.Items, row.RequirePhoto, row.RequireSignature, definition.Description);
    }

    internal static string[] ParseQuestions(string? input)
    {
        var text = CompanyService.Text(input, "Perguntas", 5000);
        var questions = text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (questions.Length is < 1 or > 20 || questions.Any(question => question.Length > 180)
            || questions.Distinct(StringComparer.OrdinalIgnoreCase).Count() != questions.Length)
            throw new InvalidData("Informe de 1 a 20 perguntas diferentes, com até 180 caracteres por linha.");
        return questions;
    }
}
public sealed record SecurityChecklistRow
{
    public required SecurityChecklist Template { get; init; }
    public required SecurityChecklistRevision Revision { get; init; }
    public ChecklistSpec Spec => ChecklistSpec.Read(Revision);
    public string? Author { get; init; }
}

public sealed class SecurityChecklists(TonniDb db, Access access, AccessService audit, SecurityOperations security)
{
    private IQueryable<SecurityChecklist> Templates => db.SecurityChecklists.Where(item => item.CompanyId == access.CompanyId && item.BranchId == access.BranchId);
    private IQueryable<SecurityChecklistRevision> Revisions => db.SecurityChecklistRevisions.Where(item => item.CompanyId == access.CompanyId && item.BranchId == access.BranchId);

    private IQueryable<SecurityChecklistRow> Rows() => from template in Templates.AsNoTracking()
        join revision in Revisions.AsNoTracking() on new { Id = template.Id, Rev = template.CurrentRevision } equals new { Id = revision.ChecklistId, Rev = revision.Revision }
        join account in db.Accounts.AsNoTracking() on revision.AuthorId equals account.Id into authors
        from account in authors.DefaultIfEmpty()
        select new SecurityChecklistRow { Template = template, Revision = revision, Author = account == null ? null : account.Name };

    public async Task<IReadOnlyList<SecurityChecklistRow>> ListAsync(string? search, bool archived, int offset, int count, CancellationToken ct)
    {
        security.Require();
        var query = Rows().Where(item => item.Template.Active != archived);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            query = query.Where(item => item.Template.Name.Contains(term) || item.Template.SystemKind.Contains(term));
        }
        return await query.OrderBy(item => item.Template.Name).ThenBy(item => item.Template.Id).Skip(offset).Take(count).ToListAsync(ct);
    }

    public async Task<SecurityChecklistRow> GetAsync(Guid id, int? revision, CancellationToken ct)
    {
        security.Require();
        var template = await Templates.AsNoTracking().SingleOrDefaultAsync(item => item.Id == id, ct) ?? throw new MissingRecord();
        return await (from row in Revisions.AsNoTracking()
                      join account in db.Accounts.AsNoTracking() on row.AuthorId equals account.Id into authors
                      from account in authors.DefaultIfEmpty()
                      where row.ChecklistId == id && row.Revision == (revision ?? template.CurrentRevision)
                      select new SecurityChecklistRow { Template = template, Revision = row, Author = account == null ? null : account.Name })
            .SingleOrDefaultAsync(ct) ?? throw new MissingRecord();
    }

    public async Task<IReadOnlyList<int>> RevisionNumbersAsync(Guid id, CancellationToken ct)
    {
        security.Require();
        return await Revisions.AsNoTracking().Where(item => item.ChecklistId == id).OrderByDescending(item => item.Revision)
            .Select(item => item.Revision).ToListAsync(ct);
    }

    public async Task<IReadOnlyList<SecurityChecklist>> OptionsAsync(CancellationToken ct)
    {
        security.Require(admin: true);
        return await Templates.AsNoTracking().Where(item => item.Active).OrderBy(item => item.Name).ThenBy(item => item.Id).ToListAsync(ct);
    }

    public async Task<Guid> SaveAsync(Guid? id, SecurityChecklistInput input, CancellationToken ct)
    {
        security.Require(admin: true);
        await LockAsync(ct);
        if (!SecurityOperations.Kinds.Contains(input.SystemKind)) throw new InvalidData("Selecione o tipo de sistema do modelo.");
        var name = CompanyService.Text(input.Name, "Nome do modelo", 150);
        var template = id.HasValue ? await FindAsync(id.Value, ct) : new SecurityChecklist { CompanyId = access.CompanyId, BranchId = access.BranchId,
            SystemKind = input.SystemKind };
        SecurityChecklistRevision? previous = null;
        if (id.HasValue)
        {
            if (template.Version != input.Version) throw new ConcurrentEdit();
            if (!template.Active) throw new InvalidData("Restaure o modelo antes de publicar uma revisão.");
            if (template.SystemKind != input.SystemKind) throw new InvalidData("O tipo de sistema é definido na criação do modelo.");
            previous = await Revisions.SingleAsync(item => item.ChecklistId == id && item.Revision == template.CurrentRevision, ct);
        }
        var definition = SecurityChecklistDefinition.FromInput(input, previous);
        var questions = definition.Items.Select(item => item.Question).ToArray();
        var stored = definition.Store();
        if (previous is not null)
        {
            var prior = SecurityChecklistDefinition.Read(previous);
            if (template.Name == name && prior.Items.Select(item => item.Question).SequenceEqual(questions) && prior.Store() == stored
                && previous.RequirePhoto == input.RequirePhoto && previous.RequireSignature == input.RequireSignature) return template.Id;
            template.CurrentRevision++;
            template.Version++;
        }
        else db.SecurityChecklists.Add(template);
        template.Name = name;
        db.SecurityChecklistRevisions.Add(new SecurityChecklistRevision { CompanyId = template.CompanyId, BranchId = template.BranchId,
            ChecklistId = template.Id, AuthorId = access.User.Id, Revision = template.CurrentRevision, Name = name,
            Questions = JsonSerializer.Serialize(questions), Definition = stored, RequirePhoto = input.RequirePhoto,
            RequireSignature = input.RequireSignature, Published = DateTimeOffset.UtcNow });
        audit.Log(template.Id, "seguranca.checklist_publicar");
        await db.SaveChangesAsync(ct);
        return template.Id;
    }

    public async Task SetActiveAsync(Guid id, bool active, int version, CancellationToken ct)
    {
        security.Require(admin: true);
        await LockAsync(ct);
        var template = await FindAsync(id, ct);
        if (template.Version != version) throw new ConcurrentEdit();
        if (template.Active == active) return;
        if (!active && await DbScope.ActivePlansForChecklistAsync(db, access.CompanyId, access.BranchId, id, ct))
            throw new InvalidData("Arquive ou atualize os planos ativos vinculados a este modelo antes de arquivá-lo.");
        template.Active = active;
        template.Version++;
        audit.Log(id, active ? "seguranca.checklist_restaurar" : "seguranca.checklist_arquivar");
        await db.SaveChangesAsync(ct);
    }

    public Task<SecurityChecklistRevision> SnapshotAsync(Guid id, string systemKind, CancellationToken ct)
    {
        security.Require(admin: true);
        return SnapshotAsync(db, access, id, systemKind, ct);
    }

    internal static async Task<SecurityChecklistRevision> SnapshotAsync(TonniDb db, Access access, Guid id, string systemKind, CancellationToken ct)
    {
        var number = await DbScope.ActiveChecklistRevisionAsync(db, access.CompanyId, access.BranchId, id, ct)
            ?? throw new InvalidData("Selecione um modelo de checklist ativo nesta filial.");
        var template = await db.SecurityChecklists.AsNoTracking().SingleOrDefaultAsync(item =>
            item.CompanyId == access.CompanyId && item.BranchId == access.BranchId && item.Id == id, ct) ?? throw new MissingRecord();
        if (template.SystemKind != systemKind) throw new InvalidData("Selecione um checklist para o tipo de sistema da visita.");
        return await db.SecurityChecklistRevisions.AsNoTracking().SingleOrDefaultAsync(item => item.CompanyId == access.CompanyId
            && item.BranchId == access.BranchId && item.ChecklistId == id && item.Revision == number, ct)
            ?? throw new ConcurrentEdit("O modelo foi alterado. Recarregue o formulário e tente novamente.");
    }

    private async Task<SecurityChecklist> FindAsync(Guid id, CancellationToken ct) => await Templates.SingleOrDefaultAsync(item => item.Id == id, ct) ?? throw new MissingRecord();

    private async Task LockAsync(CancellationToken ct)
    {
        if (!await DbScope.LockActiveBranchAsync(db, access.CompanyId, access.BranchId, ct)) throw new MissingRecord();
    }
}
