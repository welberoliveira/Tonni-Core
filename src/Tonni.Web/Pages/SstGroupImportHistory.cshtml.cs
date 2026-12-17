using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class SstGroupImportHistoryModel(SstGroupImports imports) : RecordForm
{
    [BindProperty(SupportsGet = true, Name = "pai")] public Guid? Parent { get; set; }
    public IReadOnlyList<SstGroupImportSummary> Entries { get; private set; } = [];
    public SstGroupImportReceipt? Receipt { get; private set; }
    public int Index => Math.Clamp(PageNumber ?? 1, 1, 10000);

    public async Task OnGetAsync(Guid? id, CancellationToken ct)
    {
        if (id is Guid receipt) Receipt = await imports.ReadAsync(receipt, ct);
        else Entries = await imports.ListAsync(Index, ct);
    }
}
