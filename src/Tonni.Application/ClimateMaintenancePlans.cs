using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record ClimateMaintenanceItem(string? Description, string? Component, string? Category, string? Frequency,
    int? UsageHours, string? Performer, string? OnDue, bool Always);
public sealed record ClimateMaintenanceInput(Guid Operation, int Version, string? Name, string? Frequency, string? Notes,
    bool Active, Guid[]? Types, ClimateMaintenanceItem[]? Items);
public sealed record ClimateMaintenancePlanFilter(string? Search, string? Status, Guid? Type, int Page = 1, int Size = 25, Guid? Equipment = null);
public sealed record ClimateMaintenancePage(IReadOnlyList<ClimateMaintenanceView> Rows, int Total, int Active, int Inactive, int Page, int Size);
public sealed record ClimateMaintenanceType(Guid Id, string Name);
public sealed record ClimateMaintenanceSuggestion(Guid EquipmentId, string EquipmentCode, Guid PlanId, string Name);
public sealed record ClimateMaintenanceRevisionEntry(int Revision, DateTimeOffset Published, string Author);
public sealed record ClimateMaintenanceView(Guid Id, ushort Number, int Version, int CurrentRevision, bool Active,
    int Revision, string Name, string Frequency, string Notes, int ItemCount, ClimateMaintenanceType[] Types, ClimateMaintenanceItem[] Items)
{
    public string Code => RecordCode.Format(Number, ClimateMaintenancePlans.Prefix);
}

public sealed partial class ClimateMaintenancePlans(TonniDb db, Access access, AccessService audit, Product product, ClimatePlans schedules)
{
    public const string Path = "/planos-manutencao";
    public const string Title = "Planos de manutenção";
    public const string Prefix = "PM";
    public const string Notify = "Só me avisar";
    public const string OpenOrder = "Abrir OS automática";
    public const string Internal = "Minha equipe";
    public const string All = "Todos";
    public const string Active = "Ativos";
    public const string Inactive = "Inativos";
    public const int MaxItems = 24;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    public static IReadOnlyList<string> Frequencies { get; } = ["Semanal", "Quinzenal", "Mensal", "Bimestral", "Trimestral", "Semestral", "Anual"];
    public static IReadOnlyList<string> Categories { get; } = ["Limpeza", "Lubrificação", "Inspeção", "Troca de peça", "Calibração", "Outro"];
    public static IReadOnlyList<string> Performers { get; } = [Internal, "O cliente", "Empresa terceirizada"];
    public static IReadOnlyList<string> Actions { get; } = [Notify, OpenOrder];
    public static IReadOnlyList<string> States { get; } = [All, Active, Inactive];
    public static IReadOnlyList<int> PageSizes { get; } = [10, 25, 30, 50, 100];

    private Guid Company => access.CompanyId;
    private Guid Branch => access.BranchId;
    public bool CanManage => access.Unit.Administrator && access.Unit.Can(Permission.Operations);

    public void Require(bool manage = false)
    {
        if (product.Slug != "climatizacao") throw new MissingRecord();
        access.Require(Permission.Operations);
        if (manage) access.RequireAdmin();
    }

    private IQueryable<T> Local<T>(IQueryable<T> rows) where T : class, IBranchRecord =>
        rows.Where(row => row.CompanyId == Company && row.BranchId == Branch);
    private IQueryable<ClimateMaintenancePlan> Plans => Local(db.ClimateMaintenancePlans);
    private IQueryable<ClimateMaintenancePlanRevision> Revisions => Local(db.ClimateMaintenancePlanRevisions);
    private IQueryable<ClimateReference> Types => Local(db.ClimateReferences).Where(row => row.Category == ClimateReference.EquipmentType);

    private IQueryable<Entry> Entries() =>
        from plan in Plans.AsNoTracking()
        join revision in Revisions.AsNoTracking() on plan.Id equals revision.PlanId
        select new Entry { Plan = plan, Revision = revision };

    public async Task<IReadOnlyList<ClimateMaintenanceType>> TypesAsync(CancellationToken ct)
    {
        Require();
        return await Types.AsNoTracking().Where(row => row.Active).OrderBy(row => row.Name).ThenBy(row => row.Id)
            .Select(row => new ClimateMaintenanceType(row.Id, row.Name)).ToArrayAsync(ct);
    }

