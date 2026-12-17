using System.Globalization;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class WorkshopServiceCatalogDirectoryModel(WorkshopServiceCatalog catalog) : PageModel
{
    public WorkshopCatalogServicePage Listing { get; private set; } = null!;
    public WorkshopCatalogServiceRow? Detail { get; private set; }
    public bool Manage => catalog.Manage;
    public bool SeeFinancial => catalog.SeeFinancial;
    public string Root => Request.PathBase + WorkshopServiceCatalog.Path;

    public async Task OnGetAsync(Guid? id, string? q, string? situacao, int? pagina, CancellationToken ct)
    {
        if (!ModelState.IsValid) throw new InvalidData("Confira os filtros do catálogo.");
        if (id is Guid key) Detail = await catalog.ReadAsync(key, ct);
        else Listing = await catalog.BrowseAsync(q, situacao, pagina ?? 1, ct);
    }

    public string Link(string path = "", int? page = null) => QueryHelpers.AddQueryString(Root + path,
        new Dictionary<string, string?> { ["q"] = Listing?.Search ?? Request.Query["q"].FirstOrDefault(),
            ["situacao"] = Listing?.Status ?? Request.Query["situacao"].FirstOrDefault(),
            ["pagina"] = (page ?? Listing?.Page)?.ToString(CultureInfo.InvariantCulture) ?? Request.Query["pagina"].FirstOrDefault() });

    public static string Rate(decimal? value) => value.HasValue ? value.Value.ToString("0.##", CultureInfo.GetCultureInfo("pt-BR")) + "%" : "—";
}
