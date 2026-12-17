using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class SecurityEquipmentSettingsModel(WorkService work, Access access) : PageModel
{
    [BindProperty] public SecurityEquipmentConfiguration Input { get; set; } = new(true, 1);
    public string Company => access.Unit.Company;
    public string? Error { get; private set; }

    public async Task OnGetAsync(CancellationToken ct) => Input = await work.ReadSecurityEquipmentConfigurationAsync(ct);

    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira a configuração dos equipamentos.");
            await work.SaveSecurityEquipmentConfigurationAsync(Input, ct);
            TempData["RegistroSalvo"] = "Configuração dos equipamentos salva.";
            return RedirectToPage();
        }
        catch (ConcurrentEdit error)
        {
            ModelState.Clear();
            await OnGetAsync(ct);
            Error = error.Message;
            Response.StatusCode = StatusCodes.Status409Conflict;
            return Page();
        }
        catch (Tonni.Application.InvalidData error)
        {
            Error = error.Message;
            Response.StatusCode = StatusCodes.Status400BadRequest;
            return Page();
        }
    }
}
