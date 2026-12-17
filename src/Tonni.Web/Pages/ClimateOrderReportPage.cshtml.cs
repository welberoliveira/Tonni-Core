using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class ClimateOrderReportPageModel(ClimateCompanyIdentity identity) : RecordForm
{
    [BindProperty] public ClimateReportInput Input { get; set; } = new(ClimateReportLayout.Default().Sections, "", false, 0);
    public bool MayEdit => identity.MayEdit;
    public string SettingsAddress => Request.PathBase + ClimateReportLayout.Path;
    public string CompanyAddress => Request.PathBase + ClimateCompanyIdentity.Path;

    public async Task OnGetAsync(CancellationToken ct) => Input = await identity.ReadOrderReportAsync(ct);

    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        identity.RequireEditor();
        try
        {
            if (!ModelState.IsValid) throw new InvalidData("Confira a configuração e as seções do relatório.");
            await identity.SaveOrderReportAsync(Input, ct);
            TempData["RegistroSalvo"] = "Configuração do relatório salva.";
            return LocalRedirect(SettingsAddress);
        }
        catch (InvalidData error) { return FormError(error.Message); }
        catch (ConcurrentEdit error)
        {
            ModelState.Clear();
            await OnGetAsync(ct);
            return FormError(error.Message, StatusCodes.Status409Conflict);
        }
    }

    public async Task<IActionResult> OnGetExemploAsync(CancellationToken ct)
    {
        var example = await identity.ReadOrderReportAsync(ct);
        return File(await identity.PreviewOrderReportAsync(example, ct), "application/pdf", "exemplo-relatorio-de-os.pdf");
    }

    public async Task<IActionResult> OnPostExemploAsync(CancellationToken ct)
    {
        try
        {
            if (!ModelState.IsValid) throw new InvalidData("Confira a configuração e as seções do relatório.");
            return File(await identity.PreviewOrderReportAsync(Input, ct), "application/pdf", "exemplo-relatorio-de-os.pdf");
        }
        catch (InvalidData error) { return FormError(error.Message); }
    }
}
