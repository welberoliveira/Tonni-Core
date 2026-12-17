using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.RateLimiting;
using Tonni.Application;

namespace Tonni.Web.Pages;

[AllowAnonymous]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[EnableRateLimiting("chat-convidado")]
public sealed class ExpansionGuestChatModel(IServiceProvider services) : PageModel
{
    private async Task<IActionResult> AuthorizedAsync(Func<ExpansionMeetings,MeetingGuestPass,Task<IActionResult>> run)
    {
        if(services.GetService<ExpansionMeetings>() is not { } meetings) return NotFound();
        var ticket=services.GetRequiredService<MeetingChatTicket>();
        if(ticket.Read(Request) is not { } pass) return Unauthorized();
        try {return await run(meetings,pass);}
        catch(MissingRecord) {return NotFound();}
        catch(AccessDenied) {return StatusCode(403);}
        catch(InvalidData e) {return BadRequest(new {error=e.Message});}
        catch(ConcurrentEdit e) {return new ObjectResult(new {error=e.Message}){StatusCode=409};}
    }

    public Task<IActionResult> OnGetStageAsync(CancellationToken ct) =>
        AuthorizedAsync(async (meetings,pass)=>new JsonResult(await meetings.GuestStageAsync(pass,ct)));

    public Task<IActionResult> OnPostStageAsync([FromBody]MeetingCommand? change,CancellationToken ct) =>
        AuthorizedAsync(async (meetings,pass)=>change==null || !ModelState.IsValid?BadRequest():
            new JsonResult(await meetings.ChangeGuestAsync(pass,change,ct)));

    public Task<IActionResult> OnPostMediaAsync(CancellationToken ct) =>
        AuthorizedAsync(async (meetings,pass)=>new JsonResult(await meetings.GuestMediaAsync(pass,ct)));

    public Task<IActionResult> OnGetClipAsync(Guid file,CancellationToken ct) =>
        AuthorizedAsync(async (meetings,pass)=>{
            var data=await meetings.GuestClipAsync(pass,file,ct);
            return new FileContentResult(data.Content,data.ContentType){EnableRangeProcessing=true};
        });

    public async Task<IActionResult> OnGetAsync(int after, int before, CancellationToken ct)
    {
        if (services.GetService<ExpansionMeetings>() is not { } meetings) return NotFound();
        var ticket = services.GetRequiredService<MeetingChatTicket>();
        if (ticket.Read(Request) is not { } pass) return Unauthorized();
        try { return new JsonResult(await meetings.GuestChatAsync(pass, after, before, ct)); }
        catch (MissingRecord) { ticket.Clear(HttpContext, pass.Invite); return NotFound(); }
        catch (InvalidData error) { return BadRequest(new { error = error.Message }); }
    }

    public async Task<IActionResult> OnPostAsync(string command, Guid operation, string? text, Guid? space,CancellationToken ct)
    {
        if (services.GetService<ExpansionMeetings>() is not { } meetings) return NotFound();
        var ticket = services.GetRequiredService<MeetingChatTicket>();
        if (ticket.Read(Request) is not { } pass) return Unauthorized();
        if (command == "leave") { ticket.Clear(HttpContext, pass.Invite); return new NoContentResult(); }
        if (command != "send") return StatusCode(403);
        try { return new JsonResult(await meetings.SendGuestMessageAsync(pass, operation, text, ct,space)); }
        catch (MissingRecord) { ticket.Clear(HttpContext, pass.Invite); return NotFound(); }
        catch (AccessDenied) { return StatusCode(403); }
        catch (InvalidData error) { return BadRequest(new { error = error.Message }); }
        catch (ConcurrentEdit) { return StatusCode(409); }
    }
}
