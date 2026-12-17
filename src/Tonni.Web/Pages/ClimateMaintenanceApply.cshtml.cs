using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class ClimateMaintenanceApplyFields
{
    public Guid Operation { get; set; } = Guid.NewGuid();
    public int Revision { get; set; }
    public Guid? Equipment { get; set; }
    public Guid? Technician { get; set; }
    public Guid? Contract { get; set; }
    public DateOnly FirstDay { get; set; } = ClimatePortal.Today;
    public bool ReplaceCurrent { get; set; }
}

public sealed class ClimateMaintenanceApplyModel(ClimateMaintenancePlans maintenance, ClimatePlans schedules, ClimateSitePmocs pmoc) : RecordForm
{
    [BindProperty] public ClimateMaintenanceApplyFields Input { get; set; } = new();
    [BindProperty(SupportsGet = true, Name = "localOrigem")] public Guid? OriginPlace { get; set; }
    [BindProperty(SupportsGet = true, Name = "pmocOrigem")] public Guid? OriginPmoc { get; set; }
    [BindProperty(SupportsGet = true, Name = "equipamento")] public Guid? SelectedEquipment { get; set; }
    public bool FromDocument => OriginPlace.HasValue;
    public ClimateMaintenanceView Plan { get; private set; } = null!;
    public IReadOnlyList<ClimatePlanAsset> Assets { get; private set; } = [];
    public IReadOnlyList<ClimateChoice> Technicians { get; private set; } = [];
    public IReadOnlyList<ClimateChoice> Contracts { get; private set; } = [];
    public bool HasMeterItems => Plan.Items.Any(item => item.UsageHours.HasValue);
    public string Back => OriginPlace is Guid place
        ? OriginPmoc is Guid plan ? $"{Request.PathBase}{ClimateSitePmocs.Path}/{plan:D}?previa=true"
            : $"{Request.PathBase}/locais/{place:D}{ClimateSiteMaintenance.Suffix}"
        : QueryHelpers.AddQueryString($"{Request.PathBase}{ClimateMaintenancePlans.Path}/{Plan.Id:D}",
            new Dictionary<string, string?> { ["equipamento"] = Input.Equipment?.ToString("D") });

    public static string SuggestionLink(HttpRequest request, ClimateMaintenanceSuggestion suggestion, Guid place, Guid? pmoc = null) =>
        QueryHelpers.AddQueryString($"{request.PathBase}{ClimateMaintenancePlans.Path}/{suggestion.PlanId:D}/aplicar",
            new Dictionary<string, string?> { ["equipamento"] = suggestion.EquipmentId.ToString("D"),
                ["localOrigem"] = place.ToString("D"), ["pmocOrigem"] = pmoc?.ToString("D") });

    public async Task<IActionResult> OnGetAsync(Guid id, CancellationToken ct)
    {
        Input.Equipment = SelectedEquipment;
        await LoadAsync(id, ct);
        if (!Plan.Active) return LocalRedirect(Back);
        if (Input.Equipment.HasValue && Assets.All(asset => asset.Id != Input.Equipment)) throw new MissingRecord();
        Input.Revision = Plan.Revision;
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(Guid id, CancellationToken ct)
    {
        await LoadAsync(id, ct);
        try
        {
            if (!ModelState.IsValid || !Input.Equipment.HasValue || !Input.Technician.HasValue)
                throw new Tonni.Application.InvalidData("Selecione o equipamento, o técnico e a primeira data.");
            if (FromDocument && Input.Equipment != SelectedEquipment) throw new MissingRecord();
            await maintenance.ApplyAsync(id, new(Input.Operation, Input.Revision, Input.Equipment.Value, Input.Technician.Value,
                Input.Contract, Input.FirstDay, Input.ReplaceCurrent, FromDocument), ct);
            TempData["RegistroSalvo"] = "Plano aplicado. As rotinas estão disponíveis na ficha.";
            return LocalRedirect(Back);
        }
        catch (Tonni.Application.InvalidData error) { return FormError(error.Message); }
        catch (ConcurrentEdit error)
        {
            ModelState.Remove("Input.Revision");
            Input.Revision = Plan.Revision;
            return FormError(error.Message, 409);
        }
    }

    private async Task LoadAsync(Guid id, CancellationToken ct)
    {
        maintenance.Require(true);
        Plan = await maintenance.GetAsync(id, null, ct);
        Assets = await maintenance.EligibleAssetsAsync(id, ct);
        if (OriginPlace is Guid place)
        {
            if (OriginPmoc is Guid pmocId && (await pmoc.ReadAsync(pmocId, 1, ct)).Plan.PlaceId != place)
                throw new MissingRecord();
            Assets = Assets.Where(asset => asset.Id == SelectedEquipment && asset.PlaceId == place).ToArray();
            if (Assets.Count == 0) throw new MissingRecord();
        }
        else if (OriginPmoc.HasValue || Request.Query.ContainsKey("localOrigem")) throw new MissingRecord();
        Technicians = await schedules.TechniciansAsync(ct);
        Contracts = await schedules.ContractChoicesAsync(ct);
    }
}
