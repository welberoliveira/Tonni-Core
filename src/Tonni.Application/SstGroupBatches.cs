using System.Data;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record SstGroupBatchInput(string? Action, Guid[]? Groups, Guid[]? Items);
public sealed record SstGroupBatchOptions(IReadOnlyList<SstChoice> Groups, IReadOnlyList<SstChoice> Items);
public sealed record SstGroupBatchChange(string Group, string Establishment, string Change);
public sealed record SstGroupBatchPreview(IReadOnlyList<SstGroupBatchChange> Changes, string Token);

public sealed partial class SstGroupBatches(TonniDb db, SstStructure structure, SstPrevention prevention, Access access, AccessService audit,
    IDataProtectionProvider protection)
{
    public const string Copy = "copiar";
    public const string AddRisks = "inserir-riscos";
    public const string RemoveRisks = "remover-riscos";
    public const string AddRoles = "inserir-funcoes";
    public const string RemoveRoles = "remover-funcoes";
    public const int MaxGroups = 20;
    public const int MaxItems = 20;
    public const int MaxDestinations = 5;
    private const string AuditAction = "sst.ghe_lote_confirmar";
    private readonly ITimeLimitedDataProtector _tokens = protection.CreateProtector("Tonni.Sst.Ghe.Lote.v1").ToTimeLimitedDataProtector();
    private Guid Company => access.CompanyId;
    private Guid Branch => access.BranchId;

    public IReadOnlyDictionary<string, string> Actions()
    {
        structure.Require(SstStructure.Groups);
        var actions = new Dictionary<string, string>
        {
            [Copy] = "Copiar GHE",
            [AddRisks] = "Inserir riscos",
            [AddRoles] = "Inserir funções",
            [RemoveRoles] = "Remover funções"
        };
        if (access.Unit.Administrator) actions.Add(RemoveRisks, "Arquivar riscos");
        return actions;
    }

    private sealed record SelectedGroup(SstGroup Record, string Site, Guid[] Roles, WorkerLink[] Workers);
    private sealed record WorkerLink(Guid Group, Guid Worker, Guid Role);
    private sealed record Edit(SelectedGroup Group, SstRole[]? Roles, SstRisk[]? Risks);
    private sealed record Plan(Edit[] Edits, CopyTarget[] Copies, SstGroupBatchChange[] Changes);
    private sealed record Token(Guid Operation, Guid Company, Guid Branch, Guid Actor, SstGroupBatchInput Input, string Stamp);

    public async Task<SstGroupBatchOptions> OptionsAsync(SstGroupBatchInput input, string? search, CancellationToken ct)
    {
        var action = RequireAction(input.Action);
        var groups = await GroupsAsync(input.Groups, ct);
        IReadOnlyList<SstChoice> items = action switch
        {
            Copy => await CopyDestinationsAsync(groups, ct),
            AddRoles or RemoveRoles => (await EligibleRolesAsync(action, groups, ct))
                .Select(row => new SstChoice(row.Id, $"{row.Sector} · {row.Name}")).ToArray(),
            _ => (await RiskChoicesAsync(action, groups, search, ct))
                .Select(row => new SstChoice(row.Id, $"{row.Category} · {row.Hazard}")).ToArray()
        };
        return new(groups.Select(group => new SstChoice(group.Record.Id, $"{group.Site} · {group.Record.Name}")).ToArray(), items);
    }

    public async Task<SstGroupBatchPreview> PreviewAsync(SstGroupBatchInput input, CancellationToken ct)
    {
        var plan = await PlanAsync(input, ct);
        var token = new Token(Guid.NewGuid(), Company, Branch, access.User.Id, input, Stamp(plan));
        return new(plan.Changes, _tokens.Protect(JsonSerializer.Serialize(token), TimeSpan.FromMinutes(30)));
    }

    public async Task<int> ConfirmAsync(string? preview, CancellationToken ct)
    {
        structure.Require(SstStructure.Groups);
        var token = Open(preview);
        if (token.Company != Company || token.Branch != Branch || token.Actor != access.User.Id) throw new MissingRecord();
        var action = RequireAction(token.Input.Action);
        await using var own = db.Database.CurrentTransaction is null
            ? await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct) : null;
        if (!await DbScope.LockActiveBranchAsync(db, Company, Branch, ct)) throw new MissingRecord();
        var previous = await Local(db.Audit).AsNoTracking().Where(row => row.EntityId == token.Operation
            && row.ActorId == token.Actor && row.Action == AuditAction).Select(row => row.Detail).SingleOrDefaultAsync(ct);
        if (previous is not null) return int.Parse(previous.Split('|', 2)[0], System.Globalization.CultureInfo.InvariantCulture);
        Plan plan;
        try { plan = await PlanAsync(token.Input, ct); }
        catch (InvalidData) { throw new ConcurrentEdit("Os vínculos mudaram desde a prévia. Revise a seleção e gere outra prévia."); }
        if (Stamp(plan) != token.Stamp) throw new ConcurrentEdit("Os cadastros mudaram desde a prévia. Confira a nova seleção.");

        if (action == Copy) await CopyAsync(plan.Copies, ct);
        foreach (var edit in plan.Edits)
        {
            var group = edit.Group.Record;
            if (edit.Roles is { } roles)
                await structure.SaveAsync(SstStructure.Groups, group.Id, GroupForm(group) with
                {
                    Workers = edit.Group.Workers.Select(link => link.Worker).ToArray(), Roles = roles.Select(role => role.Id).ToArray()
                }, ct);
            foreach (var risk in edit.Risks ?? [])
            {
                if (action == AddRisks) await CreateRiskAsync(group.Id, risk, ct);
                else await prevention.SetActiveAsync(SstPrevention.Risks, risk.Id, risk.Version, false, ct);
            }
        }
        var count = plan.Changes.Length;
        audit.Log(token.Operation, AuditAction, detail: $"{count}|{action}");
        await db.SaveChangesAsync(ct);
        if (own is not null) await own.CommitAsync(ct);
        return count;
    }

    private async Task<Plan> PlanAsync(SstGroupBatchInput input, CancellationToken ct)
    {
        var action = RequireAction(input.Action);
        var selected = (input.Items ?? []).Distinct().Order().ToArray();
        var maxItems = action == Copy ? MaxDestinations : MaxItems;
        if (selected.Length is < 1 || selected.Length > maxItems || selected.Contains(Guid.Empty))
            throw new InvalidData($"Selecione de 1 a {maxItems} itens para a ação.");
        var groups = await GroupsAsync(input.Groups, ct);
        if (action == Copy) return await PlanCopiesAsync(groups, selected, ct);
        return action is AddRoles or RemoveRoles
            ? await PlanRolesAsync(action, groups, selected, ct)
            : await PlanRisksAsync(action, groups, selected, ct);
    }

    private async Task<Plan> PlanRolesAsync(string action, SelectedGroup[] groups, Guid[] selected, CancellationToken ct)
    {
        var available = await RolesAsync(groups, ct);
        var eligible = EligibleRoles(action, groups, available);
        var keys = eligible.Where(row => selected.Contains(row.Id)).Select(RoleKey).ToHashSet();
        if (keys.Count != selected.Length) throw new InvalidData("Escolha as funções disponíveis para a seleção.");
        var edits = new List<Edit>();
        var changes = new List<SstGroupBatchChange>();
        foreach (var group in groups)
        {
            var existing = available.Where(row => group.Roles.Contains(row.Id)).ToArray();
            var matching = available.Where(row => row.EstablishmentId == group.Record.EstablishmentId && keys.Contains(RoleKey(row))).ToArray();
            var result = action == AddRoles ? existing.UnionBy(matching, row => row.Id).ToArray()
                : existing.Where(row => !keys.Contains(RoleKey(row))).ToArray();
            var changed = action == AddRoles ? matching.Where(row => !group.Roles.Contains(row.Id)).ToArray()
                : existing.Where(row => keys.Contains(RoleKey(row))).ToArray();
            if (changed.Length == 0) continue;
            if (existing.Length != group.Roles.Length || result.Length is < 1 or > 100)
                throw new InvalidData($"O GHE “{group.Record.Name}” deve manter de 1 a 100 funções ativas.");
            if (group.Workers.Any(link => result.All(row => row.Id != link.Role)))
                throw new InvalidData($"O GHE “{group.Record.Name}” possui trabalhadores vinculados às funções selecionadas.");
            edits.Add(new(group, result.OrderBy(row => row.Id).ToArray(), null));
            changes.Add(new(group.Record.Name, group.Site, (action == AddRoles ? "Vincular " : "Desvincular ")
                + string.Join(", ", changed.Select(row => $"{row.Sector} · {row.Name}"))));
        }
        return new(edits.ToArray(), [], changes.ToArray());
    }

    private async Task<Plan> PlanRisksAsync(string action, SelectedGroup[] groups, Guid[] selected, CancellationToken ct)
    {
        var existing = await GroupRisksAsync(groups, ct);
        var available = action == RemoveRisks ? CommonRisks(groups, existing)
            : await VisibleRisks().Where(row => selected.Contains(row.Id)).OrderBy(row => row.Id).ToArrayAsync(ct);
        var choices = available.Where(row => selected.Contains(row.Id)).DistinctBy(RiskKey).ToArray();
        if (choices.Length != selected.Length) throw new InvalidData("Escolha riscos disponíveis para os grupos selecionados.");
        var keys = choices.Select(RiskKey).ToHashSet();
        var changes = new List<SstGroupBatchChange>();
        var edits = new List<Edit>();
        foreach (var group in groups)
        {
            var relevant = existing.Where(row => row.GroupId == group.Record.Id).ToArray();
            var changed = action == RemoveRisks ? relevant.Where(row => keys.Contains(RiskKey(row))).ToArray()
                : choices.Where(row => relevant.All(item => RiskKey(item) != RiskKey(row))).ToArray();
            if (changed.Length == 0) continue;
            edits.Add(new(group, null, changed));
            changes.Add(new(group.Record.Name, group.Site, (action == RemoveRisks ? "Arquivar " : "Inserir ")
                + string.Join(", ", changed.Select(row => $"{row.Category} · {row.Hazard}"))));
        }
        if (changes.Count == 0) throw new InvalidData("Os grupos selecionados já possuem esses riscos ativos.");
        if (action == RemoveRisks) await prevention.RequireRisksCanBeArchivedAsync(edits.SelectMany(edit => edit.Risks!).ToArray(), ct);
        return new(edits.ToArray(), [], changes.ToArray());
    }

    private IQueryable<T> Local<T>(DbSet<T> rows) where T : class, IBranchRecord =>
        rows.Where(row => row.CompanyId == Company && row.BranchId == Branch);

    private IQueryable<SstGroup> ActiveGroups() => Local(db.SstGroups).AsNoTracking().Where(group => group.Active
        && Local(db.SstEstablishments).Any(site => site.Id == group.EstablishmentId && site.Active
            && Local(db.ClientUnits).Any(unit => unit.Id == site.ClientUnitId && unit.Active)));

    private async Task<SelectedGroup[]> GroupsAsync(Guid[]? selected, CancellationToken ct)
    {
        var ids = (selected ?? []).Distinct().ToArray();
        if (ids.Length is < 1 or > MaxGroups || ids.Contains(Guid.Empty))
            throw new InvalidData($"Selecione de 1 a {MaxGroups} grupos ativos na carteira.");
        var records = await (from row in ActiveGroups() join site in Local(db.SstEstablishments).AsNoTracking() on row.EstablishmentId equals site.Id
                             where ids.Contains(row.Id) orderby site.Name, row.Name, row.Id select new { row, site.Name }).ToArrayAsync(ct);
        if (records.Length != ids.Length) throw new MissingRecord();
        var roles = await Local(db.SstGroupRoles).AsNoTracking().Where(row => ids.Contains(row.GroupId))
            .OrderBy(row => row.RoleId).ToArrayAsync(ct);
        var workers = await (from link in Local(db.SstGroupWorkers).AsNoTracking()
                             join worker in Local(db.SstWorkers).AsNoTracking() on link.WorkerId equals worker.Id
                             where ids.Contains(link.GroupId) orderby link.WorkerId
                             select new WorkerLink(link.GroupId, worker.Id, worker.RoleId)).ToArrayAsync(ct);
        var byGroup = roles.ToLookup(row => row.GroupId);
        var workersByGroup = workers.ToLookup(row => row.Group);
        return records.Select(record => new SelectedGroup(record.row, record.Name, byGroup[record.row.Id].Select(role => role.RoleId).ToArray(),
            workersByGroup[record.row.Id].ToArray())).ToArray();
    }

    private Task<SstRole[]> RolesAsync(SelectedGroup[] groups, CancellationToken ct)
    {
        var sites = groups.Select(row => row.Record.EstablishmentId).Distinct().ToArray();
        return Local(db.SstRoles).AsNoTracking().Where(row => sites.Contains(row.EstablishmentId) && row.Active)
            .OrderBy(row => row.Sector).ThenBy(row => row.Name).ThenBy(row => row.Id).ToArrayAsync(ct);
    }

    private async Task<SstRole[]> EligibleRolesAsync(string action, SelectedGroup[] groups, CancellationToken ct) =>
        EligibleRoles(action, groups, await RolesAsync(groups, ct));

    private static SstRole[] EligibleRoles(string action, SelectedGroup[] groups, SstRole[] available)
    {
        var groupsPerSite = groups.ToLookup(row => row.Record.EstablishmentId);
        return available.GroupBy(RoleKey).Where(equivalent =>
        {
            var bySite = equivalent.ToLookup(row => row.EstablishmentId);
            if (groupsPerSite.Any(site => bySite[site.Key].Count() != 1)) return false;
            var allLinked = groups.All(group => group.Roles.Contains(bySite[group.Record.EstablishmentId].Single().Id));
            return action == RemoveRoles ? allLinked : !allLinked;
        }).Select(rows => rows.First()).ToArray();
    }

    private IQueryable<SstRisk> VisibleRisks() => Local(db.SstRisks).AsNoTracking().Where(row => row.Active
        && ActiveGroups().Any(group => group.Id == row.GroupId));

    private Task<SstRisk[]> GroupRisksAsync(SelectedGroup[] groups, CancellationToken ct)
    {
        var ids = groups.Select(row => row.Record.Id).ToArray();
        return VisibleRisks().Where(row => ids.Contains(row.GroupId)).OrderBy(row => row.Category).ThenBy(row => row.Hazard)
            .ThenBy(row => row.Id).ToArrayAsync(ct);
    }

    private async Task<SstRisk[]> RiskChoicesAsync(string action, SelectedGroup[] groups, string? search, CancellationToken ct)
    {
        if (action == RemoveRisks) return CommonRisks(groups, await GroupRisksAsync(groups, ct));
        var wanted = CompanyService.Text(search, "Busca de risco", 150, false);
        var visible = VisibleRisks();
        if (wanted.Length > 0) visible = visible.Where(row => row.Hazard.Contains(wanted) || row.Category.Contains(wanted));
        var ids = groups.Select(row => row.Record.Id).ToArray();
        var candidates = await visible.Where(item => VisibleRisks().Count(row => ids.Contains(row.GroupId) &&
            row.Hazard == item.Hazard && row.Category == item.Category) < ids.Length)
            .OrderBy(row => row.Category).ThenBy(row => row.Hazard).ThenBy(row => row.Id).Take(500).ToArrayAsync(ct);
        return candidates.DistinctBy(RiskKey).Take(150).ToArray();
    }

    private static SstRisk[] CommonRisks(SelectedGroup[] groups, SstRisk[] risks) => risks.GroupBy(RiskKey)
        .Where(rows => rows.Select(row => row.GroupId).Distinct().Count() == groups.Length)
        .Select(rows => rows.First()).ToArray();

    private static (string Sector, string Name) RoleKey(SstRole role) => (ImportSheet.Key(role.Sector), ImportSheet.Key(role.Name));
    private static (string Category, string Hazard) RiskKey(SstRisk risk) => (risk.Category, ImportSheet.Key(risk.Hazard));
    private static string Stamp(Plan plan) => Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(plan)));

    private static SstStructureInput GroupForm(SstGroup group) => new()
    {
        Parent = group.EstablishmentId, Name = group.Name, Environment = group.Environment, AdditionalEnvironments = group.AdditionalEnvironments,
        Notes = group.Notes, ExternalEnvironmentId = group.ExternalEnvironmentId, Version = group.Version
    };

    private Task<Guid> CreateRiskAsync(Guid group, SstRisk risk, CancellationToken ct) => prevention.CopyRiskAsync(group, risk, ct);

    private string RequireAction(string? action)
    {
        structure.Require(SstStructure.Groups);
        if (action == RemoveRisks) access.RequireAdmin();
        if (action is not (Copy or AddRisks or RemoveRisks or AddRoles or RemoveRoles)) throw new InvalidData("Selecione uma ação em massa.");
        return action;
    }

    private Token Open(string? preview)
    {
        const string invalid = "A prévia expirou ou é inválida. Confira novamente a ação em massa.";
        if (string.IsNullOrWhiteSpace(preview) || preview.Length > 20000) throw new InvalidData(invalid);
        try { return JsonSerializer.Deserialize<Token>(_tokens.Unprotect(preview)) ?? throw new InvalidData(invalid); }
        catch (Exception error) when (error is CryptographicException or JsonException or FormatException) { throw new InvalidData(invalid); }
    }
}
