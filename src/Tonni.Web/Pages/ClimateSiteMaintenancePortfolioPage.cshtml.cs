using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class ClimateSiteMaintenancePortfolioPageModel(ClimateSiteMaintenance service) : PageModel
{
    public ClimateSiteMaintenancePortfolio? Portfolio { get; private set; }
    public ClimateSiteMaintenancePlaces? Places { get; private set; }
    public string Search { get; private set; } = "";
    public string Status { get; private set; } = "";
    public bool Manage => service.Manage;
    public string Address => Request.PathBase + ClimateSiteMaintenance.PortfolioPath;

    public async Task OnGetAsync(string? q, string? situacao, int? pagina, bool gerar, CancellationToken ct)
    {
        Search = q?.Trim() ?? "";
        Status = situacao?.Trim() ?? "";
        if (gerar) Places = await service.IssuancePlacesAsync(Search, pagina ?? 1, ct);
        else Portfolio = await service.PortfolioAsync(Search, Status, pagina ?? 1, ct);
    }

    public string PageLink(int page) => QueryHelpers.AddQueryString(Address, new Dictionary<string, string?>
    {
        ["q"] = Search, ["situacao"] = Places is null ? Status : null,
        ["pagina"] = page.ToString(System.Globalization.CultureInfo.InvariantCulture), ["gerar"] = Places is null ? null : "true"
    });

    public string LocalPlan(Guid id) => $"{Request.PathBase}/locais/{id:D}{ClimateSiteMaintenance.Suffix}";
}
