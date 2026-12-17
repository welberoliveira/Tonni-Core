using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class ClimateCommissionBatchModel(ClimateCosts costs) : ClimateCostPage(costs)
{
    [BindProperty] public string? Confirmation { get; set; }
    public ClimateCommissionBatch? Batch { get; private set; }
    public string Path => $"{Request.PathBase}/custos/comissoes/retroativas";

    public void OnGet()
    {
        Costs.Require(true);
        var day = ClimateCosts.Today;
        From = new DateOnly(day.Year, day.Month, 1);
        To = day;
    }

    public async Task<IActionResult> OnPostPreviaAsync(CancellationToken ct)
    {
        try
        {
            CheckDates();
            Batch = await Costs.PreviewCommissionsAsync(From!.Value, To!.Value, ct);
            Confirmation = Batch.Confirmation;
            ModelState.Remove(nameof(Confirmation));
            return Page();
        }
        catch (Tonni.Application.InvalidData error) { return FormError(error.Message); }
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        try
        {
            CheckDates();
            var count = await Costs.GenerateCommissionsAsync(From!.Value, To!.Value, Confirmation, ct);
            TempData["RegistroSalvo"] = count == 1 ? "Uma comissão retroativa gerada." : $"{count} comissões retroativas geradas.";
            return LocalRedirect(Link("/comissoes"));
        }
        catch (Tonni.Application.InvalidData error) { return FormError(error.Message); }
        catch (ConcurrentEdit error) { return FormError(error.Message, 409); }
    }

    private void CheckDates()
    {
        Costs.Require(true);
        if (!ModelState.IsValid || !From.HasValue || !To.HasValue)
            throw new Tonni.Application.InvalidData("Informe o início e o fim do período.");
    }
}
