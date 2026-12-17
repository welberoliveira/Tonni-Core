using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class WaterDeliveryFormModel(WaterDeliveryRouting routes, TeamAdministration team) : WaterDeliveryPageModel
{
    [BindProperty] public WaterRouteInput Input { get; set; } = new(Guid.Empty, null, null, null, null, null);
    [BindProperty] public double? Latitude { get; set; }
    [BindProperty] public double? Longitude { get; set; }
    public WaterRouteDetail? Detail { get; private set; }
    public WaterRoutePreview? Preview { get; private set; }
    public WaterRouteOptimization? Optimization { get; private set; }
    public IReadOnlyList<WaterDispatchOrder> Choices { get; private set; } = [];
    public IReadOnlyList<TeamMember> Couriers { get; private set; } = [];
    public string Back => Detail is { } item ? Address($"/{item.Route.Id:D}") : Address("");
    public string Action(string? handler = null) => Address(Detail is { } item ? $"/{item.Route.Id:D}/editar" : "/novo", handler);

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, [FromQuery(Name = "tentativa")] Guid? attempt, CancellationToken ct)
    {
        routes.Require(true);
        if (id.HasValue)
        {
            Detail = await routes.DetailAsync(id.Value, ct);
            if (Detail.Route.Status != WaterDeliveryRouting.Planned) return LocalRedirect(Back);
            var route = Detail.Route;
            Input = new(Guid.NewGuid(), route.Day, route.CourierId, route.Vehicle,
                string.Join('\n', Detail.Stops.Select(row => WaterDeliveryRouting.StopInput(row.Order, row.Window))),
                WaterRouteCostForm.Display(route.Distance), route.Version);
        }
        else Input = Input with { Operation = Guid.NewGuid(), Day = WaterPricing.Today };
        await LoadChoicesAsync(id, ct);
        if (!id.HasValue && attempt.HasValue)
        {
            try
            {
                var retry = await routes.RetryChoiceAsync(attempt.Value, ct);
                Input = Input with { Stops = retry.Order.Number };
                if (!Choices.Any(row => row.Order.Id == retry.Order.Id)) Choices = [retry, .. Choices];
            }
            catch (ConcurrentEdit error) { return FormError(error.Message, 409); }
        }
        return Page();
    }

    public Task<IActionResult> OnPostAsync([FromRoute] Guid? id, CancellationToken ct) => ProcessAsync(id, "salvar", ct);
    public Task<IActionResult> OnPostPreviaAsync([FromRoute] Guid? id, CancellationToken ct) => ProcessAsync(id, "previa", ct);
    public Task<IActionResult> OnPostOtimizarAsync([FromRoute] Guid? id, CancellationToken ct) => ProcessAsync(id, "otimizar", ct);

    private async Task<IActionResult> ProcessAsync(Guid? id, string action, CancellationToken ct)
    {
        routes.Require(true);
        if (id.HasValue)
        {
            Detail = await routes.DetailAsync(id.Value, ct);
            if (Detail.Route.Status != WaterDeliveryRouting.Planned) return LocalRedirect(Back);
        }
        await LoadChoicesAsync(id, ct);
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os dados da rota.");
            if (action == "salvar")
            {
                var saved = await routes.SaveAsync(id, Input, ct);
                TempData["RegistroSalvo"] = "Rota programada.";
                return LocalRedirect(Address($"/{saved:D}"));
            }
            if (action == "otimizar")
            {
                if (Latitude is not double lat || Longitude is not double lon)
                    throw new Tonni.Application.InvalidData("Informe a latitude e a longitude da base para otimizar a sequência.");
                Optimization = await routes.OptimizeAsync(id, Input, lat, lon, ct);
                Input = Input with { Stops = Optimization.Stops, Distance = WaterRouteCostForm.Display(Optimization.Distance) ?? Input.Distance };
                ModelState.Remove("Input.Stops");
                ModelState.Remove("Input.Distance");
            }
            Preview = await routes.PreviewAsync(id, Input, ct);
            return Page();
        }
        catch (ConcurrentEdit error) { return FormError(error.Message, 409); }
        catch (ExternalUnavailable error) { return FormError(error.Message, 503); }
        catch (Tonni.Application.InvalidData error) { return FormError(error.Message); }
    }

    private async Task LoadChoicesAsync(Guid? id, CancellationToken ct)
    {
        Couriers = await team.AssigneesAsync(ct);
        Choices = await routes.ChoicesAsync(id, ct);
    }
}
