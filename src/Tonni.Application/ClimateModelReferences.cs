using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record ClimateEquipmentTypeSettings(bool IncludesInPmoc, bool AutomaticallySuggestPlan, Guid? SuggestedPlanId);

public sealed record ClimateReferenceCounts(int Active, int Archived)
{
    public int Total => Active + Archived;
}

public sealed partial class ClimateAssets
{
    public const string Manufacturers = "fabricantes";
    public const string EquipmentTypes = "tipos-equipamentos";
    public static IReadOnlyList<string> ReferenceStatuses { get; } = ["Todos", "Ativos", "Arquivados"];
    public static IReadOnlyList<int> ReferencePageSizes { get; } = [10, 25, 30, 50, 100];
    public static bool IsModelReference(string resource) => resource is Manufacturers or EquipmentTypes;
    public const int EquipmentTypeNameLimit = 80;
    public static int ReferenceNameLimit(string resource) => resource == Manufacturers ? 120 : EquipmentTypeNameLimit;

    private static string Category(string resource) => resource switch
    {
        Manufacturers => ClimateReference.Manufacturer,
        EquipmentTypes => ClimateReference.EquipmentType,
        _ => throw new MissingRecord()
    };

    private IQueryable<ClimateReference> References(string resource)
    {
        var category = Category(resource);
        return Local(db.ClimateReferences).Where(row => row.Category == category);
    }

    public Task<ClimateChoice[]> ReferenceChoicesAsync(string resource, CancellationToken ct, bool includeArchived = false)
    {
        Require(resource);
        return References(resource).AsNoTracking().Where(row => includeArchived || row.Active).OrderBy(row => row.Name)
            .Select(row => new ClimateChoice(row.Id, row.Active ? row.Name : row.Name + " · Arquivado", null, null)).ToArrayAsync(ct);
    }

    public async Task<ClimateReferenceCounts> ReferenceCountsAsync(string resource, string? search, CancellationToken ct)
    {
        Require(resource);
        var term = CompanyService.Text(search, "Busca", 150, false);
        var rows = References(resource).AsNoTracking();
        if (term.Length > 0) rows = rows.Where(row => row.Name.Contains(term));
        var totals = await rows.GroupBy(row => row.Active).Select(group => new { Active = group.Key, Count = group.Count() })
            .ToDictionaryAsync(row => row.Active, row => row.Count, ct);
        return new(totals.GetValueOrDefault(true), totals.GetValueOrDefault(false));
    }

    public async Task CheckModelDraftAsync(Guid id, int version, bool saving, CancellationToken ct)
    {
        Require(manage: true);
        if (saving) await LockAsync(ct);
        var model = await GetAsync("modelos-equipamentos", id, ct);
        if (!model.Active || model.Form.Version != version) throw new ConcurrentEdit();
    }

    private async Task<ClimateReference> ResolveReferenceAsync(string resource, Guid? id, string? name, CancellationToken ct)
    {
        var category = Category(resource);
        var options = References(resource);
        if (id is Guid key)
            return await options.SingleOrDefaultAsync(row => row.Id == key && row.Active, ct)
                ?? throw new InvalidData($"Selecione um {category.ToLowerInvariant()} ativo da filial.");

        // A API e a importação existentes também aceitam os nomes.
        var label = CompanyService.Text(name, category, ReferenceNameLimit(resource));
        var existing = await options.SingleOrDefaultAsync(row => row.Name == label, ct);
        if (existing is not null)
        {
            if (!existing.Active) throw new InvalidData($"Restaure o {category.ToLowerInvariant()} antes de vincular.");
            return existing;
        }
        if (resource == EquipmentTypes)
            label = ClimateReference.DefaultTypes.FirstOrDefault(item => item.Equals(label, StringComparison.OrdinalIgnoreCase))
                ?? throw new InvalidData("Selecione um tipo cadastrado na filial.");
        return new ClimateReference { CompanyId = Company, BranchId = Branch, Category = category, Name = label };
    }

    private void AddReferenceIfNew(ClimateReference row, string resource)
    {
        if (db.Entry(row).State != EntityState.Detached) return;
        db.ClimateReferences.Add(row);
        audit.Log(row.Id, "clima.criar." + resource);
    }

