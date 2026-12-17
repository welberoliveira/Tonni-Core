using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class SolarTermSignatureFormModel(SolarHandoverSignatures service, ProductSession session) : RecordForm
{
    [BindProperty] public string? Signer { get; set; }
    [BindProperty] public string? Email { get; set; }
    [BindProperty] public DateOnly? ExpiresOn { get; set; } = SolarHandoverSignatures.Today.AddDays(7);
    public SolarSigningHistory History { get; private set; } = null!;
    public string? ShareLink { get; private set; }
    public string Back { get; private set; } = "";
    public string FormPath => Back + "/assinatura";

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid id, Guid? invite, CancellationToken ct)
    {
        await LoadAsync(id, ct);
        if (invite is Guid selected)
        {
            var secret = await service.ShareCodeAsync(id, selected, ct);
            ShareLink = Address(session, Request, secret);
        }
        return Page();
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] Guid id, CancellationToken ct)
    {
        try
        {
            if (!ModelState.IsValid || !ExpiresOn.HasValue) throw new InvalidData("Informe uma validade para o convite.");
            var invite = await service.CreateAsync(id, new(Signer, Email, ExpiresOn.Value), ct);
            return LocalRedirect($"{DeliveryAddress(Request, id)}/assinatura?invite={invite:D}");
        }
        catch (InvalidData error) { await LoadAsync(id, ct); return FormError(error.Message); }
        catch (ConcurrentEdit error) { await LoadAsync(id, ct); return FormError(error.Message, 409); }
    }

    public async Task<IActionResult> OnPostRevogarAsync([FromRoute] Guid id, Guid invite, int version, CancellationToken ct)
    {
        try
        {
            await service.RevokeAsync(id, invite, version, ct);
            TempData["RegistroSalvo"] = "Convite revogado.";
            return LocalRedirect(DeliveryAddress(Request, id) + "/assinatura");
        }
        catch (InvalidData error) { await LoadAsync(id, ct); return FormError(error.Message); }
        catch (ConcurrentEdit error) { await LoadAsync(id, ct); return FormError(error.Message, 409); }
    }

    public async Task<IActionResult> OnGetComprovanteAsync([FromRoute] Guid id, Guid invite, CancellationToken ct)
    {
        SetHeaders(Response);
        var file = await service.ReceiptAsync(id, invite, ct);
        return File(file.Content, file.Media, file.Name);
    }

    internal static void SetHeaders(HttpResponse response)
    {
        response.Headers.CacheControl = "no-store";
        response.Headers["Referrer-Policy"] = "no-referrer";
    }

    internal static string Address(ProductSession session, HttpRequest request, string secret) =>
        $"{session.PublicOrigin?.TrimEnd('/')}{request.PathBase}{SolarHandoverSignatures.PublicPath}#acesso={secret}";

    private static string DeliveryAddress(HttpRequest request, Guid id) =>
        $"{request.PathBase}{SolarEngineering.DeliveryPath}/{id:D}";

    private async Task LoadAsync(Guid id, CancellationToken ct)
    {
        SetHeaders(Response);
        Back = DeliveryAddress(Request, id);
        History = await service.HistoryAsync(id, ct);
    }
}
