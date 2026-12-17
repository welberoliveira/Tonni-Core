using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class WorkshopAccountPageModel(WorkshopCompanyAccount account) : RecordForm
{
    [BindProperty] public IFormFile? Logo { get; set; }
    public WorkshopAccountView Data { get; private set; } = null!;
    public bool Water => account.Water;

    public async Task OnGetAsync(CancellationToken ct) => Data = await account.ReadAsync(ct);

    public async Task<IActionResult> OnPostAsync(int? version, CancellationToken ct)
    {
        account.RequireEditor();
        Data = await account.ReadAsync(ct);
        if (!ModelState.IsValid || version is null || Logo is null || Request.Form.Files.Count != 1)
            return FormError("Selecione um arquivo de logotipo.");
        try
        {
            using var uploads = new UploadedFiles([Logo]);
            await account.SaveLogoAsync(version.Value, uploads.Items[0], ct);
        }
        catch (InvalidData error) { return FormError(error.Message); }
        catch (ConcurrentEdit error) { return FormError(error.Message, StatusCodes.Status409Conflict); }
        TempData["RegistroSalvo"] = "Logotipo dos documentos atualizado.";
        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostRetirarAsync(int? version, CancellationToken ct)
    {
        account.RequireEditor();
        Data = await account.ReadAsync(ct);
        if (!ModelState.IsValid || version is null) return FormError("Confira a versão do logotipo.");
        try { await account.RemoveLogoAsync(version.Value, ct); }
        catch (ConcurrentEdit error) { return FormError(error.Message, StatusCodes.Status409Conflict); }
        TempData["RegistroSalvo"] = "Logotipo retirado dos próximos PDFs.";
        return RedirectToPage();
    }
}
