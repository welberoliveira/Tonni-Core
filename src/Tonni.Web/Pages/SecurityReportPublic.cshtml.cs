using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.RateLimiting;
using Tonni.Application;

namespace Tonni.Web.Pages;

[AllowAnonymous]
[EnableRateLimiting("relatorio-visita-publico")]
public sealed class SecurityReportPublicModel(SecurityReportDeliveries reports) : PageModel
{
    [BindProperty] public string? Code { get; set; }
    public SecurityReportPublic? Report { get; private set; }
    public bool Unavailable { get; private set; }

    public void OnGet() => SetHeaders();

    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        SetHeaders();
        try { Report = await reports.OpenAsync(Code, ct); return Page(); }
        catch (MissingRecord) { return NotAvailable(); }
    }

    public async Task<IActionResult> OnPostBaixarAsync(CancellationToken ct)
    {
        SetHeaders();
        try
        {
            var pdf = await reports.DownloadAsync(Code, ct);
            return File(pdf.Content, "application/pdf", pdf.Name);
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
