using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class ClimateRenewalSignatureFormModel(ClimateRenewalSignatures service, ProductSession session) : RecordForm
{
    [BindProperty] public string? Signer { get; set; }
    [BindProperty] public string? Email { get; set; }
    [BindProperty] public DateOnly? ExpiresOn { get; set; } = ClimatePortal.Today.AddDays(7);
    public bool MayManage => service.Manage;
    public ClimateSigningHistory History { get; private set; } = null!;
    public string? ShareLink { get; private set; }
    public string Back { get; private set; } = "";
    public string FormPath { get; private set; } = "";

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid contract, [FromRoute] Guid renewal, CancellationToken ct)
    {
        await LoadAsync(contract, renewal, ct);
        return Page();
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] Guid contract, [FromRoute] Guid renewal, CancellationToken ct)
    {
        try
        {
            if (!ModelState.IsValid || !ExpiresOn.HasValue) throw new Tonni.Application.InvalidData("Informe uma validade para a assinatura.");
            var secret = await service.CreateAsync(contract, renewal, new(Signer, Email, ExpiresOn.Value), ct);
            ShareLink = Address(session, Request, secret);
            Email = null;
            ModelState.Clear();
            await LoadAsync(contract, renewal, ct);
            return Page();
        }
        catch (Tonni.Application.InvalidData error) { await LoadAsync(contract, renewal, ct); return FormError(error.Message); }
        catch (ConcurrentEdit error) { await LoadAsync(contract, renewal, ct); return FormError(error.Message, 409); }
    }

    public async Task<IActionResult> OnPostRevogarAsync([FromRoute] Guid contract, [FromRoute] Guid renewal, Guid invite, int version, CancellationToken ct)
    {
        await service.RevokeAsync(contract, renewal, invite, version, ct);
        TempData["RegistroSalvo"] = "Convite revogado.";
        return LocalRedirect($"{Request.PathBase}/contratos/{contract:D}/renovacoes/{renewal:D}/assinatura");
    }

    public async Task<IActionResult> OnGetComprovanteAsync([FromRoute] Guid contract, [FromRoute] Guid renewal, Guid invite, CancellationToken ct)
    {
        var file = await service.ReceiptAsync(contract, renewal, invite, ct);
        return File(file.Content, "application/pdf", file.Name);
    }

    internal static string Address(ProductSession session, HttpRequest request, string secret) =>
        $"{session.PublicOrigin?.TrimEnd('/')}{request.PathBase}{ClimateRenewalSignatures.PublicPath}#acesso={secret}";

    private async Task LoadAsync(Guid contract, Guid renewal, CancellationToken ct)
    {
        var path = $"{Request.PathBase}/contratos/{contract:D}";
        Back = $"{path}#renovacao-{renewal:D}";
        FormPath = $"{path}/renovacoes/{renewal:D}/assinatura";
        History = await service.HistoryAsync(contract, renewal, ct);
    }
}
