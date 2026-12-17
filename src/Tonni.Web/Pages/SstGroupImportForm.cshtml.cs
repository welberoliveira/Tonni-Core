using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class SstGroupImportFormModel(SstStructure structure, SstGroupImports imports) : RecordForm
{
    [BindProperty(SupportsGet = true, Name = "pai")] public Guid? Parent { get; set; }
    [BindProperty] public Guid[] Sites { get; set; } = [];
    [BindProperty] public IFormFile? Sheet { get; set; }
    public IReadOnlyList<SstChoice> Establishments { get; private set; } = [];
    public SstGroupImportPreview? Preview { get; private set; }
    public string GroupsUrl => Parent is Guid parent ? $"{Request.PathBase}/ghe?pai={parent:D}" : $"{Request.PathBase}/ghe";

    public async Task<IActionResult> OnGetAsync(CancellationToken ct)
    {
        await LoadAsync(ct);
        Sites = Parent is Guid parent ? [parent] : [];
        return Page();
    }

    public IActionResult OnGetModelo()
    {
        structure.Require(SstStructure.Groups);
        var workbook = SstGroupSheet.Tabs.Select(tab => new SpreadsheetExport.Tab(tab.Name, tab.Columns,
            tab.Columns.Select(column => Math.Max(20, column.Length + 3)).ToArray(), [])).ToArray();
        return File(SpreadsheetExport.Write(workbook), SpreadsheetExport.ContentType, "modelo-ghe-sst.xlsx");
    }

    public async Task<IActionResult> OnPostVerificarAsync(CancellationToken ct)
    {
        await LoadAsync(ct);
        try
        {
            if (!ModelState.IsValid || Sites.Any(id => !Establishments.Any(site => site.Id == id))
                || Parent is Guid parent && (Sites.Length != 1 || Sites[0] != parent))
                throw new Tonni.Application.InvalidData("Selecione estabelecimentos ativos da filial.");
            if (Sheet is null) throw new Tonni.Application.InvalidData("Selecione a planilha de GHE.");
            if (Sheet.Length > SstGroupSheet.MaxBytes) throw new Tonni.Application.InvalidData("Selecione uma planilha de até 2 MB.");
            await using var stream = Sheet.OpenReadStream();
            Preview = await imports.PreviewAsync(Sites, new Upload(Sheet.FileName, stream, Sheet.Length), ct);
            return Page();
        }
        catch (Tonni.Application.InvalidData error) { return FormError(error.Message); }
    }

    public async Task<IActionResult> OnPostConfirmarAsync(string? previa, CancellationToken ct)
    {
        var receipt = await imports.ConfirmAsync(previa, ct);
        TempData["RegistroSalvo"] = "Importação de GHE concluída.";
        return RedirectToPage("/SstGroupImportHistory", new { id = receipt.Id, pai = Parent });
    }

    private async Task LoadAsync(CancellationToken ct)
    {
        Establishments = await structure.OptionsAsync(SstStructure.Groups, ct);
        if (Parent.HasValue && !Establishments.Any(site => site.Id == Parent)) throw new MissingRecord();
    }
}
