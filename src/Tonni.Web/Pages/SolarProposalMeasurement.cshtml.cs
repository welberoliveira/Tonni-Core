using System.Security.Cryptography;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.RateLimiting;
using Tonni.Application;

namespace Tonni.Web.Pages;

[AllowAnonymous]
[EnableRateLimiting(SolarEngineering.PublicProposalPolicy)]
public sealed class SolarProposalMeasurementModel(SolarEngineering engineering, ProductSession session, IWebHostEnvironment environment) : PageModel
{
    public SolarMeasurementFrame? Plan { get; private set; }
    public bool Fallback { get; private set; }
    public bool Simulation => environment.IsDevelopment();
    public string Nonce { get; } = Convert.ToBase64String(RandomNumberGenerator.GetBytes(24));
    public string PublicLocation => $"{session.PublicOrigin}{Request.PathBase}{SolarEngineering.PublicProposalPath}";

    public Task<IActionResult> OnGetAsync(string? fallback, CancellationToken ct) =>
        RenderAsync(fallback, SolarEngineering.ViewMeasurementEvent, true, ct);

    public Task<IActionResult> OnPostAsync(string? ticket, string? evento, CancellationToken ct) => RenderAsync(ticket, evento, false, ct);

    private async Task<IActionResult> RenderAsync(string? ticket, string? eventName, bool fallback, CancellationToken ct)
    {
        var headers = Response.Headers;
        headers.CacheControl = "no-store";
        headers["Referrer-Policy"] = "no-referrer";
        headers["X-Robots-Tag"] = "noindex, nofollow";
        var vendors = Simulation ? "" : " https://www.googletagmanager.com https://connect.facebook.net";
        var network = Simulation ? "'none'" :
            "https://www.googletagmanager.com https://*.google-analytics.com https://*.analytics.google.com https://www.facebook.com";
        var images = Simulation ? "'none'" : network + " https://www.google.com https://*.g.doubleclick.net";
        var frames = Simulation ? "'none'" : "https://www.googletagmanager.com";
        headers["Content-Security-Policy"] = $"sandbox allow-scripts; default-src 'none'; script-src 'nonce-{Nonce}'{vendors}; "
            + $"connect-src {network}; img-src {images}; frame-src {frames}; frame-ancestors 'self'; base-uri 'none'; form-action 'none'";
        Plan = await engineering.UseProposalMeasurementAsync(ticket, eventName, fallback, ct);
        Fallback = fallback;
        return Plan is null ? StatusCode(StatusCodes.Status204NoContent) : Page();
    }
}
