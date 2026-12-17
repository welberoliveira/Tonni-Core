using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;
using Tonni.Modules;

namespace Tonni.Web.Pages;

public sealed class ToolsModel(Access access, Product product, ExternalEstimates estimates) : PageModel
{
    public Product Product => product;
    public SolarEstimate? Solar { get; private set; }
    public RouteEstimate? Route { get; private set; }
    public bool MayUseRouteCosts => WaterRouteCosts.CanAccess(product, access.Unit);
    public string RouteCostLink => Route is { } route ? QueryHelpers.AddQueryString($"{Request.PathBase}/simulador", new Dictionary<string, string?>
    {
        ["quilometragem"] = route.Kilometres > 0 ? route.Kilometres.ToString(CultureInfo.InvariantCulture) : null,
        ["paradas"] = route.Sequence.Length.ToString(CultureInfo.InvariantCulture)
    }) : $"{Request.PathBase}/simulador";
    public void OnGet()
    {
        access.Require(Permission.Operations);
        if (product.Slug is not ("agua-e-gas" or "energia-solar")) throw new MissingRecord();
    }

    public async Task<IActionResult> OnPostSolarAsync(double latitude, double longitude, double power, double loss, CancellationToken ct)
    {
        if (!ModelState.IsValid) throw new InvalidData("Informe os valores numéricos do dimensionamento.");
        Solar = await estimates.SolarAsync(new SolarInput(latitude, longitude, power, loss), ct);
        return Page();
    }

    public async Task<IActionResult> OnPostRotaAsync(double latitude, double longitude, string addresses, CancellationToken ct)
    {
        if (!ModelState.IsValid) throw new InvalidData("Informe as coordenadas e os endereços.");
        var stops = (addresses ?? "").Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Select((address, index) => new DeliveryPoint(index + 1, address)).ToArray();
        Route = await estimates.RouteAsync(new RouteInput(latitude, longitude, stops), ct);
        return Page();
    }
}
