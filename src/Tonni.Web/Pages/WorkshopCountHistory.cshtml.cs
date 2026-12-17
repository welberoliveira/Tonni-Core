using System.Globalization;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class WorkshopCountHistoryModel(WorkshopCounting counting, WorkshopInventory stock) : PageModel
{
    public IReadOnlyList<WorkshopCountHeader> Rows { get; private set; } = [];
    public WorkshopCountDetail? Detail { get; private set; }
    public string? Search { get; private set; }
    public int PageNumber { get; private set; }
    public const int PageSize = 25;
    public bool MayManage => stock.MayManage;

    public static string Address(HttpRequest request, Guid? id, string? search, int? page)
    {
        var path = $"{request.PathBase}/inventario/contagens";
        if (id.HasValue) path += $"/{id.Value:D}";
        return QueryHelpers.AddQueryString(path, new Dictionary<string, string?>
        {
            ["q"] = search, ["p"] = page is > 1 ? page.Value.ToString(CultureInfo.InvariantCulture) : null
        });
    }

    public string Link(Guid? id = null, int? page = null) => Address(Request, id, Search, page ?? PageNumber);

    public async Task OnGetAsync(Guid? id, string? q, int? p, CancellationToken ct)
    {
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os filtros das contagens.");
        Search = q;
        PageNumber = Math.Clamp(p ?? 1, 1, 10000);
        if (id.HasValue) Detail = await counting.GetAsync(id.Value, ct);
        else Rows = await counting.ListAsync(Search, PageNumber, PageSize, ct);
    }
}
