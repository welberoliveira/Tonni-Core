using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class SecurityVisitTimeSettingsModel(WorkService work, Access access) : PageModel
{
    [BindProperty] public SecurityVisitTimingConfiguration Input { get; set; } =
        new(SecurityVisitTiming.Disabled, SecurityVisitTiming.Disabled, 1);
    public string Company => access.Unit.Company;
    public string? Error { get; private set; }

    public async Task OnGetAsync(CancellationToken ct) => Input = await work.ReadSecurityVisitTimingAsync(ct);

    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os tempos selecionados.");
            await work.SaveSecurityVisitTimingAsync(Input, ct);
            TempData["RegistroSalvo"] = "Configuração de tempos salva.";
            return RedirectToPage();
        }
        catch (Tonni.Application.InvalidData error)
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
