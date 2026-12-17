using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class ClimateQuickPmocFields
{
    public Guid Operation { get; set; } = Guid.NewGuid();
    public Guid? Client { get; set; }
    public string? ClientName { get; set; }
    public Guid? Place { get; set; }
    public string? PlaceName { get; set; }
    public string? PostalCode { get; set; }
    public string? Category { get; set; }
    public Guid[] Equipment { get; set; } = [];
    public List<ClimateInitialEquipmentFields> NewEquipment { get; set; } = [];
    public string? PropertyResponsible { get; set; }
    public string? PropertyRole { get; set; }
    public string? PropertyContact { get; set; }
    public bool PrepareRoutines { get; set; }
    public Guid? Technician { get; set; }
    public int RoutineMonths { get; set; } = 3;

    public ClimateQuickPmocInput Read() => new(Operation, Client, ClientName, Place, PlaceName, PostalCode, Category,
        Equipment, NewEquipment.Select(row => row.Read()).ToArray(), PropertyResponsible, PropertyRole, PropertyContact,
        PrepareRoutines, Technician, RoutineMonths);
}

public sealed record ClimateQuickPmocEquipmentField(int Index, ClimateInitialEquipmentFields Item, IReadOnlyList<ClimateChoice> Models);

public sealed class ClimateQuickPmocFormModel(ClimateQuickPmoc service, ClimateSitePmocs pmoc, ClimateAssets assets, ClimatePlans routines, Access access) : RecordForm
{
    [BindProperty] public ClimateQuickPmocFields Input { get; set; } = new();
    [BindProperty] public string? Confirmation { get; set; }
    public string Path => Request.PathBase + ClimateQuickPmoc.Path;
    public string Back => Request.PathBase + ClimateSitePmocs.Path;
    public bool NewClient { get; private set; }
    public bool ShowForm { get; private set; }
    public bool CanStartWithNewClient => service.CanCreateClient && service.CanCreateAssets;
    public bool CanCreateAssets => service.CanCreateAssets;
    public string? SelectionError { get; private set; }
    public IReadOnlyList<ClimateSitePmocChoice> Clients { get; private set; } = [];
    public IReadOnlyList<ClimateSitePmocChoice> Places { get; private set; } = [];
    public IReadOnlyList<ClimateSitePmocAsset> Equipment { get; private set; } = [];
    public IReadOnlyList<ClimateChoice> Models { get; private set; } = [];
    public IReadOnlyList<ClimateChoice> Technicians { get; private set; } = [];
    public ClimateQuickPmocPreview? Preview { get; private set; }
    public static IReadOnlyList<string> EquipmentTypes { get; } = ["Split", "Cassete ou piso-teto", "Janela", "Multi-split", "VRF", "Chiller"];

    public async Task<IActionResult> OnGetAsync(string? modo, Guid? cliente, Guid? local, bool novoLocal, CancellationToken ct)
    {
        service.Require();
        if (!ModelState.IsValid || modo is not (null or "novo" or "existente"))
            throw new InvalidData("Confira a opção de cliente e local.");
        NewClient = modo == "novo" || modo is null && cliente is null && CanStartWithNewClient;
        if (NewClient && !CanStartWithNewClient) throw new AccessDenied();
        if (!NewClient)
        {
            Input.Client = cliente;
            Input.Place = local;
        }
        await LoadAsync(ct);
        ShowForm = NewClient || Input.Client.HasValue && (Input.Place.HasValue || CanCreateAssets && (novoLocal || Places.Count == 0))
            && Clients.Any(row => row.Id == Input.Client) && SelectionError is null;
        if (ShowForm && Input.Place is null && CanCreateAssets) Input.NewEquipment.Add(new());
        if (ShowForm && Technicians.Any(item => item.Id == access.User.Id))
        {
            Input.PrepareRoutines = true;
            Input.Technician = access.User.Id;
        }
        return Page();
    }

    public Task<IActionResult> OnPostConferirAsync(CancellationToken ct) => ReviewAsync(save: false, ct);
    public Task<IActionResult> OnPostSalvarAsync(CancellationToken ct) => ReviewAsync(save: true, ct);

    private async Task<IActionResult> ReviewAsync(bool save, CancellationToken ct)
    {
        service.Require();
        NewClient = !Input.Client.HasValue;
        ShowForm = true;
        try
        {
            if (!ModelState.IsValid) throw new InvalidData("Confira as opções e os valores informados no formulário.");
            var input = Input.Read();
            if (save)
            {
                var result = await service.SaveAsync(new(input, Confirmation), ct);
                TempData["RegistroSalvo"] = "Rascunho criado. Confira os dados e as pendências antes de emitir.";
                return LocalRedirect(Back + $"/{result.Id:D}?previa=true");
            }
            Preview = await service.PreviewAsync(input, ct);
            Confirmation = Preview.Confirmation;
            ModelState.Remove(nameof(Confirmation));
            await LoadAsync(ct);
            return Page();
        }
        catch (InvalidData error) { return await ErrorAsync(error.Message, 400, ct); }
        catch (ConcurrentEdit error) { return await ErrorAsync(error.Message, 409, ct); }
    }

    private async Task<IActionResult> ErrorAsync(string error, int status, CancellationToken ct)
    {
        Confirmation = null;
        ModelState.Remove(nameof(Confirmation));
        await LoadAsync(ct);
        return FormError(error, status);
    }

    private async Task LoadAsync(CancellationToken ct)
    {
        if (!NewClient)
        {
            Clients = await pmoc.ClientsAsync(Search, Input.Client, ct);
            if (Input.Client is Guid client)
            {
                Places = await pmoc.PlacesAsync(client, Input.Place, ct);
                if (Input.Place is Guid place)
                {
                    try { Equipment = await pmoc.EquipmentAsync(client, place, ct); }
                    catch (InvalidData error) { SelectionError = error.Message; }
                }
            }
        }
        if (CanCreateAssets) Models = await assets.ModelsAsync(ct);
        Technicians = await routines.TechniciansAsync(ct);
    }
}
