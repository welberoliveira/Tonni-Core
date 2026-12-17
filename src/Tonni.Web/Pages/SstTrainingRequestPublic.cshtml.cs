using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Tonni.Application;

namespace Tonni.Web.Pages;

[AllowAnonymous]
[EnableRateLimiting("solicitar-treinamento")]
public sealed class SstTrainingRequestPublicModel(SstTrainingRequestPortal portal) : RecordForm
{
    public sealed class Fields
    {
        public string? Name { get; set; }
        public string? Title { get; set; }
        public DateOnly? Day { get; set; }
        public string? Note { get; set; }
    }
    [BindProperty] public Fields Input { get; set; } = new();
    public SstTrainingRequestForm? RequestForm { get; private set; }
    public string? Protocol { get; private set; }
    public string PortalAddress => Request.PathBase + SstTrainingRequestPortal.PublicPath;

    public IActionResult OnGet() { ProtectResponse(); return Page(); }

    public async Task<IActionResult> OnPostAbrirAsync(string? codigo, CancellationToken ct)
    {
        ProtectResponse();
        try { RequestForm = await portal.OpenAsync(codigo, ct); return Page(); }
        catch (InvalidData error) { return FormError(error.Message); }
    }

    public async Task<IActionResult> OnPostSolicitarAsync(string? ticket, CancellationToken ct)
    {
        ProtectResponse();
        try
        {
            if (!ModelState.IsValid) throw new InvalidData("Confira os dados antes de enviar.");
            Protocol = await portal.SubmitAsync(ticket, new(Input.Name, Input.Title, Input.Day, Input.Note), ct);
            return Page();
        }
        catch (InvalidData error)
        {
            try { RequestForm = await portal.ResumeAsync(ticket, ct); }
            catch (InvalidData unavailable) { return FormError(unavailable.Message); }
            return FormError(error.Message);
        }
    }

    private void ProtectResponse()
    {
        Response.Headers["X-Robots-Tag"] = "noindex, nofollow";
        Response.Headers.CacheControl = "no-store";
        Response.Headers["Referrer-Policy"] = "no-referrer";
    }
}
