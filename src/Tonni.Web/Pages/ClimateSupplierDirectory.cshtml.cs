using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public abstract class ClimateSupplierPage : RecordForm
{
    [BindProperty(SupportsGet = true, Name = "situacao")] public string? State { get; set; }
    [BindProperty(SupportsGet = true, Name = "tamanho")] public int? Size { get; set; }
    public string Root => Request.PathBase + ClimateSuppliers.Path;
    public string Link(string suffix = "", string? state = null, int? page = null) =>
        QueryHelpers.AddQueryString(Root + suffix, new Dictionary<string, string?>
        {
            ["q"] = Search,
            ["situacao"] = state ?? State,
            ["tamanho"] = Size?.ToString(CultureInfo.InvariantCulture),
            ["p"] = (page ?? PageNumber) is > 1 and int index ? index.ToString(CultureInfo.InvariantCulture) : null
        });
}

public sealed class ClimateSupplierDirectoryModel(ClimateSuppliers suppliers) : ClimateSupplierPage
{
    public ClimateSupplierDirectory? Directory { get; private set; }
    public ClimateSupplierRow? Detail { get; private set; }
    public bool MayManage => suppliers.MayManage;

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        suppliers.Require();
        if (!ModelState.IsValid) throw new InvalidData("Confira os filtros da lista.");
        if (id is Guid key) Detail = await suppliers.ReadAsync(key, ct);
        else await LoadDirectoryAsync(ct);
        return Page();
    }

    public async Task<IActionResult> OnPostSituacaoAsync([FromRoute] Guid id, int version, bool active, CancellationToken ct)
    {
        try
        {
            if (!ModelState.IsValid) throw new InvalidData("Confira a situação e a versão do fornecedor.");
            await suppliers.SetActiveAsync([new(id, version)], active, ct);
            TempData["RegistroSalvo"] = active ? "Fornecedor restaurado." : "Fornecedor arquivado.";
            return LocalRedirect(Link($"/{id:D}"));
        }
        catch (ConcurrentEdit error)
        {
            Detail = await suppliers.ReadAsync(id, ct);
            return FormError(error.Message, 409);
        }
    }

    public async Task<IActionResult> OnPostLoteAsync(string[]? selected, bool active, CancellationToken ct)
    {
        suppliers.Require(true);
        try
        {
            if (!ModelState.IsValid || selected is null || selected.Length is < 1 or > 100)
                throw new InvalidData("Selecione os fornecedores da página.");
            await suppliers.SetActiveAsync(selected.Select(Parse).ToArray(), active, ct);
            TempData["RegistroSalvo"] = active ? "Fornecedores selecionados restaurados." : "Fornecedores selecionados arquivados.";
            return LocalRedirect(Link());
        }
        catch (InvalidData error) { await LoadDirectoryAsync(ct); return FormError(error.Message); }
        catch (ConcurrentEdit error) { await LoadDirectoryAsync(ct); return FormError(error.Message, 409); }
    }

    private async Task LoadDirectoryAsync(CancellationToken ct)
    {
        Directory = await suppliers.DirectoryAsync(Search, State, PageNumber ?? 1, Size ?? 30, ct);
        PageNumber = Directory.Page;
    }

    private static ClimateSupplierChange Parse(string item)
    {
        var parts = item.Split(':', 2);
        return parts.Length == 2 && Guid.TryParse(parts[0], out var id) && int.TryParse(parts[1], out var version)
            ? new(id, version) : throw new InvalidData("A seleção contém fornecedor ou versão inválida.");
    }
}
