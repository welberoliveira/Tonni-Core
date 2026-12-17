using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class DirectoryImportFormModel(DirectoryCsvImports imports, Access access) : RecordForm
{
    [BindProperty(SupportsGet = true, Name = "tipo")] public string? Kind { get; set; }
    [BindProperty] public IFormFile? Sheet { get; set; }
    public DirectoryImportKind Selected { get; private set; } = null!;
    public IReadOnlyList<DirectoryImportKind> Options { get; private set; } = [];
    public DirectoryImportPreview? Preview { get; private set; }
    public string Branch => access.Unit.Branch;
    public string Title => imports.ScreenTitle;
    public bool AcceptsWorkbook => imports.AcceptsWorkbook;
    public string FileTypes => imports.FileTypes;
    public string BackPage => AcceptsWorkbook ? "/Clients" : "/RentalSettings";
    public string BackLabel => AcceptsWorkbook ? "Voltar aos clientes" : "Voltar aos ajustes";

    public void OnGet() => Load();

    public IActionResult OnGetModelo(string? formato)
    {
        Load();
        var (bytes, type, name) = DirectoryCsvImportApi.Template(imports, Selected.Key, formato);
        return File(bytes, type, name);
    }

    public async Task<IActionResult> OnPostVerificarAsync(CancellationToken ct)
    {
        Load();
        try
        {
            if (!ModelState.IsValid || Sheet is null) throw new Tonni.Application.InvalidData($"Selecione o arquivo {FileTypes}.");
            await using var stream = Sheet.OpenReadStream();
            Preview = await imports.PreviewAsync(Selected.Key, new(Sheet.FileName, stream, Sheet.Length), ct);
            return Page();
        }
        catch (Tonni.Application.InvalidData error) { return FormError(error.Message); }
    }

    public async Task<IActionResult> OnPostConfirmarAsync(string? previa, CancellationToken ct)
    {
        Load();
        try
        {
            var batch = await imports.ConfirmAsync(previa, ct);
            TempData["RegistroSalvo"] = "Importação concluída.";
            return RedirectToPage("/DirectoryImportHistory", new { id = batch.Id });
        }
        catch (Tonni.Application.InvalidData error) { return FormError(error.Message); }
        catch (ConcurrentEdit error) { return FormError(error.Message, StatusCodes.Status409Conflict); }
    }

    private void Load()
    {
        Options = imports.Options();
        Selected = Kind is null ? Options[0] : imports.Require(Kind);
    }
}
