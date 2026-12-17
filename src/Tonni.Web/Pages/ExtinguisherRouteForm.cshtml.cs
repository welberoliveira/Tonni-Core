using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class ExtinguisherRouteFormModel(ExtinguisherRouting routing, TeamAdministration team, ExtinguisherRoutePlanning planning,
    WorkshopCarriers carriers) : RecordForm
{
    [BindProperty] public ExtinguisherRouteInput Input { get; set; } = new(Guid.NewGuid(), ExtinguisherAgendaModelDate.Today, null, null, null);
    [BindProperty] public Guid? CarrierId { get; set; }
    public IReadOnlyList<WorkshopCarrierOption> Carriers { get; private set; } = [];
    public ExtinguisherRouteDetail? Detail { get; private set; }
    public IReadOnlyList<TeamMember> Technicians { get; private set; } = [];
    public IReadOnlyList<ExtinguisherRouteChoice> Choices { get; private set; } = [];
    public bool FromPlanning { get; private set; }

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        routing.Require(true);
        if (id.HasValue)
        {
            Detail = await routing.DetailAsync(id.Value, ct);
            if (Detail.Route.Status != ExtinguisherRouting.Planned) return RedirectToPage("/ExtinguisherRoutes", new { id });
            CarrierId = Detail.Route.Carrier?.Id;
            Input = new(Guid.Empty, Detail.Route.Day, Detail.Route.TechnicianId, Detail.Route.Distance?.ToString(CultureInfo.InvariantCulture),
                string.Join('\n', Detail.Stops.Select(row => ExtinguisherRouting.StopLine(row.Stage, row.Order, row.Window, row.Address))), Detail.Route.Version);
        }
        await LoadOptionsAsync(id, ct);
        return Page();
    }

    public async Task<IActionResult> OnPostPlanejamentoAsync([FromRoute] Guid? id, string? roteiro, CancellationToken ct)
    {
        routing.Require(true);
        if (id.HasValue) throw new MissingRecord();
        Response.Headers.CacheControl = "no-store";
        Input = await planning.UseAsync(roteiro, ct);
        FromPlanning = true;
        await LoadOptionsAsync(null, ct);
        return Page();
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        routing.Require(true);
        if (id.HasValue) Detail = await routing.DetailAsync(id.Value, ct);
        try
        {
            if (!ModelState.IsValid) throw new InvalidData("Confira a data e o responsável da rota.");
            var transport = Request.Form.ContainsKey(nameof(CarrierId)) && (id.HasValue || CarrierId.HasValue)
                ? new ExtinguisherRouteTransport(CarrierId) : Input.Transport;
            return Saved("/ExtinguisherRoutes", await routing.SaveAsync(id, Input with { Transport = transport }, ct), "Programação salva.");
        }
        catch (InvalidData error) { await LoadOptionsAsync(id, ct); return FormError(error.Message); }
        catch (ConcurrentEdit error) { await LoadOptionsAsync(id, ct); return FormError(error.Message, 409); }
    }

    private async Task LoadOptionsAsync(Guid? id, CancellationToken ct)
    {
        Technicians = await team.AssigneesAsync(ct);
        Choices = await routing.ChoicesAsync(id, ct);
        Carriers = await carriers.OptionsAsync(ct);
    }
}