    public async Task<ClimateMaintenancePage> ListAsync(ClimateMaintenancePlanFilter filter, CancellationToken ct)
    {
        Require();
        var search = CompanyService.Text(filter.Search, "Busca", 120, false);
        var rows = Entries().Where(row => row.Plan.CurrentRevision == row.Revision.Revision);
        if (search.Length != 0) rows = rows.Where(row => row.Revision.Name.Contains(search));
        if (filter.Type is Guid type)
        {
            var value = type.ToString("D");
            rows = rows.Where(row => row.Revision.Types.Contains(value));
        }
        if (filter.Equipment is Guid equipment)
        {
            var asset = await AssetAsync(equipment, ct);
            rows = Applicable(rows, asset.TypeId);
        }
        var active = await rows.CountAsync(row => row.Plan.Active, ct);
        var total = await rows.CountAsync(ct);
        rows = filter.Status switch
        {
            Active => rows.Where(row => row.Plan.Active),
            Inactive => rows.Where(row => !row.Plan.Active),
            _ => rows
        };
        var count = filter.Status switch { Active => active, Inactive => total - active, _ => total };
        var size = PageSizes.Contains(filter.Size) ? filter.Size : 25;
        var page = Math.Clamp(filter.Page, 1, Math.Max(1, (count + size - 1) / size));
        var ordered = filter.Equipment.HasValue
            ? rows.OrderBy(row => row.Revision.TypeCount == 0 ? int.MaxValue : row.Revision.TypeCount).ThenBy(row => row.Revision.Name)
            : rows.OrderBy(row => row.Revision.Name);
        var results = await ordered.ThenBy(row => row.Plan.Number).Skip((page - 1) * size).Take(size).ToArrayAsync(ct);
        return new(results.Select(View).ToArray(), count, active, total - active, page, size);
    }

    public async Task<ClimateMaintenanceView> GetAsync(Guid id, int? revision, CancellationToken ct)
    {
        Require();
        var row = await Entries().SingleOrDefaultAsync(row => row.Plan.Id == id
            && row.Revision.Revision == (revision ?? row.Plan.CurrentRevision), ct) ?? throw new MissingRecord();
        return View(row);
    }

    public async Task<IReadOnlyList<ClimateMaintenanceRevisionEntry>> HistoryAsync(Guid id, CancellationToken ct)
    {
        Require();
        await GetAsync(id, null, ct);
        return await (from revision in Revisions.AsNoTracking()
            join author in db.Accounts.AsNoTracking() on revision.AuthorId equals author.Id
            where revision.PlanId == id
            orderby revision.Revision descending
            select new ClimateMaintenanceRevisionEntry(revision.Revision, revision.Published, author.Name)).ToArrayAsync(ct);
    }

    public async Task<ClimateMaintenanceView?> SuggestedAsync(Guid equipment, CancellationToken ct)
    {
        Require();
        var asset = await AssetAsync(equipment, ct);
        var reference = await Types.AsNoTracking().SingleOrDefaultAsync(row => row.Id == asset.TypeId, ct);
        var row = await SuggestedForType(asset.TypeId, reference).FirstOrDefaultAsync(ct);
        return row is null ? null : View(row);
    }

    public async Task<IReadOnlyList<ClimateChoice>> SuggestedPlanChoicesAsync(Guid? type, CancellationToken ct)
    {
        Require();
        return await SuggestionOptions(db, Company, Branch, type).OrderBy(row => row.Revision.Name).ThenBy(row => row.Plan.Number)
            .Select(row => new ClimateChoice(row.Plan.Id, row.Revision.Name)).ToArrayAsync(ct);
    }

    public async Task<IReadOnlyDictionary<Guid, ClimateMaintenanceSuggestion>> SuggestionsWithoutRoutinesAsync(
        IReadOnlyList<Guid> equipment, CancellationToken ct)
    {
        Require(true);
        if (equipment.Count == 0) return new Dictionary<Guid, ClimateMaintenanceSuggestion>();
        var targets = await (from item in Local(db.ClimateEquipment).AsNoTracking()
                             join model in Local(db.ClimateModels).AsNoTracking() on item.ModelId equals model.Id
                             join catalog in Local(db.Catalog).AsNoTracking() on item.Id equals catalog.Id
                             where equipment.Contains(item.Id) && model.Active && catalog.Active && !Local(db.ClimateRoutines).Any(row => row.EquipmentId == item.Id && row.Active)
                             select new { item.Id, TypeId = model.EquipmentTypeId, catalog.Code }).ToArrayAsync(ct);
        var typeIds = targets.Select(row => row.TypeId).OfType<Guid>().Distinct().ToArray();
        var definitions = await Types.AsNoTracking().Where(row => typeIds.Contains(row.Id)).ToDictionaryAsync(row => row.Id, ct);
        var suggestions = new Dictionary<Guid, ClimateMaintenanceSuggestion>();
        foreach (var group in targets.GroupBy(row => row.TypeId))
        {
            var reference = group.Key is Guid key ? definitions.GetValueOrDefault(key) : null;
            var plan = await SuggestedForType(group.Key, reference)
                .Select(row => new { row.Plan.Id, row.Revision.Name }).FirstOrDefaultAsync(ct);
            if (plan is null) continue;
            foreach (var item in group) suggestions.Add(item.Id, new(item.Id, item.Code, plan.Id, plan.Name));
        }
        return suggestions;
    }

