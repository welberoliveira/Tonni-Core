using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class WorkshopReceiptPreviewModel(WorkshopReceivables service) : WorkshopReceivablePage
{
    public ReceivableRow Record { get; private set; } = null!;
    public ReceivablePaymentRow Payment { get; private set; } = null!;
    public int PartCount { get; private set; }
    public string Pdf => Link($"/{Record.Id:D}/recibos/{Payment.Id:D}", format: "pdf");
    public string Back => Link($"/{Record.Id:D}");

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid id, [FromRoute] Guid payment, string? formato, CancellationToken ct)
    {
        Response.Headers.CacheControl = "no-store";
        if (formato == "pdf")
        {
            var receipt = await service.ReceiptAsync(id, payment, ct);
            Response.Headers["X-Tonni-Recibo-Estornado"] = receipt.Reversed ? "true" : "false";
            return File(receipt.Content, "application/pdf", receipt.Name);
        }
        if (formato is not null) return NotFound();
        var detail = await service.GetAsync(id, ct);
        Record = detail.Header;
        PartCount = detail.Parts.Count;
        Payment = detail.Payments.SingleOrDefault(row => row.Id == payment && !row.ReversesId.HasValue) ?? throw new MissingRecord();
        return Page();
    }
}
