using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.RateLimiting;
using Tonni.Application;

namespace Tonni.Web.Pages;

[AllowAnonymous]
[EnableRateLimiting("portal-climatizacao")]
public sealed class ClimateSiteMaintenanceVerificationPageModel(ClimateSiteMaintenance service) : PageModel
{
    [BindProperty] public string? Code { get; set; }
    public ClimateSiteMaintenanceVerification? Edition { get; private set; }
    public bool Unavailable { get; private set; }

    public void OnGet() => SetHeaders();

    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        SetHeaders();
        try { Edition = await service.VerifyAsync(Code, ct); }
        catch (MissingRecord)
        {
            Unavailable = true;
            ModelState.Clear();
            Code = null;
            Response.StatusCode = 404;
        }
        return Page();
    }

    private void SetHeaders()
    {
        Response.Headers.CacheControl = "no-store";
        Response.Headers["Referrer-Policy"] = "no-referrer";
        Response.Headers["X-Robots-Tag"] = "noindex, nofollow";
    }
}
