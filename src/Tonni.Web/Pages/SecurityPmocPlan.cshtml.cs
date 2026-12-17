using Microsoft.AspNetCore.Mvc;
using Tonni.Application;
using Tonni.Modules;

namespace Tonni.Web.Pages;

public sealed class SecurityPmocPlanModel(SecurityPmoc pmoc, Access access) : RecordForm
{
    public SecurityPmocView Detail { get; private set; } = null!;
    public SecurityPmocPreview? Preview { get; private set; }
    public bool MayExport => access.Unit.Can(Permission.Reports);
    public string Path => Address(Request, Detail.PlanId);
    public string DraftPath => Path + (Detail.Draft is null ? "/novo" : "/editar");
    public string PlanPath => PlanAddress(Request, Detail.PlanId);
    public static string Address(HttpRequest request, Guid id) => $"{request.PathBase}/preventivas/{id:D}/pmoc";
    public static string PlanAddress(HttpRequest request, Guid id) => $"{request.PathBase}/preventivas?id={id:D}";

    public async Task<IActionResult> OnGetAsync(Guid id, bool previa, CancellationToken ct)
    {
        await LoadAsync(id, ct);
        if (!previa) return Page();
        try { Preview = await pmoc.PreviewAsync(id, ct); }
        catch (InvalidData error) { return FormError(error.Message); }
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(Guid id, SecurityPmocConfirmation confirmation, CancellationToken ct)
    {
        if (!ModelState.IsValid)
        {
            await LoadAsync(id, ct);
            return FormError("Confira a prévia antes de emitir o PMOC.");
        }
        try
        {
            var issue = await pmoc.IssueAsync(id, confirmation, ct);
            TempData["RegistroSalvo"] = $"PMOC {issue.Code} disponível no histórico.";
            return LocalRedirect(Address(Request, id) + "#emissoes-pmoc");
        }
        catch (InvalidData error)
        {
            await LoadAsync(id, ct);
            return FormError(error.Message);
        }
        catch (ConcurrentEdit error)
        {
            await LoadAsync(id, ct);
            return FormError(error.Message, StatusCodes.Status409Conflict);
        }
    }

    public async Task<IActionResult> OnGetArquivoAsync(Guid id, Guid emissao, CancellationToken ct)
    {
        var file = await pmoc.DownloadAsync(id, emissao, ct);
        Response.Headers.CacheControl = "private, no-store";
        return File(file.Content, "application/pdf", file.Name);
    }

    private async Task LoadAsync(Guid id, CancellationToken ct) => Detail = await pmoc.ReadAsync(id, PageNumber ?? 1, ct);
}
