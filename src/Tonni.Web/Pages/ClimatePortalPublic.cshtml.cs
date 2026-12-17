using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.RateLimiting;
using Tonni.Application;

namespace Tonni.Web.Pages;

[AllowAnonymous]
[EnableRateLimiting("portal-climatizacao")]
public sealed class ClimatePortalPublicModel(ClimatePortal service) : PageModel
{
    [BindProperty] public string? Code { get; set; }
    public ClimatePortalPreview? Document { get; private set; }
    public bool Unavailable { get; private set; }
    public void OnGet() => SetHeaders();

    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        SetHeaders();
        try { Document = await service.AccessAsync(Code?.Trim(), ct); return Page(); }
        catch (MissingRecord) { return InvalidLink(); }
    }

    public async Task<IActionResult> OnPostBaixarAsync(CancellationToken ct)
    {
        SetHeaders();
        try
        {
            var file = await service.DownloadAsync(Code?.Trim(), ct);
            return File(file.Content, "application/pdf", file.Name);
        }
        catch (MissingRecord) { return InvalidLink(); }
    }

    private IActionResult InvalidLink()
    {
        Unavailable = true;
        ModelState.Clear();
        Code = null;
        Response.StatusCode = 404;
        return Page();
    }

    private void SetHeaders()
    {
        Response.Headers.CacheControl = "no-store";
        Response.Headers["Referrer-Policy"] = "no-referrer";
        Response.Headers["X-Robots-Tag"] = "noindex, nofollow";
        Response.Headers.XContentTypeOptions = "nosniff";
    }
}
