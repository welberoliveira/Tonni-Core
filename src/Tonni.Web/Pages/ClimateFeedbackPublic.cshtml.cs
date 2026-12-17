using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.RateLimiting;
using Tonni.Application;

namespace Tonni.Web.Pages;

[AllowAnonymous]
[EnableRateLimiting("portal-climatizacao")]
public sealed class ClimateFeedbackPublicModel(ClimateFeedback service) : PageModel
{
    [BindProperty] public string? Code { get; set; }
    [BindProperty] public int Rating { get; set; }
    [BindProperty] public string? Comment { get; set; }
    public ClimateFeedbackPublic? Invitation { get; private set; }
    public string? Error { get; private set; }
    public void OnGet() => SetHeaders();

    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        SetHeaders();
        try { Invitation = await service.OpenAsync(Code?.Trim(), ct); }
        catch (MissingRecord) { InvalidLink(); }
        return Page();
    }

    public async Task<IActionResult> OnPostResponderAsync(CancellationToken ct)
    {
        SetHeaders();
        try
        {
            Invitation = await service.OpenAsync(Code?.Trim(), ct);
            await service.AnswerAsync(Code?.Trim(), Rating, Comment, ct);
            Invitation = Invitation with { Answered = true };
            ModelState.Clear();
            Code = null;
        }
        catch (MissingRecord) { InvalidLink(); }
        catch (Tonni.Application.InvalidData error)
        {
            Response.StatusCode = 400;
            Error = error.Message;
        }
        return Page();
    }

    private void InvalidLink()
    {
        ModelState.Clear();
        Invitation = null;
        Code = null;
        Response.StatusCode = 404;
        Error = "Este convite está indisponível. Confira o link recebido.";
    }

    private void SetHeaders()
    {
        Response.Headers.CacheControl = "no-store";
        Response.Headers["Referrer-Policy"] = "no-referrer";
        Response.Headers["X-Robots-Tag"] = "noindex, nofollow";
    }
}
