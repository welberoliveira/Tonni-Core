using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class DocumentTemplatesModel(DocumentTemplates documents) : PageModel
{
    public const int PageSize = 25;
    [BindProperty(SupportsGet = true, Name = "q")] public string? Search { get; set; }
    [BindProperty(SupportsGet = true, Name = "p")] public int PageNumber { get; set; } = 1;
    [BindProperty(SupportsGet = true, Name = "arquivados")] public bool Archived { get; set; }
    public bool MayEdit => documents.MayEdit;
    public DocumentDetail? Detail { get; private set; }
    public IReadOnlyList<DocumentSummary> Rows { get; private set; } = [];
    public string? Error { get; private set; }

    public async Task OnGetAsync(Guid? id, int? revisao, CancellationToken ct)
    {
        PageNumber = Math.Clamp(PageNumber, 1, 10000);
        if (id.HasValue) Detail = await documents.GetAsync(id.Value, revisao, ct);
        else Rows = await documents.ListAsync(Search, Archived, (PageNumber - 1) * PageSize, PageSize, ct);
    }

    public async Task<IActionResult> OnGetPreviaAsync(Guid id, int? revisao, CancellationToken ct)
    {
        var detail = await documents.GetAsync(id, revisao, ct);
        var content = detail.Revision is { } revision ? new DocumentContent(revision.Name, revision.Heading, revision.Body)
            : new DocumentContent(detail.Template.Name, detail.Template.Heading, detail.Template.Body);
        return File(documents.PreviewPdf(content), "application/pdf", "previa-modelo.pdf");
    }

    public async Task<IActionResult> OnPostSituacaoAsync(Guid id, bool active, int version, CancellationToken ct)
    {
        try { await documents.SetActiveAsync(id, active, version, ct); }
        catch (ConcurrentEdit error)
        {
            Detail = await documents.GetAsync(id, null, ct);
            Error = error.Message;
            Response.StatusCode = 409;
            return Page();
        }
        TempData["RegistroSalvo"] = active ? "Modelo restaurado." : "Modelo arquivado.";
        return RedirectToPage(new { id, q = Search, p = PageNumber, arquivados = Archived });
    }
}
