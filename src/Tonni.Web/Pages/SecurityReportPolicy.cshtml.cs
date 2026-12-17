using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class SecurityReportPolicyModel(SecurityReportDeliveries reports, Access access) : PageModel
{
    [BindProperty] public bool Automatico { get; set; }
    [BindProperty] public int Versao { get; set; }
    public string Branch => access.Unit.Branch;
    public bool CanManageCompany => access.CanManageCompany;
    public string? Error { get; private set; }

    public async Task OnGetAsync(CancellationToken ct)
    {
        var current = await reports.SettingsAsync(ct);
        Automatico = current.Automatic;
        Versao = current.Version;
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira a configuração de envio.");
        try
        {
            await reports.ChangeSettingsAsync(new(Automatico, Versao), ct);
            TempData["RegistroSalvo"] = "Configuração de envio salva.";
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
    }
}
