using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Tonni.Application;

namespace Tonni.Web.Pages;

[AllowAnonymous]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Microsoft.AspNetCore.RateLimiting.EnableRateLimiting("publico-expansao")]
public sealed class ExpansionMeetingGuestModel(IServiceProvider services) : PageModel
{
    public MeetingGuestView Guest { get; private set; } = null!;
    public MeetingToken? Credentials { get; private set; }
    public Guid? ChatGuest { get; private set; }
    public string? Error { get; private set; }

    public async Task<IActionResult> OnGetAsync(string code, CancellationToken ct)
    {
        if (services.GetService<ExpansionMeetings>() is not { } meetings) return NotFound();
        try { Guest = await meetings.GuestAsync(code, ct); return Page(); }
        catch (MissingRecord) { return NotFound(); }
    }

    public async Task<IActionResult> OnPostAsync(string code, string? password, CancellationToken ct)
    {
        if (services.GetService<ExpansionMeetings>() is not { } meetings) return NotFound();
        try
        {
            Guest = await meetings.GuestAsync(code, ct);
            var entry = await meetings.EnterGuestAsync(code, password, ct);
            Credentials = entry.Media;
            ChatGuest = entry.Pass.Invite;
            services.GetRequiredService<MeetingChatTicket>().Issue(HttpContext, entry.Pass);
        }
        catch (MissingRecord) { return NotFound(); }
        catch (AccessDenied) { Response.StatusCode = 403; Error = "Confira a senha da reunião."; }
        catch (InvalidData error) { Response.StatusCode = 409; Error = error.Message; }
        catch (ExternalUnavailable error) { Response.StatusCode = 503; Error = error.Message; }
        return Page();
    }
}
