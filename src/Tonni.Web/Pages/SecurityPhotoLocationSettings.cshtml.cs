using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class SecurityPhotoLocationSettingsModel(WorkService work, Access access) : PageModel
{
    [BindProperty] public SecurityPhotoLocationConfiguration Input { get; set; } = new(false, 1);
    public string Company => access.Unit.Company;
    public string? Error { get; private set; }

    public async Task OnGetAsync(CancellationToken ct) => Input = await work.ReadSecurityPhotoLocationAsync(ct);

    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        try
        {
            if (!ModelState.IsValid) throw new InvalidData("Confira a configuração de localização.");
            await work.SaveSecurityPhotoLocationAsync(Input, ct);
            TempData["RegistroSalvo"] = "Configuração de localização nas fotos salva.";
            return RedirectToPage();
        }
        catch (InvalidData error)
        {
            Error = error.Message;
            Response.StatusCode = StatusCodes.Status400BadRequest;
            return Page();
        }
        catch (ConcurrentEdit error)
        {
            ModelState.Clear();
            await OnGetAsync(ct);
            Error = error.Message;
            Response.StatusCode = StatusCodes.Status409Conflict;
            return Page();
        }
    }
}
