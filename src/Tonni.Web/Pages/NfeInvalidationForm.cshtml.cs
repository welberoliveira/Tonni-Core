using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class NfeInvalidationFormModel(NfeInvalidations service) : RecordForm
{
    [BindProperty] public NfeInvalidationInput Input { get; set; } = new(Guid.Empty, NfeInvalidations.CurrentYear, 1, 0, 0, null);
    public NfeInvalidationPreview? Preview { get; private set; }
    public FiscalIssuerView Issuer { get; private set; } = null!;
    public bool Configured => service.Configured;
    public string Root => Request.PathBase + NfeInvalidations.Path;
    public string FormPath => Root + "/novo";

    public async Task OnGetAsync(CancellationToken ct)
    {
        Issuer = await service.IssuerAsync(ct);
        Input = Input with { Operation = Guid.NewGuid() };
    }

    public Task<IActionResult> OnPostPreviaAsync(CancellationToken ct) => ApplyAsync(preview: true, ct);
    public Task<IActionResult> OnPostConfirmarAsync(CancellationToken ct) => ApplyAsync(preview: false, ct);

    private async Task<IActionResult> ApplyAsync(bool preview, CancellationToken ct)
    {
        Issuer = await service.IssuerAsync(ct);
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os campos do pedido de inutilização.");
            if (!preview)
            {
                var id = await service.QueueAsync(Input, ct);
                TempData["RegistroSalvo"] = "Pedido colocado na fila de Homologação.";
                return LocalRedirect($"{Root}/{id:D}");
            }
            Preview = await service.PreviewAsync(Input, ct);
            Input = Preview.Input with { Fingerprint = Preview.Fingerprint };
            ModelState.Remove("Input.Fingerprint");
            return Page();
        }
        catch (Tonni.Application.InvalidData error) { return FormError(error.Message); }
        catch (ConcurrentEdit error) { return FormError(error.Message, StatusCodes.Status409Conflict); }
    }
}
