using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Tonni.Application;
using Tonni.Infrastructure;

namespace Tonni.Web.Pages;

public sealed record MeetingChatPanel(string Endpoint, bool Host, bool Closed);

[RequestFormLimits(MultipartBodyLengthLimit = 9 * 1024 * 1024)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class ExpansionMeetingModel(IServiceProvider services) : PageModel
{
    public MeetingView Room { get; private set; } = null!;
    public MeetingToken? Credentials { get; private set; }
    public string? InviteLink { get; private set; }

    public async Task<IActionResult> OnGetChatAsync(Guid id, int after, int before, CancellationToken ct)
    {
        if (services.GetService<ExpansionMeetings>() is not { } meetings) return NotFound();
        return new JsonResult(await meetings.HostChatAsync(id, after, before, ct));
    }

    public async Task<IActionResult> OnPostChatAsync(Guid id, string command, Guid operation, string? text,
        Guid message, Guid? space, CancellationToken ct)
    {
        if (services.GetService<ExpansionMeetings>() is not { } meetings) return NotFound();
        switch (command)
        {
            case "send": return new JsonResult(await meetings.SendHostMessageAsync(id, operation, text, ct,space));
            case "remove": return new JsonResult(await meetings.RemoveMessageAsync(id, message, ct));
            case "pause" or "resume":
                await meetings.SetChatPausedAsync(id, command == "pause", ct);
                return new JsonResult(new { paused = command == "pause" });
            default: return BadRequest();
        }
    }

    public async Task<IActionResult> OnGetStageAsync(Guid id,CancellationToken ct)
    {
        if(services.GetService<ExpansionMeetings>() is not { } meetings) return NotFound();
        return new JsonResult(await meetings.HostStageAsync(id,ct));
    }

    public async Task<IActionResult> OnPostStageAsync(Guid id,[FromBody] MeetingCommand? change,CancellationToken ct)
    {
        if(services.GetService<ExpansionMeetings>() is not { } meetings) return NotFound();
        if(change==null || !ModelState.IsValid) return BadRequest();
        try { return new JsonResult(await meetings.ChangeHostAsync(id,change,ct)); }
        catch(InvalidData e) {return BadRequest(new {error=e.Message});}
        catch(ConcurrentEdit e) {return ConflictResultFor(e);}
    }

    private static ObjectResult ConflictResultFor(Exception e)=>new(new {error=e.Message}) {StatusCode=409};

    public async Task<IActionResult> OnPostMediaAsync(Guid id,CancellationToken ct)
    {
        if(services.GetService<ExpansionMeetings>() is not { } meetings) return NotFound();
        return new JsonResult(await meetings.JoinHostAsync(id,ct));
    }

    public async Task<IActionResult> OnPostClipAsync(Guid id,Guid space,IFormFile? file,CancellationToken ct)
    {
        if(services.GetService<ExpansionMeetings>() is not { } meetings) return NotFound();
        if(file is null) return BadRequest();
        await using var stream=file.OpenReadStream();
        try
        {
            return new JsonResult(await meetings.UploadClipAsync(id,space,new(file.FileName,stream,file.Length),
                services.GetRequiredService<FileVerification>(),ct));
        }
        catch(InvalidData e) {return BadRequest(new {error=e.Message});}
        catch(ConcurrentEdit e) {return ConflictResultFor(e);}
    }

    public async Task<IActionResult> OnGetClipAsync(Guid id,Guid file,CancellationToken ct)
    {
        if(services.GetService<ExpansionMeetings>() is not { } meetings) return NotFound();
        var data=await meetings.HostClipAsync(id,file,ct);
        return new FileContentResult(data.Content,data.ContentType){EnableRangeProcessing=true};
    }

    public async Task<IActionResult> OnGetAsync(Guid id, CancellationToken ct)
    {
        if (services.GetService<ExpansionMeetings>() is not { } meetings) return NotFound();
        Room = await meetings.ReadAsync(id, ct);
        InviteLink = TempData["MeetingInvite"] as string;
        return Page();
    }

    public async Task<IActionResult> OnPostInviteAsync(Guid id, string name, string role, CancellationToken ct)
    {
        if (services.GetService<ExpansionMeetings>() is not { } meetings) return NotFound();
        TempData["MeetingInvite"] = $"{Request.Scheme}://{Request.Host}{Request.PathBase}/participar/{await meetings.InviteAsync(id, name ?? "", role, ct)}";
        return LocalRedirect(Request.PathBase + "/sala/" + id);
    }

    public async Task<IActionResult> OnPostAdmitAsync(Guid id, Guid guest, CancellationToken ct)
    {
        if (services.GetService<ExpansionMeetings>() is not { } meetings) return NotFound();
        await meetings.AdmitAsync(id, guest, ct);
        return LocalRedirect(Request.PathBase + "/sala/" + id);
    }

    public async Task<IActionResult> OnPostJoinAsync(Guid id, CancellationToken ct)
    {
        if (services.GetService<ExpansionMeetings>() is not { } meetings) return NotFound();
        Room = await meetings.ReadAsync(id, ct);
        Credentials = await meetings.JoinHostAsync(id, ct);
        return Page();
    }
}
