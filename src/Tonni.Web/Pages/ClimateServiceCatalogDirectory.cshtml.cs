using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public abstract class ClimateServiceCatalogPage : RecordForm
{
    [BindProperty(SupportsGet = true, Name = "situacao")] public string? State { get; set; }
    [BindProperty(SupportsGet = true, Name = "tamanho")] public int? Size { get; set; }
    public string Root => Request.PathBase + ClimateServiceCatalog.Path;
    public string Link(string suffix = "", string? state = null, int? page = null) =>
        QueryHelpers.AddQueryString(Root + suffix, new Dictionary<string, string?>
        {
            ["q"] = Search,
            ["situacao"] = state ?? State,
            ["tamanho"] = Size?.ToString(CultureInfo.InvariantCulture),
            ["p"] = (page ?? PageNumber) is > 1 and int number ? number.ToString(CultureInfo.InvariantCulture) : null
        });
}

public sealed class ClimateServiceCatalogDirectoryModel(ClimateServiceCatalog catalog) : ClimateServiceCatalogPage
{
    public ClimateServiceCatalogEntry? Detail { get; private set; }
    public ClimateServiceCatalogDirectory? Directory { get; private set; }
    public bool MayManage => catalog.MayManage;
    public bool MayReadPrices => catalog.MayReadPrices;

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        if (!ModelState.IsValid) throw new InvalidData("Confira os filtros do catálogo.");
        if (id is Guid key) Detail = await catalog.ReadAsync(key, ct);
        else
        {
            Directory = await catalog.DirectoryAsync(Search, State, PageNumber ?? 1, Size ?? 30, ct);
            PageNumber = Directory.Page;
            State = Directory.State;
        }
        return Page();
    }
}
