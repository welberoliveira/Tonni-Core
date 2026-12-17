using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class SecurityAssetFieldSettingsModel(WorkService work, Access access) : RecordForm
{
    [BindProperty] public int Version { get; set; }
    [BindProperty] public string[] Required { get; set; } = [];
    public string Company => access.Unit.Company;

    public async Task OnGetAsync(CancellationToken ct)
    {
        var current = await work.ReadSecurityAssetFieldsAsync(ct);
        (Version, Required) = (current.Version, current.Required);
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        if (!ModelState.IsValid) return FormError("Confira os campos selecionados.");
        try
        {
            await work.SaveSecurityAssetFieldsAsync(new(Version, Required), ct);
            TempData["RegistroSalvo"] = "Configuração dos campos salva.";
            return RedirectToPage();
        }
        catch (ConcurrentEdit error)
        {
            ModelState.Clear();
            await OnGetAsync(ct);
            return FormError(error.Message, StatusCodes.Status409Conflict);
        }
        catch (Tonni.Application.InvalidData error) { return FormError(error.Message); }
    }
}
