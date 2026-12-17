using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class RentalPurchaseReceiptFormModel(RentalPurchasing service) : RecordForm
{
    [BindProperty] public Guid Operation { get; set; } = Guid.NewGuid();
    [BindProperty] public int Version { get; set; }
    [BindProperty] public DateOnly? Day { get; set; }
    [BindProperty] public int Quantity { get; set; } = 1;
    [BindProperty] public string? Reference { get; set; }
    [BindProperty] public string? Codes { get; set; }
    public RentalPurchaseDetails Detail { get; private set; } = null!;
    public RentalPurchaseItem Item { get; private set; } = null!;
    public RentalPurchaseReceiptPreview? Preview { get; private set; }
    public string Back { get; private set; } = "";
    public string FormAddress => QueryHelpers.AddQueryString($"{Request.PathBase}/compras/{Detail.Purchase.Id:D}/itens/{Item.Id:D}/receber", "voltar", Back);

    private async Task LoadAsync(Guid id, Guid item, string? voltar, CancellationToken ct)
    {
        service.Require(manage: true);
        Detail = await service.GetAsync(id, ct);
        Item = Detail.Items.SingleOrDefault(row => row.Id == item) ?? throw new MissingRecord();
        Back = LocalReturn(voltar, "/compras") ?? $"{Request.PathBase}/compras/{id:D}";
    }

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid id, [FromRoute] Guid item, string? voltar, CancellationToken ct)
    {
        await LoadAsync(id, item, voltar, ct);
        if (!RentalPurchasing.MayReceive(Detail.Purchase.Status) || Item.Pending == 0) return LocalRedirect(Back);
        Day = WorkshopPayables.Today;
        Version = Detail.Purchase.Version;
        return Page();
    }

    public Task<IActionResult> OnPostAsync([FromRoute] Guid id, [FromRoute] Guid item, string? voltar, CancellationToken ct) =>
        SubmitAsync(id, item, voltar, false, ct);
    public Task<IActionResult> OnPostPreverAsync([FromRoute] Guid id, [FromRoute] Guid item, string? voltar, CancellationToken ct) =>
        SubmitAsync(id, item, voltar, true, ct);

    private async Task<IActionResult> SubmitAsync(Guid id, Guid item, string? voltar, bool preview, CancellationToken ct)
    {
        await LoadAsync(id, item, voltar, ct);
        try
        {
            if (!ModelState.IsValid || !Day.HasValue) throw new InvalidData("Informe a data e a quantidade recebida.");
            var input = new RentalPurchaseReceiptInput(Operation, Version, Day.Value, Quantity, Reference,
                Codes?.Split([',', '\n', '\r'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
            if (preview) { Preview = await service.PreviewReceiptAsync(id, item, input, ct); return Page(); }
            var result = await service.ReceiveAsync(id, item, input, ct);
            TempData["RegistroSalvo"] = "Recebimento registrado.";
            return LocalRedirect(Back + $"#recebimento-{result.Id:D}");
        }
        catch (InvalidData error) { return FormError(error.Message); }
        catch (ConcurrentEdit error) { return FormError(error.Message, 409); }
    }
}
