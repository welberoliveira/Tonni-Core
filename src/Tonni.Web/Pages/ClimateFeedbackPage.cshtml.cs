using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class ClimateFeedbackPageModel(ClimateFeedback service, Access access) : RecordForm
{
    [BindProperty(SupportsGet = true, Name = "respondidas")] public bool ResponsesOnly { get; set; }
    [BindProperty] public bool Enabled { get; set; }
    [BindProperty] public bool WhatsApp { get; set; }
    [BindProperty] public int Version { get; set; }

    public bool CanManage => ClimateFeedback.CanManage(access.Unit);
    public bool CanOpenOrder => access.Unit.Can(Tonni.Modules.Permission.Operations) && access.Unit.Administrator;
    public ClimateFeedbackPolicy Policy { get; private set; } = null!;
    public ClimateFeedbackReport Report { get; private set; } = null!;
    public int CurrentPage => Math.Clamp(PageNumber ?? 1, 1, 3000);

    public async Task OnGetAsync(CancellationToken ct)
    {
        Policy = await service.PolicyAsync(ct);
        Report = await service.ReportAsync(ResponsesOnly, CurrentPage, ct);
        Enabled = Policy.Enabled;
        WhatsApp = Policy.WhatsApp;
        Version = Policy.Version;
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        try
        {
            await service.SavePolicyAsync(Enabled, WhatsApp, Version, ct);
            TempData["RegistroSalvo"] = "Configuração da avaliação salva.";
            return RedirectToPage("/ClimateFeedbackPage");
        }
        catch (Tonni.Application.InvalidData error)
        {
            await OnGetAsync(ct);
            return FormError(error.Message);
        }
        catch (ConcurrentEdit error)
        {
            await OnGetAsync(ct);
            ModelState.Clear();
            return FormError(error.Message, 409);
        }
    }
}
