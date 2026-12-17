using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Tonni.Application;

namespace Tonni.Web.Pages;

[AllowAnonymous]
[EnableRateLimiting("portal-climatizacao")]
public sealed class ClimateQrPublicModel(ClimateQrRequests requests) : RecordForm
{
    [BindProperty] public string? Key { get; set; }
    [BindProperty] public Guid Operation { get; set; }
    [BindProperty] public string? Contact { get; set; }
    [BindProperty] public string? Email { get; set; }
    [BindProperty] public string? Phone { get; set; }
    [BindProperty] public string? Description { get; set; }
    public string? Protocol { get; private set; }
    public bool Unavailable { get; private set; }
    public string FormPath => $"{Request.PathBase}{ClimateQrRequests.PublicPath}";

    public void OnGet()
    {
        SetHeaders();
        Operation = Guid.NewGuid();
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        SetHeaders();
        if (!ModelState.IsValid) return FormError("Confira os dados da solicitação.");
        try
        {
            Protocol = await requests.SubmitAsync(Key?.Trim(), new(Operation, Contact, Email, Phone, Description), ct);
            return Page();
        }
        catch (Tonni.Application.InvalidData error) { return FormError(error.Message); }
        catch (ConcurrentEdit error) { return FormError(error.Message, 409); }
        catch (MissingRecord)
        {
            Unavailable = true;
            return FormError("Solicitação por QR indisponível. Entre em contato com a equipe de atendimento.", 404);
        }
    }

    private void SetHeaders()
    {
        Response.Headers.CacheControl = "no-store";
        Response.Headers["Referrer-Policy"] = "no-referrer";
        Response.Headers["X-Robots-Tag"] = "noindex, nofollow";
    }
}
