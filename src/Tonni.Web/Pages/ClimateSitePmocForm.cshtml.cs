using Microsoft.AspNetCore.Mvc;
using Tonni.Application;
using Tonni.Modules;

namespace Tonni.Web.Pages;

public sealed class ClimateSitePmocFields
{
    public Guid Operation { get; set; } = Guid.NewGuid();
    public int Version { get; set; }
    public Guid Client { get; set; }
    public Guid Place { get; set; }
    public string? Category { get; set; }
    public string? PropertyResponsible { get; set; }
    public string? PropertyRole { get; set; }
    public string? PropertyContact { get; set; }
    public string? TechnicalResponsible { get; set; }
    public string? ProfessionalRegistration { get; set; }
    public string? TechnicalReference { get; set; }
    public DateOnly StartsOn { get; set; } = ClimatePortal.Today;
    public DateOnly ValidUntil { get; set; } = ClimatePortal.Today.AddYears(1);
    public string? EmergencyPlan { get; set; }
    public string? Notes { get; set; }
    public Guid[] Equipment { get; set; } = [];

    public ClimateSitePmocInput Record => new(Operation, Version, Client, Place, new(Category, PropertyResponsible, PropertyRole,
        PropertyContact, TechnicalResponsible, ProfessionalRegistration, TechnicalReference, StartsOn, ValidUntil, EmergencyPlan, Notes, Equipment));
}

public sealed class ClimateSitePmocFormModel(ClimateSitePmocs service, ClimateAssets assets, Access access) : RecordForm
{
    [BindProperty] public ClimateSitePmocFields Input { get; set; } = new();
    public Guid? Id { get; private set; }
    public bool CanCreateClient => ClimatePermissions.CanManageClients(access.Unit);
    public IReadOnlyList<ClimateSitePmocChoice> Clients { get; private set; } = [];
    public IReadOnlyList<ClimateSitePmocChoice> Places { get; private set; } = [];
    public IReadOnlyList<ClimateSitePmocAsset> Equipment { get; private set; } = [];
    public ClimateSitePmocSite? Site { get; private set; }
    public string? SelectionError { get; private set; }
    public string Base => $"{Request.PathBase}{ClimateSitePmocs.Path}";
    public string Back => Id is Guid id ? Base + $"/{id:D}" : Base;

    public async Task<IActionResult> OnGetAsync(Guid? id, Guid? cliente, Guid? local, CancellationToken ct)
    {
        service.Require(true);
        Id = id;
        if (id is Guid key)
        {
            var detail = await service.ReadAsync(key, 1, ct);
            if (detail.Plan.Archived) return LocalRedirect(Back);
            var data = detail.Data;
            Input = new() { Version = detail.Plan.Version, Client = detail.Plan.ClientId, Place = detail.Plan.PlaceId, Category = data.Category,
                PropertyRole = data.PropertyRole, PropertyResponsible = data.PropertyResponsible, PropertyContact = data.PropertyContact,
                TechnicalResponsible = data.TechnicalResponsible, ProfessionalRegistration = data.ProfessionalRegistration,
                TechnicalReference = data.TechnicalReference, EmergencyPlan = data.EmergencyPlan, Notes = data.Notes,
                StartsOn = data.StartsOn, ValidUntil = data.ValidUntil, Equipment = data.Equipment ?? [] };
        }
        else
        {
            var technical = await service.DefaultTechnicalAsync(ct);
            Input.TechnicalResponsible = technical?.Responsible;
            Input.ProfessionalRegistration = technical?.Registration;
            Input.Client = cliente ?? Guid.Empty;
            Input.Place = local ?? Guid.Empty;
            if (local is Guid site && !cliente.HasValue)
            {
                var location = await assets.GetAsync("locais", site, ct);
                Input.Client = location.Form.ParentId ?? Guid.Empty;
            }
        }
        await LoadAsync(ct);
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(Guid? id, CancellationToken ct)
    {
        service.Require(true);
        Id = id;
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os campos e as datas do PMOC.");
            var saved = await service.SaveAsync(id, Input.Record, ct);
            TempData["RegistroSalvo"] = "Rascunho de PMOC salvo.";
            return LocalRedirect(Base + $"/{saved:D}");
        }
        catch (Tonni.Application.InvalidData error) { await LoadAsync(ct); return FormError(error.Message); }
        catch (ConcurrentEdit error) { await LoadAsync(ct); return FormError(error.Message, 409); }
    }

    private async Task LoadAsync(CancellationToken ct)
    {
        if (Id is null)
        {
            Clients = await service.ClientsAsync(Search, Input.Client == Guid.Empty ? null : Input.Client, ct);
            if (Input.Client != Guid.Empty) Places = await service.PlacesAsync(Input.Client, Input.Place, ct);
        }
        if (Input.Client == Guid.Empty || Input.Place == Guid.Empty) return;
        try
        {
            Site = await service.SiteAsync(Input.Client, Input.Place, ct);
            Equipment = await service.EquipmentAsync(Input.Client, Input.Place, ct);
        }
        catch (Tonni.Application.InvalidData error)
        {
            SelectionError = error.Message;
        }
    }
}
