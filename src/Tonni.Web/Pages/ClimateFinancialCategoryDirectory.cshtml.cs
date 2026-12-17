using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class ClimateFinancialCategoryDirectoryModel(ClimateFinancialCategories categories) : RecordForm
{
    public ClimateFinancialCategoryRow? Detail { get; private set; }
    public IReadOnlyList<ClimateFinancialCategoryRow> Rows { get; private set; } = [];
    public bool MayManage => categories.MayManage;
    public string Root => Request.PathBase + ClimateFinancialCategories.Path;
    public string Link(Guid? id = null, bool? archived = null) =>
        DirectoryAddress(Request, ClimateFinancialCategories.Path, id, Search, null, archived ?? Archived);
    public string FormLink(Guid? id = null, string? kind = null) =>
        QueryHelpers.AddQueryString(Root + (id is Guid key ? $"/{key:D}/editar" : "/nova"), new Dictionary<string, string?>
        {
            ["tipo"] = kind, ["q"] = Search, ["arquivados"] = Archived ? "true" : null
        });

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        categories.Require();
        if (!ModelState.IsValid) throw new InvalidData("Confira os filtros das categorias.");
        if (id is Guid key) Detail = await categories.ReadAsync(key, ct);
        else Rows = await categories.ListAsync(Search, Archived, ct);
        return Page();
    }

    public async Task<IActionResult> OnPostSituacaoAsync([FromRoute] Guid id, int version, bool active, CancellationToken ct)
    {
        try
        {
            if (!ModelState.IsValid) throw new InvalidData("Confira a situação e a versão da categoria.");
            await categories.SetActiveAsync(id, version, active, ct);
            TempData["RegistroSalvo"] = active ? "Categoria restaurada." : "Categoria arquivada.";
            return LocalRedirect(Link(id));
        }
        catch (ConcurrentEdit error)
        {
            Detail = await categories.ReadAsync(id, ct);
            return FormError(error.Message, 409);
        }
    }
}
