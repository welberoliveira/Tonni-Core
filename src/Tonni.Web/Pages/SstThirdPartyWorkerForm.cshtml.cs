using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class SstThirdPartyWorkerFormModel(SstThirdPartyPortal portal) : RecordForm
{
    [BindProperty] public SstPortalWorkerInput Input { get; set; } = new(null, null, null, null, null);
    public SstPortalWorker? Worker { get; private set; }
    public SstPortalOptions Options { get; private set; } = new([], []);
    public string Root => $"{Request.PathBase}{SstThirdPartyAccess.Path}";
    public string FormAddress => Worker is { } worker ? $"{Root}/trabalhadores/{worker.Id:D}/editar" : $"{Root}/trabalhadores/novo";

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        await LoadAsync(id, ct);
        if (Worker is { Active: false }) return LocalRedirect(Root);
        if (Worker is { } worker) Input = worker.Input;
        return Page();
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        await LoadAsync(id, ct);
        if (!ModelState.IsValid) return FormError("Confira os campos do trabalhador.");
        try
        {
            await portal.SaveWorkerAsync(id, Input, ct);
            TempData["RegistroSalvo"] = "Cadastro do trabalhador salvo.";
            return LocalRedirect(Root);
        }
        catch (Tonni.Application.InvalidData error) { return FormError(error.Message); }
        catch (ConcurrentEdit error) { return FormError(error.Message, 409); }
    }

    private async Task LoadAsync(Guid? id, CancellationToken ct)
    {
        Options = await portal.OptionsAsync(ct);
        if (id is Guid key) Worker = await portal.WorkerAsync(key, ct);
    }
}
