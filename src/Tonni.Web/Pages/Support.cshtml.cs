using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Modules;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class SupportModel(SupportService support, Product product, Access access) : PageModel
{
    public bool Queue => Request.Path.StartsWithSegments("/atendimento");
    public IReadOnlyList<TicketEntry> Tickets { get; private set; } = [];
    public Conversation? Conversation { get; private set; }
    public string? Query { get; private set; }
    public string? Status { get; private set; }
    public int CurrentPage { get; private set; }
    public const int PageSize = 25;
    public bool ShowWorkshopHelp => !Queue && WorkshopSupportGuide.Supports(product.Slug);
    public WorkshopSupportPage? WorkshopSummary { get; private set; }
    public string WorkshopPageLink(int page) => QueryHelpers.AddQueryString(Route, new Dictionary<string, string?>
    {
        ["q"] = Query, ["status"] = Status, ["p"] = page.ToString(System.Globalization.CultureInfo.InvariantCulture)
    });
    public string Route => Request.PathBase + (Queue ? "/atendimento" : "/chamados");

    public async Task OnGetAsync(Guid? id, string? q, string? status, int? p, CancellationToken ct)
    {
        if (id.HasValue) Conversation = await support.GetAsync(id.Value, Queue, ct);
        else
        {
            Query = q;
            Status = status;
            CurrentPage = Math.Clamp(p ?? 1, 1, 10000);
            if (ShowWorkshopHelp)
            {
                WorkshopSummary = await support.WorkshopListAsync(Query, Status, CurrentPage, PageSize, ct);
                CurrentPage = WorkshopSummary.Page;
            }
            else Tickets = await support.ListAsync(Queue, Query, Status, (CurrentPage - 1) * PageSize, PageSize, ct);
        }
    }

    public async Task<IActionResult> OnPostOpenAsync(string subject, string category, string priority, string text, Guid company, Guid branch,
        Guid operation, List<IFormFile> files, CancellationToken ct)
    {
        access.Require(Permission.Support);
        if (company != access.CompanyId || branch != access.BranchId)
            throw new ConcurrentEdit("A filial mudou. Abra um novo chamado na filial correta.");
        using var uploads = new UploadedFiles(files);
        var id = await support.OpenAsync(new NewTicket(subject, category, priority, text, operation), uploads.Items, ct);
        return AfterSend($"{Request.PathBase}/chamados/{id:D}");
    }

    internal const string EnhancedFormHeader = "X-Tonni-Support-Form";
    private IActionResult AfterSend(string path) => Request.Headers[EnhancedFormHeader] == "1"
        ? new JsonResult(new { redirect = path }) : LocalRedirect(path);

    public async Task<IActionResult> OnPostReplyAsync(Guid id, string text, int version, List<IFormFile> files, CancellationToken ct)
    {
        using var uploads = new UploadedFiles(files);
        await support.ReplyAsync(id, Queue, text, uploads.Items, version, ct);
        return AfterSend($"{Route}/{id:D}#ultima-mensagem");
    }

    public async Task<IActionResult> OnPostStatusAsync(Guid id, string status, int version, CancellationToken ct)
    {
        if (!Queue) throw new AccessDenied();
        await support.ChangeStatusAsync(id, status, version, ct);
        return LocalRedirect(Route + "/" + id);
    }

    public async Task<IActionResult> OnPostEditarAsync(Guid id, string subject, string category, string priority, int version, CancellationToken ct)
    {
        await support.EditAsync(id, Queue, new EditTicket(subject, category, priority, version), ct);
        return LocalRedirect(Route + "/" + id);
    }

    public async Task<IActionResult> OnPostCancelarAsync(Guid id, bool cancelled, int version, CancellationToken ct)
    {
        await support.SetCancelledAsync(id, Queue, cancelled, version, ct);
        return LocalRedirect(Route + "/" + id);
    }

    public async Task<IActionResult> OnGetFileAsync(Guid id, Guid file, bool preview, CancellationToken ct)
    {
        var result = await support.GetFileAsync(id, file, Queue, ct);
        Response.Headers.CacheControl = "private, no-store";
        return preview && result.File.MediaType.StartsWith("image/", StringComparison.Ordinal)
            ? File(result.Data, result.File.MediaType)
            : File(result.Data, result.File.MediaType, result.File.Name);
    }

}
