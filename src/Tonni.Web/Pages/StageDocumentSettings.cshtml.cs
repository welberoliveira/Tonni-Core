using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class StageDocumentSettingsModel(StageDocuments documents) : PageModel
{
    public bool MayEdit => documents.MayEdit;
    public StageDocumentConfiguration Settings { get; private set; } = null!;
    public string? Error { get; private set; }

    public async Task OnGetAsync(CancellationToken ct) => Settings = await documents.SettingsAsync(ct);

    public async Task<IActionResult> OnPostAsync(string kind, Guid? revision, int version, CancellationToken ct)
    {
        documents.RequireEditor();
        if (!ModelState.IsValid) return await ReopenAsync("Selecione uma revisão válida.", 400, ct);
        try { await documents.ConfigureAsync(kind, revision, version, ct); }
        catch (Tonni.Application.InvalidData error) { return await ReopenAsync(error.Message, 400, ct); }
        catch (ConcurrentEdit error) { return await ReopenAsync(error.Message, 409, ct); }
        TempData["RegistroSalvo"] = "Modelo da etapa gravado na configuração do fluxo.";
        return RedirectToPage();
    }

    private async Task<IActionResult> ReopenAsync(string message, int code, CancellationToken ct)
    {
        await OnGetAsync(ct);
        Error = message;
        Response.StatusCode = code;
        return Page();
    }
}
