using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class ClimateOrderDraftDirectoryModel(ClimateOrderDrafts drafts) : PageModel
{
    public ClimateOrderDraftPage Directory { get; private set; } = new([], 1, 1);
    public string? Error { get; private set; }
    public string Back => Request.PathBase + "/ordens";
    public string PageLink(int page) => Request.PathBase + ClimateOrderDrafts.Path + $"?p={page}";
    public string DraftLink(Guid draft) => ClimateOrderLinks.Draft(Request, draft);

    public async Task OnGetAsync(int p, CancellationToken ct) => Directory = await drafts.ListAsync(p, ct);

    public async Task<IActionResult> OnPostDescartarAsync(Guid id, int version, int p, CancellationToken ct)
    {
        if (!ModelState.IsValid || id == Guid.Empty || version < 1) return BadRequest();
        try
        {
            await drafts.DiscardAsync(id, version, ct);
            TempData["RegistroSalvo"] = "Rascunho descartado.";
            return LocalRedirect(PageLink(p));
        }
        catch (ConcurrentEdit error)
        {
            Directory = await drafts.ListAsync(p, ct);
            Response.StatusCode = StatusCodes.Status409Conflict;
            Error = error.Message;
            return Page();
        }
    }
}
