using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class ClimateRecordedPreventiveVisitModel(ClimateVisitRegistration visits, ClimatePlans plans, Access access) : PageModel
{
    public sealed class Fields
    {
        public Guid Operation { get; set; } = Guid.NewGuid();
        public Guid Place { get; set; }
        public DateOnly? Day { get; set; }
        public TimeOnly? Time { get; set; }
        public Guid? Technician { get; set; }
        public string? CleaningProduct { get; set; }
        public List<AssetFields> Items { get; set; } = [];
    }
    public sealed class AssetFields
    {
        public Guid Equipment { get; set; }
        public string? Service { get; set; }
        public string? Temperature { get; set; }
        public string? Note { get; set; }
    }

    [BindProperty] public Fields Input { get; set; } = new();
    public IReadOnlyList<RecordedVisitOption> Sites { get; private set; } = [];
    public IReadOnlyList<RecordedVisitOption> Equipment { get; private set; } = [];
    public IReadOnlyList<ClimateChoice> Technicians { get; private set; } = [];
    public ClimatePreventiveVisitResult? Result { get; private set; }
    public string? Error { get; private set; }
    public bool MayAssign => access.Unit.Administrator;
    public DateOnly Today => ClimateAgenda.LocalDay(DateTimeOffset.UtcNow);
    public string Address => Request.PathBase + ClimateVisitRegistration.PreventivePath;
    public string Back => $"{Request.PathBase}/ordens/novo";

    public async Task OnGetAsync(Guid? local, Guid? equipamento, Guid? registro, CancellationToken ct)
    {
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira o local e o equipamento.");
        if (registro is Guid id)
        {
            Result = await visits.PreventiveResultAsync(id, ct);
            return;
        }
        visits.RequireRegistration();
        Input.Day = Today;
        Input.Place = local ?? Guid.Empty;
        await LoadAsync(equipamento, ct);
        if (Input.Place != Guid.Empty && Sites.All(row => row.PlaceId != Input.Place)) throw new MissingRecord();
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        visits.RequireRegistration();
        try
        {
            if (!ModelState.IsValid || !Input.Day.HasValue)
                throw new Tonni.Application.InvalidData("Confira o local, a data e os serviços de cada equipamento.");
            var entries = Input.Items.Select(item => new ClimatePreventiveAssetInput(item.Equipment, item.Service, item.Temperature, item.Note)).ToArray();
            var result = await visits.RegisterPreventivesAsync(new(Input.Operation, Input.Place, Input.Day.Value,
                Input.Time, Input.Technician, Input.CleaningProduct, entries), ct);
            return LocalRedirect($"{Address}?registro={result.Id:D}");
        }
        catch (Tonni.Application.InvalidData error) { Error = error.Message; Response.StatusCode = 400; }
        catch (ConcurrentEdit error) { Error = error.Message; Response.StatusCode = 409; }
        await LoadAsync(null, ct);
        return Page();
    }

    private async Task LoadAsync(Guid? selected, CancellationToken ct)
    {
        var options = await visits.OptionsAsync(ct);
        Sites = options.DistinctBy(row => row.PlaceId).ToArray();
        if (selected is Guid asset)
        {
            var equipment = options.SingleOrDefault(row => row.Id == asset && (Input.Place == Guid.Empty || row.PlaceId == Input.Place))
                ?? throw new MissingRecord();
            Input.Place = equipment.PlaceId;
            Input.Items.Add(new() { Equipment = asset });
        }
        Equipment = options.Where(row => row.PlaceId == Input.Place).ToArray();
        if (MayAssign && Equipment.Count != 0) Technicians = await plans.TechniciansAsync(ct);
        if (Input.Items.Count == 0) Input.Items.Add(new());
    }
}
