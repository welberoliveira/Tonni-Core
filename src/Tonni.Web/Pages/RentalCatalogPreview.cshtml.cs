using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class RentalCatalogPreviewModel(RentalPublicCatalog catalog) : RecordForm
{
    public RentalPublicPage Catalog { get; private set; } = new([], 1, false);
    public bool AboutPage { get; private set; }
    public string Base => $"{Request.PathBase}{RentalPublicCatalog.Path}/previa";
    public string List(int page) => QueryHelpers.AddQueryString(Base, new Dictionary<string, string?> { ["q"] = Search, ["p"] = page.ToString() });

    public async Task<IActionResult> OnGetAsync(bool sobre, CancellationToken ct)
    {
        try
        {
            if (!ModelState.IsValid) throw new InvalidData("Confira os filtros do catálogo.");
            AboutPage = sobre;
            Catalog = await catalog.PreviewCatalogAsync(Search, PageNumber ?? 1, ct);
            if (AboutPage && Catalog.Presentation?.ShowAbout != true) return NotFound();
            return Page();
        }
        catch (InvalidData error) { return FormError(error.Message); }
    }

    public async Task<IActionResult> OnGetBannerAsync(CancellationToken ct)
    {
        Response.Headers["Cache-Control"] = "no-store";
        var image = await catalog.SiteBannerAsync(null, ct);
        return File(image.Bytes, image.ContentType);
    }
}
