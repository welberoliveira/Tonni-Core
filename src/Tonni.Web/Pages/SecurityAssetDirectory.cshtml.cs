using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class SecurityAssetDirectoryModel(SecurityAssets assets, SecurityOperations operations, Access access) : PageModel
{
    public const int PageSize = 25;
    public IReadOnlyList<SecurityAssetRow> Rows { get; private set; } = [];
    public IReadOnlyList<SecurityOption> Clients { get; private set; } = [];
    public bool HasNextPage { get; private set; }
    public IReadOnlyList<SecurityOption> Sites { get; private set; } = [];
    public IReadOnlyList<SecurityOption> Systems { get; private set; } = [];
    public SecurityAssetRow? Detail { get; private set; }
    public SecurityAssetFilter Filter { get; private set; } = new();
    public int PageNumber { get; private set; }
    public bool MaySchedule => access.Unit.Administrator;
    public bool MayReadClient => access.Unit.Can(Tonni.Modules.Permission.Clients);

    public string Link(string suffix = "", int? page = null, string? handler = null) =>
        Address(Request, suffix, Filter, page ?? PageNumber, handler);

    public static string Address(HttpRequest request, string suffix = "", Guid? site = null, Guid? system = null) =>
        Address(request, suffix, new SecurityAssetFilter(SiteId: site, SystemId: system));

    public static string Address(HttpRequest request, string suffix, SecurityAssetFilter filter, int? page = null, string? handler = null) =>
        QueryHelpers.AddQueryString(request.PathBase + "/equipamentos" + suffix, new Dictionary<string, string?>
        {
            ["cliente"] = filter.ClientUnitId?.ToString("D"), ["unidade"] = filter.SiteId?.ToString("D"), ["sistema"] = filter.SystemId?.ToString("D"),
            ["q"] = filter.Search, ["situacao"] = filter.Active == true ? null : filter.Situation,
            ["p"] = page is > 1 ? page.Value.ToString(CultureInfo.InvariantCulture) : null,
            ["handler"] = handler
        });

    public async Task OnGetAsync(Guid? id, Guid? cliente, Guid? unidade, Guid? sistema, string? q, string? situacao, bool arquivados,
        int? p, CancellationToken ct)
    {
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os filtros dos equipamentos.");
        Filter = SecurityAssetFilter.FromQuery(q, cliente, unidade, sistema, situacao, arquivados);
        PageNumber = Math.Clamp(p ?? 1, 1, 10000);
        if (id.HasValue)
        {
            Detail = await assets.DetailAsync(id.Value, ct);
            return;
        }
        Clients = await assets.FilterClientsAsync(ct);
        Sites = await operations.SiteOptionsAsync(ct, includeArchived: true);
        Systems = await operations.SystemOptionsAsync(ct, includeArchived: true);
        var batch = await assets.ListAsync(Filter, (PageNumber - 1) * PageSize, PageSize + 1, ct);
        HasNextPage = batch.Count > PageSize && PageNumber < 10000;
        Rows = batch.Take(PageSize).ToArray();
    }

    public async Task<IActionResult> OnPostSituacaoAsync(Guid id, int version, bool active, Guid? cliente, Guid? unidade, Guid? sistema, string? q,
        string? situacao, bool arquivados, int? p, CancellationToken ct)
    {
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira a situação do equipamento.");
        var filter = SecurityAssetFilter.FromQuery(q, cliente, unidade, sistema, situacao, arquivados);
        await assets.SetActiveAsync(id, active, version, ct);
        TempData["RegistroSalvo"] = active ? "Equipamento restaurado." : "Equipamento arquivado.";
        return LocalRedirect(Address(Request, $"/{id:D}", filter, Math.Clamp(p ?? 1, 1, 10000)));
    }
}
