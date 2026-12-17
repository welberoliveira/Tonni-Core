using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class RentalPlanModel(RentalPlanPortal portal, Access access) : PageModel
{
    [BindProperty(SupportsGet = true, Name = "q")] public string? Search { get; set; }
    [BindProperty(SupportsGet = true, Name = "situacao")] public string? Status { get; set; }
    [BindProperty(SupportsGet = true, Name = "p")] public int? PageNumber { get; set; }
    public string Company => access.Unit.Company;
    public RentalPlanPage Directory { get; private set; } = new(null, null, [], 1, false);
    public RentalPlanDetail? Detail { get; private set; }

    public async Task OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        if (id is Guid invoice) Detail = await portal.ReadAsync(invoice, ct);
        else Directory = await portal.ListAsync(Search, Status, PageNumber ?? 1, ct);
    }

    public string Address(Guid? id = null, int? page = null) => QueryHelpers.AddQueryString(
        Request.PathBase + RentalPlanPortal.Path + (id is Guid invoice ? $"/{invoice:D}" : ""),
        new Dictionary<string, string?>
        {
            ["q"] = string.IsNullOrWhiteSpace(Search) ? null : Search,
            ["situacao"] = string.IsNullOrEmpty(Status) ? null : Status,
            ["p"] = (page ?? PageNumber) is > 1 and int index ? index.ToString(System.Globalization.CultureInfo.InvariantCulture) : null
        });
}
