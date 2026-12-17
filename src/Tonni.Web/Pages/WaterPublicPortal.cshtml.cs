using System.Security.Cryptography;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Tonni.Application;

namespace Tonni.Web.Pages;

[AllowAnonymous]
[EnableRateLimiting("pedido-publico")]
public sealed class WaterPublicPortalModel(WaterPublicOrders orders, IDataProtectionProvider protection) : RecordForm
{
    private ITimeLimitedDataProtector Quotes => protection.CreateProtector("Tonni.Agua.PedidoPublico.Previa.v1").ToTimeLimitedDataProtector();
    [BindProperty] public WaterPublicInput Input { get; set; } = new(Guid.Empty, Guid.Empty, 1, null, null, null, null, null,
        null, null, null, WaterPublicOrders.Modes[0], WaterPublicOrders.Payments[0]);
    [BindProperty] public string? Confirmation { get; set; }
    public WaterPublicCatalog Catalog { get; private set; } = null!;
    public WaterPublicQuote? Quote { get; private set; }
    public string Key { get; private set; } = "";
    public string? Protocol { get; private set; }
    public string Destination => $"{Request.PathBase}/pedir/{Key}";

    public async Task<IActionResult> OnGetAsync([FromRoute] string? key, CancellationToken ct)
    {
        SetHeaders();
        if (key is null) return NotFound();
        try { Catalog = await orders.CatalogAsync(key, true, ct); }
        catch (MissingRecord) { return NotFound(); }
        Key = key;
        Input = Input with { Operation = Guid.NewGuid() };
        return Page();
    }

    public Task<IActionResult> OnPostPreviaAsync([FromRoute] string? key, CancellationToken ct) => ProcessAsync(key, false, ct);
    public Task<IActionResult> OnPostAsync([FromRoute] string? key, CancellationToken ct) => ProcessAsync(key, true, ct);

    private async Task<IActionResult> ProcessAsync(string? key, bool submit, CancellationToken ct)
    {
        SetHeaders();
        if (key is null) return NotFound();
        Key = key;
        try
        {
            Catalog = await orders.CatalogAsync(key, false, ct);
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os dados do pedido.");
            if (submit)
            {
                var revision = Confirmation is { Length: > 0 and <= 1024 }
                    ? Quotes.Unprotect(Confirmation) : throw new Tonni.Application.InvalidData("Calcule a prévia antes de enviar o pedido.");
                Protocol = await orders.SubmitAsync(key, Input, revision, ct);
            }
            else
            {
                Quote = await orders.PreviewAsync(key, Input, ct);
                Confirmation = Quotes.Protect(Quote.Revision, TimeSpan.FromMinutes(20));
                ModelState.Remove(nameof(Confirmation));
            }
            return Page();
        }
        catch (MissingRecord) { return NotFound(); }
        catch (ConcurrentEdit error) { return FormError(error.Message, StatusCodes.Status409Conflict); }
        catch (Tonni.Application.InvalidData error) { return FormError(error.Message); }
        catch (CryptographicException) { return FormError("A prévia expirou ou foi alterada. Calcule novamente antes de enviar."); }
    }

    private void SetHeaders()
    {
        Response.Headers["X-Robots-Tag"] = "noindex, nofollow";
        Response.Headers["Referrer-Policy"] = "no-referrer";
    }
}
