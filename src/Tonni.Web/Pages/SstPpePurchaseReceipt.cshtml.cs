using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class SstPpePurchaseReceiptModel(SstPpe service) : SstPpePurchasePage
{
    public SstPpeReceiptView Receipt { get; private set; } = null!;
    public string Back => Link($"/{Receipt.Purchase.Id:D}");
    public string PdfPath => $"{Request.PathBase}/api/v1/epis/compras/{Receipt.Purchase.Id:D}/recebimentos/{Receipt.Receipt.Id:D}/comprovante";
    public async Task OnGetAsync([FromRoute] Guid purchase, [FromRoute] Guid id, CancellationToken ct) =>
        Receipt = await service.PurchaseReceiptAsync(purchase, id, ct);
}
