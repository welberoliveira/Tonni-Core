using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class SolarHandoverTermSettingsModel(SolarEngineering engineering) : RecordForm
{
    [BindProperty] public SolarHandoverTermDefaults Input { get; set; } = new();
    [BindProperty] public string? TermPrefix { get; set; }
    [BindProperty] public int? NextTermNumber { get; set; }
    [BindProperty] public bool ElectronicSignature { get; set; }
    public bool SeriesExhausted => Input.AvailableNumber > 999;
    public IReadOnlyList<SolarEngineeringOption> Templates { get; private set; } = [];
    public string FormAddress => Request.PathBase + SolarEngineering.HandoverTermSettingsPath;

    public async Task OnGetAsync(CancellationToken ct)
    {
        Input = await engineering.HandoverTermSettingsAsync(ct);
        ElectronicSignature = Input.ElectronicSignature == true;
        TermPrefix = Input.Numbering?.Prefix;
        NextTermNumber = SeriesExhausted ? Input.Numbering?.NextNumber : Input.AvailableNumber ?? Input.Numbering?.NextNumber;
        Templates = await engineering.HandoverTermTemplatesAsync(ct);
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        try
        {
            if (!ModelState.IsValid) throw new InvalidData("Confira os campos do termo de entrega.");
            await engineering.SaveHandoverTermSettingsAsync(Input with { Numbering = new(TermPrefix, NextTermNumber), ElectronicSignature = ElectronicSignature }, ct);
            TempData["RegistroSalvo"] = "Padrões do termo de entrega salvos.";
            return LocalRedirect(FormAddress);
        }
        catch (InvalidData error) { Templates = await engineering.HandoverTermTemplatesAsync(ct); return FormError(error.Message); }
        catch (ConcurrentEdit error) { Templates = await engineering.HandoverTermTemplatesAsync(ct); return FormError(error.Message, 409); }
    }
}