    private IQueryable<Entry> SuggestedForType(Guid? type, ClimateReference? reference)
    {
        var choices = SuggestionOptions(db, Company, Branch, type);
        if (reference?.SuggestedMaintenancePlanId is Guid preferred) choices = choices.Where(row => row.Plan.Id == preferred);
        else if (reference is { AutomaticallySuggestPlan: false }) choices = choices.Where(_ => false);
        return choices.OrderBy(row => row.Revision.TypeCount == 0 ? int.MaxValue : row.Revision.TypeCount)
            .ThenBy(row => row.Revision.Name).ThenBy(row => row.Plan.Number);
    }

    internal static IQueryable<Entry> SuggestionOptions(TonniDb db, Guid company, Guid branch, Guid? type) =>
        Applicable(from plan in db.ClimateMaintenancePlans.AsNoTracking()
                   join revision in db.ClimateMaintenancePlanRevisions.AsNoTracking() on plan.Id equals revision.PlanId
                   where plan.CompanyId == company && plan.BranchId == branch && plan.Active
                       && revision.CompanyId == company && revision.BranchId == branch && plan.CurrentRevision == revision.Revision
                   select new Entry { Plan = plan, Revision = revision }, type);

    public async Task<Guid> SaveAsync(Guid? id, ClimateMaintenanceInput input, CancellationToken ct)
    {
        await LockAsync(ct);
        var key = id ?? input.Operation;
        if (key == Guid.Empty) throw new InvalidData("Reabra o formulário do plano de manutenção.");
        var name = CompanyService.Text(input.Name, "Nome do plano", 120);
        var notes = CompanyService.Text(input.Notes, "Observações", 1100, false);
        var frequency = Choose(input.Frequency, Frequencies, "Selecione a frequência padrão.");
        var items = PrepareItems(input.Items);
        var row = await Plans.SingleOrDefaultAsync(item => item.Id == key, ct);
        if (id.HasValue && row is null) throw new MissingRecord();
        if (id.HasValue && row!.Version != input.Version) throw new ConcurrentEdit();
        var previous = row is null ? null : await GetAsync(key, null, ct);
        var types = await PrepareTypesAsync(input.Types, previous?.Types ?? [], ct);
        var typesJson = JsonSerializer.Serialize(types, Json);
        var itemsJson = JsonSerializer.Serialize(items, Json);
        var equal = previous is not null && name == previous.Name && frequency == previous.Frequency && notes == previous.Notes
            && typesJson == JsonSerializer.Serialize(previous.Types, Json) && itemsJson == JsonSerializer.Serialize(previous.Items, Json);
        if (row is not null && !id.HasValue)
        {
            if (equal && row.Active == input.Active) return key;
            throw new ConcurrentEdit("Este identificador de cadastro já foi utilizado.");
        }
        if (row is not null && equal && row.Active == input.Active) return key;
        if (await Entries().AnyAsync(other => other.Plan.Id != key && other.Plan.CurrentRevision == other.Revision.Revision
                && other.Revision.Name == name, ct))
            throw new InvalidData("Já existe um plano com esse nome na filial.");

        if (row is null)
        {
            var last = await Plans.MaxAsync(plan => (ushort?)plan.Number, ct);
            if (last == ushort.MaxValue) throw new InvalidData("A numeração de planos atingiu o limite da filial.");
            row = new ClimateMaintenancePlan { Id = key, CompanyId = Company, BranchId = Branch, Number = (ushort)(last.GetValueOrDefault() + 1) };
            db.ClimateMaintenancePlans.Add(row);
        }
        else
        {
            row.Version++;
            if (!equal) row.CurrentRevision++;
        }
        if (row.Active != input.Active) AuditStatus(row.Id, input.Active);
        row.Active = input.Active;
        if (!equal)
        {
            db.ClimateMaintenancePlanRevisions.Add(new()
            {
                CompanyId = Company, BranchId = Branch, PlanId = key, Revision = row.CurrentRevision,
                Name = name, Frequency = frequency, Notes = notes, Types = typesJson, TypeCount = types.Length,
                Items = itemsJson, ItemCount = items.Length, AuthorId = access.User.Id, Published = DateTimeOffset.UtcNow
            });
            audit.Log(key, id.HasValue ? "clima.plano_manutencao_revisar" : "clima.plano_manutencao_cadastrar");
        }
        await db.SaveChangesAsync(ct);
        return key;
    }

    public async Task SetActiveAsync(Guid id, int version, bool active, CancellationToken ct)
    {
        await LockAsync(ct);
        var row = await Plans.SingleOrDefaultAsync(plan => plan.Id == id, ct) ?? throw new MissingRecord();
        if (row.Version != version) throw new ConcurrentEdit();
        if (row.Active == active) return;
        row.Active = active;
        row.Version++;
        AuditStatus(id, active);
        await db.SaveChangesAsync(ct);
    }

