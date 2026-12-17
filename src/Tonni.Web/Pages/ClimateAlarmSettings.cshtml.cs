using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class ClimateAlarmSettingsModel(ClimateCompanyIdentity identity) : PageModel
{
    [BindProperty] public bool Enabled { get; set; }
    [BindProperty] public bool Outside { get; set; }
    [BindProperty] public bool Target { get; set; }
    [BindProperty] public bool Restart { get; set; }
    [BindProperty] public bool Warming { get; set; }
    [BindProperty] public bool ControllerLost { get; set; }
    [BindProperty] public bool BoardLost { get; set; }
    [BindProperty] public bool Diagnosis { get; set; }
    [BindProperty] public int Version { get; set; }
    public bool MayEdit => identity.MayConfigureAlarmOrders;
    public string Address => Request.PathBase + ClimateAlarmOrderSettings.Path;
    public string? Error { get; private set; }

    public async Task OnGetAsync(CancellationToken ct)
    {
        var settings = await identity.ReadAlarmOrderSettingsAsync(ct);
        Enabled = settings.Enabled;
        Version = settings.Version;
        Outside = settings.Options.Outside;
        Target = settings.Options.Target;
        Restart = settings.Options.Restart;
        Warming = settings.Options.Warming;
        ControllerLost = settings.Options.ControllerLost;
        BoardLost = settings.Options.BoardLost;
        Diagnosis = settings.Options.Diagnosis;
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        try
        {
            if (!ModelState.IsValid) throw new InvalidData("Confira os cenários selecionados.");
            var options = new ClimateAlarmOrderOptions(Outside, Target, Restart, Warming, Diagnosis, ControllerLost, BoardLost);
            await identity.SaveAlarmOrderSettingsAsync(new(Enabled, options, Version), ct);
            TempData["RegistroSalvo"] = "Configuração de OS automática salva.";
            return LocalRedirect(Address);
        }
        catch (InvalidData error) { return Fail(error.Message, 400); }
        catch (ConcurrentEdit error) { return Fail(error.Message, 409); }
    }

    private IActionResult Fail(string message, int status)
    {
        Error = message;
        Response.StatusCode = status;
        return Page();
    }
}
