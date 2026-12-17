using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class ClimateQuoteStylePageModel(ClimateCompanyIdentity identity) : RecordForm
{
    [BindProperty] public ClimateQuoteStyleInput Input { get; set; } = new(ClimateQuotePresentation.Institutional, 0);
    public bool MayEdit => identity.MayEdit;
    public string SettingsAddress => Request.PathBase + ClimateQuotePresentation.Path;
    public string Back => Request.PathBase + ClimateCompanyIdentity.Path;

    public async Task OnGetAsync(CancellationToken ct) => Input = await identity.ReadQuoteStyleAsync(ct);

    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        identity.RequireEditor();
        try
        {
            if (!ModelState.IsValid) throw new InvalidData("Confira o estilo escolhido e a versão da configuração.");
            await identity.SaveQuoteStyleAsync(Input, ct);
            TempData["RegistroSalvo"] = "Estilo do orçamento salvo.";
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
}
