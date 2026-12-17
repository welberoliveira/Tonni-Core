using Microsoft.AspNetCore.Mvc;
using Tonni.Application;
using Tonni.Modules;

namespace Tonni.Web.Pages;

public sealed class DocumentTemplateFormModel(DocumentTemplates documents, Access access) : RecordForm
{
    [BindProperty] public DocumentInput Input { get; set; } = new(null, null, null, null, null);
    public DocumentTemplate? Current { get; private set; }

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        documents.RequireEditor();
        await LoadAsync(id, ct);
        if (Current is { } item)
        {
            if (!item.Active) return RedirectToPage("/DocumentTemplates", new { id, q = Search, p = PageNumber, arquivados = Archived });
            Input = new(item.Name, item.Kind, item.Heading, item.Body, item.Note, item.Version);
        }
        return Page();
    }

    public Task<IActionResult> OnPostAsync([FromRoute] Guid? id, CancellationToken ct) => PersistAsync(id, false, ct);
    public Task<IActionResult> OnPostPublicarAsync([FromRoute] Guid? id, CancellationToken ct) => PersistAsync(id, true, ct);

    public async Task<IActionResult> OnPostPreviaAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        documents.RequireEditor();
        await LoadAsync(id, ct);
        if (!ModelState.IsValid) return FormError("Confira os campos do modelo.");
        try { return File(documents.PreviewPdf(documents.Preview(Input)), "application/pdf", "previa-modelo.pdf"); }
        catch (Tonni.Application.InvalidData error) { return FormError(error.Message); }
    }

    private async Task<IActionResult> PersistAsync(Guid? id, bool publish, CancellationToken ct)
    {
        documents.RequireEditor();
        await LoadAsync(id, ct);
        if (!ModelState.IsValid) return FormError("Confira os campos do modelo.");
        try
        {
            var saved = await documents.SaveAsync(id, Input, publish, ct);
            return Saved("/DocumentTemplates", saved, publish ? "Revisão publicada." : "Rascunho salvo.");
        }
        catch (Tonni.Application.InvalidData error) { return FormError(error.Message); }
        catch (ConcurrentEdit error) { return FormError(error.Message, 409); }
    }

    private async Task LoadAsync(Guid? id, CancellationToken ct)
    {
        if (!access.CanManageCompany) throw new AccessDenied();
        if (id.HasValue) Current = (await documents.GetAsync(id.Value, null, ct)).Template;
    }
}
