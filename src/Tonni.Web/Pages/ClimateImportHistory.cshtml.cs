using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class ClimateImportHistoryModel(ClimateAssetImports imports, Access access) : RecordForm
{
    public ClimateImportReceipt? Detail { get; private set; }
    public ClimateImportReceipt[] Rows { get; private set; } = [];
    public bool HasNext { get; private set; }
    public int CurrentPage => Math.Clamp(PageNumber ?? 1, 1, 10000);
    public string Root => Request.PathBase + ClimateAssetImports.Path;
    public bool CanManageAssets => ClimatePermissions.CanManageAssets(access.Unit);
    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        if (id is Guid key) Detail = await imports.ReadAsync(key, ct);
        else (Rows, HasNext) = await imports.ListAsync(CurrentPage, ct);
        return Page();
    }
}
