using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class PestRouteFormModel(PestRouting routing) : PestRoutePageModel(routing)
{
    [BindProperty(Name = "visita", SupportsGet = true)] public Guid? Origin { get; set; }
    [BindProperty] public PestRouteInput Input { get; set; } = new(Guid.Empty, null, null, null, null);
    public PestRouteDetail? Detail { get; private set; }
    public PestRoutePreview? Preview { get; private set; }
    public IReadOnlyList<PestChoice> Teams { get; private set; } = [];
    public IReadOnlyList<PestChoice> Vehicles { get; private set; } = [];
    public IReadOnlyList<PestRouteStopView> Candidates { get; private set; } = [];
    public string Back => Detail is { Item.Record.Id: var id } ? Link($"/{id:D}") :
        Origin is Guid visit ? $"{Request.PathBase}/visitas/{visit:D}" : Link();
    public string FormAddress(string? handler = null) =>
        Link(Detail is { Item.Record.Id: var id } ? $"/{id:D}/editar" : "/novo", handler, visit: Origin);

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        Routing.Require(true);
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira a data do roteiro.");
        if (id.HasValue) Detail = await Routing.RouteAsync(id.Value, ct);
        if (Detail is { Item.Record: var row })
        {
            if (row.Status != PestRouting.Planned || Detail.Stops.Any(item => item.VisitStatus == PestVisits.Completed)) return LocalRedirect(Back);
            Input = new(Guid.NewGuid(), row.Day, row.TeamId, row.VehicleId, string.Join('\n', Detail.Stops.Select(item => item.VisitCode)), row.Version);
        }
        else Input = new(Guid.NewGuid(), Day ?? PestMonitoring.Today, Team, null, null);
        await LoadChoicesAsync(id, ct);
        if (Origin is Guid visit && !id.HasValue)
        {
            var entry = Candidates.FirstOrDefault(item => item.Stop.VisitId == visit) ?? throw new MissingRecord();
            Input = Input with { Sequence = entry.VisitCode };
        }
        return Page();
    }

    public Task<IActionResult> OnPostAsync([FromRoute] Guid? id, CancellationToken ct) => SubmitAsync(id, "Salvar", ct);
    public Task<IActionResult> OnPostPreverAsync([FromRoute] Guid? id, CancellationToken ct) => SubmitAsync(id, "Prever", ct);
    public Task<IActionResult> OnPostConsultarAsync([FromRoute] Guid? id, CancellationToken ct) => SubmitAsync(id, "Consultar", ct);

    private async Task<IActionResult> SubmitAsync(Guid? id, string action, CancellationToken ct)
    {
        Routing.Require(true);
        if (id.HasValue) Detail = await Routing.RouteAsync(id.Value, ct);
        await LoadChoicesAsync(id, ct);
        try
        {
            if (!ModelState.IsValid || Input.Day is not { Year: >= 2000 and <= 2100 })
                throw new Tonni.Application.InvalidData("Confira a data e os dados do roteiro.");
            if (action == "Consultar") return Page();
            if (action == "Prever") { Preview = await Routing.PreviewAsync(id, Input, ct); return Page(); }
            var saved = await Routing.SaveRouteAsync(id, Input, ct);
            TempData["RegistroSalvo"] = "Roteiro programado.";
            return LocalRedirect(Link($"/{saved:D}"));
        }
        catch (ConcurrentEdit error) { return FormError(error.Message, 409); }
        catch (Tonni.Application.InvalidData error) { return FormError(error.Message); }
    }

    private async Task LoadChoicesAsync(Guid? id, CancellationToken ct)
    {
        Teams = await Routing.ResourceChoicesAsync(PestRouting.Team, Detail?.Item.Record.TeamId, ct);
        Vehicles = await Routing.ResourceChoicesAsync(PestRouting.Vehicle, Detail?.Item.Record.VehicleId, ct);
        if (Input.Day is { Year: >= 2000 and <= 2100 } date)
            Candidates = await Routing.VisitsForDayAsync(date, id, ct);
    }
}
