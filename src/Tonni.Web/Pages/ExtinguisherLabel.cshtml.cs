using Microsoft.AspNetCore.Mvc.RazorPages;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class ExtinguisherLabelModel(ExtinguisherAssets assets, ProductSession session) : PageModel
{
    public ExtinguisherAssetRow Asset { get; private set; } = null!;
    public string Image { get; private set; } = "";

    public async Task OnGetAsync(Guid id, CancellationToken ct)
    {
        Asset = await assets.FindAsync(id, ct);
        var url = $"{session.PublicOrigin}{session.Product.Prefix}{ExtinguisherAssets.Path}?id={Asset.Id:D}";
        Image = QrLabel.Render(url);
        Response.Headers.CacheControl = "private, no-store";
    }
}
