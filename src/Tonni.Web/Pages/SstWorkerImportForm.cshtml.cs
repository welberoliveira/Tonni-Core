using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class SstWorkerImportFormModel(SstStructure structure, SstWorkerImports imports) : RecordForm
{
    [BindProperty(SupportsGet = true, Name = "pai")] public Guid? Parent { get; set; }
    [BindProperty] public Guid? Establishment { get; set; }
    [BindProperty] public IFormFile? Sheet { get; set; }
    public IReadOnlyList<SstChoice> Establishments { get; private set; } = [];
    public SstImportPreview? Preview { get; private set; }
    public string WorkersUrl => Microsoft.AspNetCore.WebUtilities.QueryHelpers.AddQueryString($"{Request.PathBase}/trabalhadores",
        new Dictionary<string, string?> { ["pai"] = Parent?.ToString("D"), ["q"] = Search,
            ["p"] = PageNumber > 1 ? PageNumber.Value.ToString(System.Globalization.CultureInfo.InvariantCulture) : null });

    public async Task<IActionResult> OnGetAsync(CancellationToken ct)
    {
        await LoadAsync(ct);
        if (Parent.HasValue && !Establishments.Any(row => row.Id == Parent)) throw new MissingRecord();
        Establishment = Parent;
        return Page();
    }

    public IActionResult OnGetModelo()
    {
        structure.Require(SstStructure.Workers);
        return File(SstWorkerImports.Template(), "text/csv; charset=utf-8", "modelo-trabalhadores-sst.csv");
    }

    public async Task<IActionResult> OnPostVerificarAsync(CancellationToken ct)
    {
        await LoadAsync(ct);
        try
        {
            if (!ModelState.IsValid || Establishment is not Guid establishment || Parent.HasValue && Parent != establishment)
                throw new Tonni.Application.InvalidData("Selecione o estabelecimento do lote.");
            if (Sheet is null) throw new Tonni.Application.InvalidData("Selecione a planilha de trabalhadores.");
            await using var stream = Sheet.OpenReadStream();
            Preview = await imports.PreviewAsync(establishment, new Upload(Sheet.FileName, stream, Sheet.Length), ct);
            return Page();
        }
        catch (Tonni.Application.InvalidData error) { return FormError(error.Message); }
    }

    public async Task<IActionResult> OnPostConfirmarAsync(string? previa, CancellationToken ct)
    {
        await LoadAsync(ct);
        try
        {
            var result = await imports.ConfirmAsync(previa, ct);
            TempData["RegistroSalvo"] = "Importação concluída.";
            return RedirectToPage("/SstWorkerImportHistory", new { id = result.Id, pai = Parent, q = Search, p = PageNumber });
        }
        catch (Tonni.Application.InvalidData error) { return FormError(error.Message); }
        catch (ConcurrentEdit error) { return FormError(error.Message, 409); }
    }

    private async Task LoadAsync(CancellationToken ct) => Establishments = await structure.OptionsAsync(SstStructure.Workers, ct);
}
