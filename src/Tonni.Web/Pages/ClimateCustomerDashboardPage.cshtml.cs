using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.RateLimiting;
using Tonni.Application;

namespace Tonni.Web.Pages;

[AllowAnonymous]
[EnableRateLimiting("portal-climatizacao")]
public sealed class ClimateCustomerDashboardPageModel(ClimateCustomerSpace space) : PageModel
{
    public ClimateCustomerDashboard Dashboard { get; private set; } = null!;
    public string Root => ClimateCustomerBrowserSession.Root(Request, Dashboard.Header.ClientId);

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid cliente, string? aba, Guid? local, string? situacao, int? p, Guid? equipamento, CancellationToken ct)
    {
        ClimateCustomerBrowserSession.Protect(Response);
        if (!ModelState.IsValid) return BadRequest();
        try
        {
            Dashboard = await space.ReadAsync(cliente, ClimateCustomerBrowserSession.Read(Request), aba, local, situacao, p ?? 1, ct, equipamento);
            return Page();
        }
        catch (AccessDenied) { return LocalRedirect(Request.PathBase + ClimateCustomerSpace.LoginPath(cliente)); }
        catch (MissingRecord) { return NotFound(); }
    }

    public async Task<IActionResult> OnPostSairAsync([FromRoute] Guid cliente, CancellationToken ct)
    {
        ClimateCustomerBrowserSession.Protect(Response);
        await space.SignOutAsync(cliente, ClimateCustomerBrowserSession.Read(Request), ct);
        ClimateCustomerBrowserSession.Clear(HttpContext, cliente);
        return LocalRedirect(Request.PathBase + ClimateCustomerSpace.LoginPath(cliente));
    }
}
