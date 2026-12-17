using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class SstPcmsoNoticeSettingsModel(SstPcmso service) : RecordForm
{
    [BindProperty] public SstPcmsoNoticeInput Input { get; set; } = new(false, null, null);
    [BindProperty] public bool NotifyEmployer { get; set; }
    [BindProperty] public string? EmployerEmail { get; set; }
    [BindProperty(SupportsGet = true, Name = "unidade")] public Guid? ReturnSite { get; set; }
    public SstPcmsoNoticeConfiguration Detail { get; private set; } = null!;
    public string Root => Request.PathBase + SstPcmso.ConferencePath;
    public string Back => Root + ScopeQuery;
    public string FormAddress => $"{Root}/{Detail.SiteId:D}/convocacao{ScopeQuery}";
    private string ScopeQuery => ReturnSite == Detail.SiteId ? $"?unidade={Detail.SiteId:D}" : "";

    public async Task OnGetAsync([FromRoute] Guid id, CancellationToken ct)
    {
        Detail = await service.ReadNoticeSettingAsync(id, ct);
        Input = new(Detail.Enabled, Detail.Time, Detail.Place, Detail.Version);
        NotifyEmployer = Detail.NotifyEmployer;
        EmployerEmail = Detail.EmployerEmail;
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] Guid id, CancellationToken ct)
    {
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira a configuração da convocação.");
            await service.SaveNoticeSettingAsync(id, Input with { NotifyEmployer = NotifyEmployer, EmployerEmail = EmployerEmail }, ct);
            TempData["RegistroSalvo"] = "Configuração da convocação salva.";
            Detail = await service.ReadNoticeSettingAsync(id, ct);
            return LocalRedirect(Back);
        }
        catch (Tonni.Application.InvalidData error)
        {
            Detail = await service.ReadNoticeSettingAsync(id, ct);
            return FormError(error.Message);
        }
        catch (ConcurrentEdit error)
        {
            await OnGetAsync(id, ct);
            ModelState.Clear();
            return FormError(error.Message, 409);
        }
    }
}
