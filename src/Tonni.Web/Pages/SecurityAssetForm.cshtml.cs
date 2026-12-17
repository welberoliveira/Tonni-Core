using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class SecurityAssetFormModel(SecurityAssets assets, SecurityOperations operations, CompanyService company) : SecurityRecordForm
{
    [BindProperty] public SecurityAssetInput Input { get; set; } = new(Guid.Empty, Guid.Empty, "", null, null, null, null, null, null, null,
        Specifications: new());
    public SecurityAssetFieldConfiguration Fields { get; private set; } = new(1, []);
    [BindProperty(SupportsGet = true, Name = "cliente")] public Guid? ClientFilter { get; set; }
    [BindProperty(SupportsGet = true, Name = "situacao")] public string? StatusFilter { get; set; }
    [BindProperty(SupportsGet = true, Name = "unidade")] public Guid? SiteFilter { get; set; }
    [BindProperty(SupportsGet = true, Name = "sistema")] public Guid? SystemFilter { get; set; }
    public SecurityAssetRow? Detail { get; private set; }
    public IReadOnlyList<SiteRow> Sites { get; private set; } = [];
    public IReadOnlyList<SecurityOption> Systems { get; private set; } = [];
    public IEnumerable<SiteRow> SitesWithoutSystems => Sites.Where(site => site.Systems == 0);
    public bool ShowEquipmentFields => ClientOrigin is null || Sites.Any(site => site.Systems > 0);
    public string Back => ClientOriginBack ?? Destination(Detail?.Asset.Id);
    public string? InstallationAddress => Sites.FirstOrDefault(site => site.Site.Id == Input.SiteId)?.Site.Address;

    private string Destination(Guid? id, bool? savedActive = null)
    {
        var path = id is Guid asset ? $"/{asset:D}" : "";
        var filter = ClientOrigin is { } client ? new SecurityAssetFilter(ClientUnitId: client.LocalId)
            : SecurityAssetFilter.FromQuery(Search, ClientFilter, SiteFilter, SystemFilter, StatusFilter, Archived);
        var page = ClientOrigin is null ? PageNumber : null;
        if (savedActive.HasValue && filter.Active.HasValue && savedActive != filter.Active)
        {
            filter = filter with { Active = savedActive };
            page = null;
        }
        return SecurityAssetDirectoryModel.Address(Request, path, filter, page);
    }

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        await LoadAsync(id, ct);
        if (Detail is { } detail)
        {
            var row = detail.Asset;
            Input = new(row.SiteId, row.SystemId, row.Name, row.Serial, row.Channels, row.Communication, row.TechnicalReference, row.Storage,
                row.Retention, row.WarrantyUntil, row.Version, SecurityAssetSpecifications.From(row), Fields.Version, row.Active);
        }
        else
        {
            var system = Systems.FirstOrDefault(row => row.Id == SystemFilter);
            var site = SiteFilter ?? system?.ParentId;
            if (ClientOrigin is not null)
            {
                var available = Sites.Where(row => row.Systems > 0).Take(2).ToArray();
                if (!site.HasValue && available.Length == 1 && Sites.Count == 1) site = available[0].Site.Id;
                var options = Systems.Where(row => row.ParentId == site).Take(2).ToArray();
                if (system is null && options.Length == 1) system = options[0];
            }
            Input = Input with { SiteId = site ?? Guid.Empty, SystemId = system?.Id ?? Guid.Empty, FieldConfigurationVersion = Fields.Version };
        }
        return Page();
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        await LoadAsync(id, ct);
        if (!ModelState.IsValid) return FormError("Confira os campos do formulário.");
        try
        {
            var result = await assets.SaveAsync(id, Input, ct, ClientOrigin?.LocalId);
            TempData["RegistroSalvo"] = "Equipamento salvo.";
            return LocalRedirect(Destination(result, Input.Active));
        }
        catch (Tonni.Application.InvalidData error) { return FormError(error.Message); }
        catch (ConcurrentEdit error)
        {
            Fields = await assets.FormConfigurationAsync(ct);
            if (Input.FieldConfigurationVersion != Fields.Version)
            {
                ModelState.Remove("Input.FieldConfigurationVersion");
                Input = Input with { FieldConfigurationVersion = Fields.Version };
            }
            return FormError(error.Message, StatusCodes.Status409Conflict);
        }
    }

    private async Task LoadAsync(Guid? id, CancellationToken ct)
    {
        Fields = await assets.FormConfigurationAsync(ct);
        await LoadClientOriginAsync(id, company, ct);
        if (id.HasValue) Detail = await assets.DetailAsync(id.Value, ct);
        else
        {
            Sites = await operations.ActiveAssetSitesAsync(ClientOrigin?.LocalId, ct);
            Systems = await operations.SystemOptionsAsync(ct, client: ClientOrigin?.LocalId);
            if (ClientOrigin is not null && (SiteFilter is Guid site && !Sites.Any(row => row.Site.Id == site)
                || SystemFilter is Guid system && !Systems.Any(row => row.Id == system && (SiteFilter == null || row.ParentId == SiteFilter))))
                throw new MissingRecord();
        }
    }
}
