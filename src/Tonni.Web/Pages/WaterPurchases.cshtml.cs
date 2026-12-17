using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public abstract class WaterBuyingPage(WaterPurchasing purchasing) : RecordForm
{
    protected WaterPurchasing Purchasing { get; } = purchasing;
    protected virtual bool SuppliersSection => false;
    [BindProperty(SupportsGet = true, Name = "fornecedor")] public Guid? SupplierFilter { get; set; }
    [BindProperty(SupportsGet = true, Name = "produto")] public Guid? ProductFilter { get; set; }
    [BindProperty(SupportsGet = true, Name = "situacao")] public string? State { get; set; }
    public int Index => Math.Clamp(PageNumber ?? 1, 1, 10000);
    public bool MayManage => Purchasing.MayManage;
    public string Root => $"{Request.PathBase}/compras{(SuppliersSection ? "/fornecedores" : "")}";
    public string Link(string suffix = "", int? page = null, string? handler = null) => QueryHelpers.AddQueryString(Root + suffix,
        new Dictionary<string, string?>
        {
            ["q"] = Search, ["fornecedor"] = SupplierFilter?.ToString("D"), ["produto"] = ProductFilter?.ToString("D"), ["situacao"] = State,
            ["arquivados"] = Archived ? "true" : null,
            ["p"] = (page ?? Index) > 1 ? (page ?? Index).ToString(CultureInfo.InvariantCulture) : null, ["handler"] = handler
        });
}

public sealed class WaterPurchasesModel(WaterPurchasing purchasing, WaterInventory inventory, WorkshopPayables payables) : WaterBuyingPage(purchasing)
{
    public WaterPurchasePage? Results { get; private set; }
    public WaterPurchaseRow? Detail { get; private set; }
    public WaterAdjustmentPreview? Preview { get; private set; }
    public Guid? PayableId { get; private set; }
    public IReadOnlyList<WaterStockChoice> Products { get; private set; } = [];
    [BindProperty] public WaterReceiptInput Receipt { get; set; } = new(Guid.Empty, 0, default);

    public async Task OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os filtros das compras.");
        if (id.HasValue)
        {
            Detail = await Purchasing.PurchaseAsync(id.Value, ct);
            if (Detail.Purchase.Received.HasValue) PayableId = await payables.FindPurchasePayableAsync(id.Value, ct);
            Receipt = new(Guid.NewGuid(), Detail.Purchase.Version, WaterPricing.Today);
        }
        else
        {
            Results = await Purchasing.ListPurchasesAsync(SupplierFilter, ProductFilter, State, Search, Index, ct);
            Products = await inventory.ProductsAsync(false, ct);
        }
    }

    public Task<IActionResult> OnPostPreverAsync([FromRoute] Guid id, CancellationToken ct) => ReceiveAsync(id, true, ct);
    public Task<IActionResult> OnPostReceberAsync([FromRoute] Guid id, CancellationToken ct) => ReceiveAsync(id, false, ct);

    public async Task<IActionResult> OnPostCancelarAsync([FromRoute] Guid id, int version, string? reason, CancellationToken ct)
    {
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Informe o motivo do cancelamento.");
            await Purchasing.CancelAsync(id, version, reason, ct);
            TempData["RegistroSalvo"] = "Compra cancelada.";
            return LocalRedirect(Link($"/{id:D}"));
        }
        catch (ConcurrentEdit error) { return await ReviewAsync(id, error.Message, StatusCodes.Status409Conflict, ct); }
        catch (Tonni.Application.InvalidData error) { return await ReviewAsync(id, error.Message, StatusCodes.Status400BadRequest, ct); }
    }

    private async Task<IActionResult> ReceiveAsync(Guid id, bool preview, CancellationToken ct)
    {
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os dados do recebimento.");
            if (preview)
            {
                Preview = await Purchasing.PreviewReceiptAsync(id, Receipt, ct);
                Receipt = Receipt with { Confirmation = Preview.Signature };
                ModelState.Remove("Receipt.Confirmation");
                Detail = await Purchasing.PurchaseAsync(id, ct);
                return Page();
            }
            await Purchasing.ReceiveAsync(id, Receipt, ct);
            TempData["RegistroSalvo"] = "Recebimento registrado.";
            return LocalRedirect(Link($"/{id:D}"));
        }
        catch (ConcurrentEdit error) { return await ReviewAsync(id, error.Message, StatusCodes.Status409Conflict, ct); }
        catch (Tonni.Application.InvalidData error) { return await ReviewAsync(id, error.Message, StatusCodes.Status400BadRequest, ct); }
    }

    private async Task<IActionResult> ReviewAsync(Guid id, string message, int status, CancellationToken ct)
    {
        Detail = await Purchasing.PurchaseAsync(id, ct);
        if (Receipt.Operation == Guid.Empty)
            Receipt = new(Guid.NewGuid(), Detail.Purchase.Version, WaterPricing.Today);
        return FormError(message, status);
    }
}
