using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.RateLimiting;
using Tonni.Application;

namespace Tonni.Web.Pages;

[AllowAnonymous]
[EnableRateLimiting("documento-agua")]
public sealed class WaterDocumentPublicModel(WaterDocumentDeliveries documents) : PageModel
{
    [BindProperty] public string? Code { get; set; }
    public WaterDocumentPublic? Document { get; private set; }
    public bool Unavailable { get; private set; }

    public void OnGet() => SetHeaders();

    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        SetHeaders();
        try { Document = await documents.OpenAsync(Code, ct); return Page(); }
        catch (MissingRecord) { return NotAvailable(); }
    }

    public async Task<IActionResult> OnPostBaixarAsync(CancellationToken ct)
    {
        SetHeaders();
        try
        {
            var file = await documents.DownloadAsync(Code, ct);
            return File(file.Content, "application/pdf", file.Name);
        }
        catch (MissingRecord) { return NotAvailable(); }
    }

    private IActionResult NotAvailable()
    {
        Unavailable = true;
        ModelState.Clear();
        Code = null;
        Response.StatusCode = StatusCodes.Status404NotFound;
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
