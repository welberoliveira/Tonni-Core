using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class ClimateCostRatesModel(ClimateCosts costs) : ClimateCostPage(costs)
{
    [BindProperty] public string? Hourly { get; set; }
    [BindProperty] public string? Kilometer { get; set; }
    [BindProperty] public int Version { get; set; }

    public async Task OnGetAsync(CancellationToken ct)
    {
        Costs.Require(true);
        var current = await Costs.RatesAsync(ct);
        Hourly = current.Hourly?.ToString("0.00", Portuguese);
        Kilometer = current.Kilometer?.ToString("0.00", Portuguese);
        Version = current.Version;
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        Costs.Require(true);
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os dados das tarifas.");
            await Costs.SetRatesAsync(new(ReadDecimal(Hourly, "Valor por hora"), ReadDecimal(Kilometer, "Valor por quilômetro"), Version), ct);
            TempData["RegistroSalvo"] = "Tarifas da filial salvas.";
            return LocalRedirect(Link());
        }
        catch (Tonni.Application.InvalidData error) { return FormError(error.Message); }
        catch (ConcurrentEdit error) { return FormError(error.Message, 409); }
    }
}