    private async Task<ClimateMaintenanceType[]> PrepareTypesAsync(Guid[]? input, ClimateMaintenanceType[] previous, CancellationToken ct)
    {
        var ids = (input ?? []).Distinct().Order().ToArray();
        if (ids.Length > 100 || ids.Contains(Guid.Empty)) throw new InvalidData("Selecione até 100 tipos de equipamento da filial.");
        if (ids.Length == 0) return [];
        var existing = previous.Select(type => type.Id).ToArray();
        var rows = await Types.AsNoTracking().Where(row => ids.Contains(row.Id) && (row.Active || existing.Contains(row.Id)))
            .Select(row => new ClimateMaintenanceType(row.Id, row.Name)).ToArrayAsync(ct);
        if (rows.Length != ids.Length) throw new InvalidData("Confira os tipos de equipamento ativos da filial.");
        return rows.OrderBy(type => type.Id).ToArray();
    }

    private static ClimateMaintenanceItem[] PrepareItems(ClimateMaintenanceItem[]? input)
    {
        if (input is null || input.Length is < 1 or > MaxItems || input.Any(item => item is null))
            throw new InvalidData($"Informe de 1 a {MaxItems} itens de manutenção.");
        return input.Select(PrepareItem).ToArray();
    }

    private static ClimateMaintenanceItem PrepareItem(ClimateMaintenanceItem input)
    {
        var description = CompanyService.Text(input.Description, "Descrição do item", 160);
        var component = CompanyService.Text(input.Component, "Componente", 80, false);
        var category = Choose(input.Category, Categories, "Selecione a categoria do item.");
        var performer = Choose(input.Performer, Performers, "Informe quem executará o item.");
        var action = Choose(input.OnDue, Actions, "Selecione uma ação ao vencer.");
        var overrides = input.Always || string.IsNullOrEmpty(input.Frequency) ? null : Choose(input.Frequency, Frequencies, "Confira a frequência do item.");
        if (input.UsageHours is < 1 or > 1000000 || input.UsageHours.HasValue && (overrides is not null || input.Always))
            throw new InvalidData("Informe de 1 a 1.000.000 horas para um item sem frequência de calendário e sem aplicação permanente.");
        if (action == OpenOrder && performer != Internal)
            throw new InvalidData("A geração automática de ordem exige execução pela sua equipe.");
        return new(description, component, category, overrides, input.UsageHours, performer, action, input.Always);
    }

    private static string Choose(string? input, IReadOnlyList<string> values, string message) =>
        input is not null && values.Contains(input) ? input : throw new InvalidData(message);

    private async Task LockAsync(CancellationToken ct)
    {
        Require(true);
        if (!await DbScope.LockActiveBranchAsync(db, Company, Branch, ct)) throw new MissingRecord();
    }

    private void AuditStatus(Guid id, bool active) => audit.Log(id, active ? "clima.plano_manutencao_ativar" : "clima.plano_manutencao_inativar");

    private static IQueryable<Entry> Applicable(IQueryable<Entry> rows, Guid? type)
    {
        if (type is not Guid id) return rows.Where(row => row.Revision.TypeCount == 0);
        var value = id.ToString("D");
        return rows.Where(row => row.Revision.TypeCount == 0 || row.Revision.Types.Contains(value));
    }

    private async Task<Asset> AssetAsync(Guid id, CancellationToken ct) => await (from equipment in Local(db.ClimateEquipment).AsNoTracking()
        join catalog in Local(db.Catalog).AsNoTracking() on equipment.Id equals catalog.Id
        join model in Local(db.ClimateModels).AsNoTracking() on equipment.ModelId equals model.Id
        where equipment.Id == id && catalog.Active && model.Active
        select new Asset(equipment.Id, model.EquipmentTypeId)).SingleOrDefaultAsync(ct) ?? throw new MissingRecord();

    private static ClimateMaintenanceView View(Entry row) => new(row.Plan.Id, row.Plan.Number, row.Plan.Version, row.Plan.CurrentRevision,
        row.Plan.Active, row.Revision.Revision, row.Revision.Name, row.Revision.Frequency, row.Revision.Notes, row.Revision.ItemCount,
        JsonSerializer.Deserialize<ClimateMaintenanceType[]>(row.Revision.Types, Json) ?? [], JsonSerializer.Deserialize<ClimateMaintenanceItem[]>(row.Revision.Items, Json) ?? []);

    internal sealed class Entry
    {
        public required ClimateMaintenancePlan Plan { get; init; }
        public required ClimateMaintenancePlanRevision Revision { get; init; }
    }

    private sealed record Asset(Guid Id, Guid? TypeId);
}
