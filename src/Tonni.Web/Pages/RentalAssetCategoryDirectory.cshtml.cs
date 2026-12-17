using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class RentalAssetCategoryDirectoryModel(RentalAssetCategories categories) : RecordForm
{
    public const int PageSize = 25;
    public IReadOnlyList<RentalAssetCategoryRow> Rows { get; private set; } = [];
    public RentalAssetCategoryRow? Detail { get; private set; }
    public int Index => Math.Clamp(PageNumber ?? 1, 1, 10000);
    public bool HasNext { get; private set; }

    public string Link(Guid? id, int? page = null) => AddressOf(Request, id, Search, page ?? PageNumber, Archived);

    public string Editor(Guid? id) => Address(Request, RentalAssetCategories.Path[1..], id, Search, PageNumber, Archived);

    internal static string AddressOf(HttpRequest request, Guid? id, string? search, int? page, bool archived) =>
        DirectoryAddress(request, RentalAssetCategories.Path, id, search, page, archived);

    public async Task OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        if (id is Guid key) Detail = await categories.ReadAsync(key, ct);
        else
        {
            var result = await categories.ListAsync(Search, Archived, Index, PageSize, ct);
            Rows = result.Rows;
            HasNext = result.HasNext;
        }
    }

    public async Task<IActionResult> OnPostSituacaoAsync([FromRoute] Guid id, int version, bool active, CancellationToken ct)
    {
        try
        {
            if (!ModelState.IsValid) throw new InvalidData("Confira a situação e a versão da categoria.");
            await categories.SetActiveAsync(id, version, active, ct);
            TempData["RegistroSalvo"] = active ? "Categoria restaurada." : "Categoria arquivada.";
            return LocalRedirect(AddressOf(Request, id, Search, PageNumber, !active));
        }
        catch (InvalidData error) { Detail = await categories.ReadAsync(id, ct); return FormError(error.Message); }
        catch (ConcurrentEdit error) { Detail = await categories.ReadAsync(id, ct); return FormError(error.Message, 409); }
    }
}
