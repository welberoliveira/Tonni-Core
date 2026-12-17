using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.RateLimiting;
using Tonni.Application;

namespace Tonni.Web.Pages;

[AllowAnonymous]
[EnableRateLimiting("certificado-extintores")]
public sealed class WorkshopCertificatePublicModel(WorkshopCertificateLinks links) : PageModel
{
    [BindProperty] public string? Code { get; set; }
    public WorkshopCertificatePublic? Document { get; private set; }
    public bool Unavailable { get; private set; }
    public void OnGet() => SetHeaders();

    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        SetHeaders();
        try { Document = await links.OpenAsync(Code?.Trim(), ct); return Page(); }
        catch (MissingRecord) { return NotAvailable(); }
    }

    public async Task<IActionResult> OnPostBaixarAsync(CancellationToken ct)
    {
        SetHeaders();
        try
        {
            var file = await links.DownloadAsync(Code?.Trim(), ct);
            return File(file.Content, "application/pdf", file.Name);
        }
        catch (MissingRecord) { return NotAvailable(); }
    }

    private IActionResult NotAvailable()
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
