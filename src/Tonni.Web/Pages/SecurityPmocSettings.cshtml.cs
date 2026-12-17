using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class SecurityPmocSettingsModel(SecurityPmoc pmoc, Access access) : RecordForm
{
    [BindProperty] public SecurityPmocConfiguration Input { get; set; } = new(false, 1);
    public string Company => access.Unit.Company;

    public async Task OnGetAsync(CancellationToken ct) => Input = await pmoc.SettingsAsync(ct);

    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        if (!ModelState.IsValid) return FormError("Confira a configuração do PMOC.");
        try
        {
            await pmoc.ConfigureAsync(Input, ct);
            TempData["RegistroSalvo"] = "Configuração do PMOC salva.";
            return LocalRedirect(Request.PathBase + SecurityPmoc.SettingsPath);
        }
        catch (ConcurrentEdit error)
        {
            ModelState.Clear();
            await OnGetAsync(ct);
            return FormError(error.Message, StatusCodes.Status409Conflict);
        }
    }
}
