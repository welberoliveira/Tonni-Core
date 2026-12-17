using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed record RentalStorefrontChrome(RentalStorefrontPresentation Presentation, string Catalog, string About, string Banner, bool AboutPage);

[AllowAnonymous]
[EnableRateLimiting("catalogo-locacao")]
public sealed class RentalCatalogPublicModel(RentalPublicCatalog catalog) : RecordForm
{
    public Guid Key { get; private set; }
    public RentalPublicPage Catalog { get; private set; } = new([], 1, false);
    public bool AboutPage { get; private set; }
    public string Destination => $"{Request.PathBase}{RentalPublicCatalog.StorefrontPath}/{Key:D}";
    public string List(int page) => QueryHelpers.AddQueryString(Destination, new Dictionary<string, string?> { ["q"] = Search, ["p"] = page.ToString() });

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid key, [FromRoute] string? area, CancellationToken ct)
    {
        SetHeaders(Response);
        Key = key;
        try
        {
            if (!ModelState.IsValid) throw new InvalidData("Confira os filtros do catálogo.");
            AboutPage = string.Equals(area, "sobre", StringComparison.OrdinalIgnoreCase);
            if (AboutPage)
            {
                var site = await catalog.PublicSiteAsync(key, ct);
                if (!site.ShowAbout) return NotFound();
                Catalog = new([], 1, false) { Presentation = site };
            }
            else Catalog = await catalog.PublicCatalogAsync(key, Search, PageNumber ?? 1, ct);
            return Page();
        }
        catch (MissingRecord) { return NotFound(); }
        catch (InvalidData error) { return FormError(error.Message); }
    }

    public async Task<IActionResult> OnGetBannerAsync([FromRoute] Guid key, CancellationToken ct)
    {
        SetHeaders(Response);
        try
        {
            var image = await catalog.SiteBannerAsync(key, ct);
            return File(image.Bytes, image.ContentType);
        }
        catch (MissingRecord) { return NotFound(); }
    }

    internal static void SetHeaders(HttpResponse response)
    {
        response.Headers["X-Robots-Tag"] = "noindex, nofollow";
        response.Headers["Referrer-Policy"] = "no-referrer";
        response.Headers["Cache-Control"] = "no-store";
    }
}
