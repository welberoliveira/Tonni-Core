using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class SstWorkerTransferHistoryModel(SstWorkerTransfers transfers, Access access) : RecordForm
{
    [BindProperty(SupportsGet = true, Name = "voltar")] public string? ReturnTo { get; set; }
    public string Back => LocalReturn(ReturnTo, "/trabalhadores") ?? $"{Request.PathBase}/trabalhadores";
    public bool MayTransfer => access.Unit.Administrator;
    public int Index => Math.Clamp(PageNumber ?? 1, 1, 10000);
    public IReadOnlyList<SstTransferReceipt> Rows { get; private set; } = [];
    public bool HasNext { get; private set; }
    public SstTransferReceipt? Receipt { get; private set; }
    public string HistoryLink(int page) => QueryHelpers.AddQueryString($"{Request.PathBase}/trabalhadores/transferencias", new Dictionary<string, string?>
    {
        ["p"] = page > 1 ? page.ToString(System.Globalization.CultureInfo.InvariantCulture) : null,
        ["voltar"] = Back
    });

    public async Task<IActionResult> OnGetAsync(Guid? id, CancellationToken ct)
    {
        if (!ModelState.IsValid) return FormError("Confira a referência da transferência.");
        if (id.HasValue) Receipt = await transfers.ReadAsync(id.Value, ct);
        else
        {
            var page = await transfers.ListAsync(Index, ct);
            HasNext = page.HasNext;
            Rows = page.Items;
        }
        return Page();
    }
}
