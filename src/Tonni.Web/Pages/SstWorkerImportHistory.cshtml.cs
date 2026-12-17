using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class SstWorkerImportHistoryModel(SstWorkerImports imports) : RecordForm
{
    [BindProperty(SupportsGet = true, Name = "pai")] public Guid? Parent { get; set; }
    public IReadOnlyList<SstImportReceipt> Records { get; private set; } = [];
    public SstImportReceipt? Detail { get; private set; }
    public int Index => Math.Clamp(PageNumber ?? 1, 1, 10000);

    public string Link(Guid? id = null, int? page = null) => QueryHelpers.AddQueryString(
        $"{Request.PathBase}/trabalhadores/importacoes" + (id is Guid record ? $"/{record:D}" : ""), new Dictionary<string, string?>
        { ["pai"] = Parent?.ToString("D"), ["q"] = Search, ["p"] = (page ?? Index) > 1 ? (page ?? Index).ToString(CultureInfo.InvariantCulture) : null });

    public async Task OnGetAsync(Guid? id, CancellationToken ct)
    {
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira o filtro de importações.");
        if (id is Guid record) Detail = await imports.ReadAsync(record, ct);
        else Records = await imports.ListAsync(Parent, Index, ct);
    }
}
