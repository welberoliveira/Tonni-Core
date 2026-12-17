using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class SolarProposalTrackingSettingsModel(SolarEngineering service) : RecordForm
{
    [BindProperty] public SolarProposalTrackingSettings Input { get; set; } = new();
    public SolarProposalTrackingOverview Overview { get; private set; } = null!;
    public string FormAddress => Request.PathBase + SolarEngineering.TrackingSettingsPath;

    public async Task OnGetAsync(CancellationToken ct)
    {
        Overview = await service.TrackingOverviewAsync(ct);
        Input = Overview.Settings;
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        try
        {
            if (!ModelState.IsValid) throw new InvalidData("Confira os campos de rastreamento da proposta.");
            await service.SaveTrackingSettingsAsync(Input, ct);
            TempData["RegistroSalvo"] = "Rastreamento de propostas salvo nesta filial.";
            return LocalRedirect(FormAddress);
        }
        catch (InvalidData error)
        {
            Overview = await service.TrackingOverviewAsync(ct);
            return FormError(error.Message);
        }
        catch (ConcurrentEdit error)
        {
            Overview = await service.TrackingOverviewAsync(ct);
            Input = Overview.Settings;
            ModelState.Clear();
            return FormError(error.Message, 409);
        }
    }
}
