using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;
using Tonni.Modules;

namespace Tonni.Web.Pages;

public sealed class SecurityServicesModel(SecurityServiceCatalog catalog, Access access) : RecordForm
{
    public const int PageSize = 30;
    public int PageIndex => Math.Clamp(PageNumber ?? 1, 1, 10000);
    public SecurityService[] Rows { get; private set; } = [];
    public SecurityService? Detail { get; private set; }
    public bool MayManage => access.Unit.Administrator;

    public async Task OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        if (id.HasValue) Detail = await catalog.GetAsync(id.Value, ct);
        else Rows = await catalog.ListAsync(Search, Archived, (PageIndex - 1) * PageSize, PageSize, ct);
    }

    public async Task<IActionResult> OnPostSituacaoAsync(Guid id, bool active, int version, CancellationToken ct)
    {
        try
        {
            await catalog.SetActiveAsync(id, active, version, ct);
            return Saved("/SecurityServices", id, active ? "Serviço restaurado." : "Serviço arquivado.");
        }
        catch (ConcurrentEdit error)
        {
            Detail = await catalog.GetAsync(id, ct);
            return FormError(error.Message, StatusCodes.Status409Conflict);
        }
    }

    public string Form(Guid? id) => Address(Request, "servicos", id, Search, PageNumber, Archived);
    public string ListAddress(int? index = null) => CatalogAddress(Request, Search, index ?? PageNumber, Archived);

    internal static string CatalogAddress(HttpRequest request, string? search, int? index, bool archived, Guid? id = null) =>
        QueryHelpers.AddQueryString(request.PathBase + SecurityServiceCatalog.Path + (id is Guid service ? $"/{service:D}" : ""),
            new Dictionary<string, string?>
            {
                ["q"] = search,
                ["p"] = index?.ToString(System.Globalization.CultureInfo.InvariantCulture),
                ["arquivados"] = archived ? "true" : null
            });
}
