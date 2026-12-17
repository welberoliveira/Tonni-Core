using System.Security.Cryptography;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Tonni.Application;

namespace Tonni.Web.Pages;

[AllowAnonymous]
[EnableRateLimiting("catalogo-locacao")]
public sealed class RentalCatalogSubmitModel(RentalPublicCatalog catalog, IDataProtectionProvider protection) : RecordForm
{
    private ITimeLimitedDataProtector Proof => protection.CreateProtector("Tonni.Locacao.Catalogo.Previa.v1").ToTimeLimitedDataProtector();
    [BindProperty] public RentalCatalogRequestInput Input { get; set; } = new(Guid.Empty, Guid.Empty, null, null, null, null, null, null);
    [BindProperty] public string? Confirmation { get; set; }
    public RentalPublicItem Equipment { get; private set; } = null!;
    public RentalCatalogEstimate? Estimate { get; private set; }
    public string? Protocol { get; private set; }
    public string CatalogAddress { get; private set; } = "";
    public string Destination => $"{CatalogAddress}/{Equipment.Id:D}";

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid key, [FromRoute] Guid listing, CancellationToken ct)
    {
        RentalCatalogPublicModel.SetHeaders(Response);
        try
        {
            await LoadAsync(key, listing, ct);
            var today = RentalAvailability.Today;
            Input = Input with { Operation = Guid.NewGuid(), Listing = listing, From = today, Until = today.AddDays(1) };
            return Page();
        }
        catch (MissingRecord) { return NotFound(); }
    }

    public Task<IActionResult> OnPostPreviaAsync([FromRoute] Guid key, [FromRoute] Guid listing, CancellationToken ct) =>
        ProcessAsync(key, listing, false, ct);

    public Task<IActionResult> OnPostAsync([FromRoute] Guid key, [FromRoute] Guid listing, CancellationToken ct) =>
        ProcessAsync(key, listing, true, ct);

    private async Task LoadAsync(Guid key, Guid listing, CancellationToken ct)
    {
        CatalogAddress = $"{Request.PathBase}{RentalPublicCatalog.StorefrontPath}/{key:D}";
        Equipment = await catalog.PublicItemAsync(key, listing, ct);
    }

    private async Task<IActionResult> ProcessAsync(Guid key, Guid listing, bool submit, CancellationToken ct)
    {
        RentalCatalogPublicModel.SetHeaders(Response);
        try
        {
            await LoadAsync(key, listing, ct);
            if (!ModelState.IsValid) throw new InvalidData("Confira os dados da solicitação.");
            var data = Input with { Listing = listing };
            if (submit)
            {
                var stamp = Confirmation is { Length: > 0 and <= 1024 } token
                    ? Proof.Unprotect(token) : throw new InvalidData("Confira a prévia antes de solicitar o orçamento.");
                Protocol = await catalog.SubmitAsync(key, data, stamp, ct);
            }
            else
            {
                Estimate = await catalog.PreviewRequestAsync(key, data, ct);
                Confirmation = Estimate.Available ? Proof.Protect(Estimate.Revision, TimeSpan.FromMinutes(20)) : null;
                ModelState.Remove(nameof(Confirmation));
            }
            return Page();
        }
        catch (MissingRecord) { return NotFound(); }
        catch (InvalidData error) { return FormError(error.Message); }
        catch (ConcurrentEdit error) { return FormError(error.Message, 409); }
        catch (CryptographicException) { return FormError("A prévia expirou ou foi alterada. Calcule uma nova prévia."); }
    }
}