    private async Task<Guid> SaveReferenceAsync(string resource, Guid? id, ClimateInput input, CancellationToken ct)
    {
        var category = Category(resource);
        var name = CompanyService.Text(input.Name, category, ReferenceNameLimit(resource));
        var notes = CompanyService.Text(input.Notes, "Observações", 1000, false);
        var row = id is Guid key ? await References(resource).SingleOrDefaultAsync(item => item.Id == key, ct) ?? throw new MissingRecord()
            : new ClimateReference { CompanyId = Company, BranchId = Branch, Category = category };
        if (id.HasValue && row.Version != input.Version) throw new ConcurrentEdit();
        if (resource == Manufacturers && input.TypeSettings is not null)
            throw new InvalidData("Configure o PMOC e o plano sugerido no tipo de equipamento.");
        if (input.TypeSettings is { } settings && settings.SuggestedPlanId != row.SuggestedMaintenancePlanId
            && settings.SuggestedPlanId is Guid suggested && !await ClimateMaintenancePlans.SuggestionOptions(db, Company, Branch, id)
                .AnyAsync(option => option.Plan.Id == suggested, ct))
            throw new InvalidData("Selecione um plano de manutenção ativo e compatível da filial.");
        var active = input.Active ?? row.Active;
        if (id.HasValue && row.Active != active) await CheckReferenceStatusAsync(resource, row, active, ct);
        if (await References(resource).AnyAsync(item => item.Id != row.Id && item.Name == name, ct))
            throw new ConcurrentEdit($"Já existe um {category.ToLowerInvariant()} com esse nome na filial.");
        if (id.HasValue)
        {
            if (row.Name != name)
            {
                foreach (var model in await ReferencedModels(resource, row).ToListAsync(ct))
                {
                    if (resource == Manufacturers) { model.Manufacturer = name; model.ManufacturerId = row.Id; }
                    else { model.Kind = name; model.EquipmentTypeId = row.Id; }
                    model.Version++;
                }
            }
            row.Version++;
        }
        else db.ClimateReferences.Add(row);
        row.Name = name;
        row.Notes = notes;
        row.Active = active;
        if (input.TypeSettings is { } type)
        {
            row.IncludesInPmoc = type.IncludesInPmoc;
            row.AutomaticallySuggestPlan = type.SuggestedPlanId is null && type.AutomaticallySuggestPlan;
            row.SuggestedMaintenancePlanId = type.SuggestedPlanId;
        }
        return row.Id;
    }

    private async Task SetReferenceActiveAsync(string resource, Guid id, bool active, int version, CancellationToken ct)
    {
        var row = await References(resource).SingleOrDefaultAsync(item => item.Id == id, ct) ?? throw new MissingRecord();
        if (version != row.Version) throw new ConcurrentEdit();
        await CheckReferenceStatusAsync(resource, row, active, ct);
        row.Active = active;
        row.Version++;
    }

    private async Task CheckReferenceStatusAsync(string resource, ClimateReference row, bool active, CancellationToken ct)
    {
        if (!active && await ReferencedModels(resource, row).AnyAsync(item => item.Active, ct))
            throw new InvalidData("Reclassifique ou arquive os modelos ativos que usam este cadastro primeiro.");
    }

    private IQueryable<ClimateModel> ReferencedModels(string resource, ClimateReference row) => resource == Manufacturers
        ? Local(db.ClimateModels).Where(item => item.ManufacturerId == row.Id || item.ManufacturerId == null && item.Manufacturer == row.Name)
        : Local(db.ClimateModels).Where(item => item.EquipmentTypeId == row.Id || item.EquipmentTypeId == null && item.Kind == row.Name);

    private Task<bool> HasArchivedReferenceAsync(ClimateModel model, CancellationToken ct) => Local(db.ClimateReferences).AnyAsync(row => !row.Active &&
        (row.Category == ClimateReference.Manufacturer
            && (row.Id == model.ManufacturerId || model.ManufacturerId == null && row.Name == model.Manufacturer)
        || row.Category == ClimateReference.EquipmentType
            && (row.Id == model.EquipmentTypeId || model.EquipmentTypeId == null && row.Name == model.Kind)), ct);
}
