using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class PestPurchaseRecordModel(PestInventory inventory) : RecordForm
{
    [BindProperty] public Guid Operation { get; set; } = Guid.NewGuid();
    [BindProperty] public int Version { get; set; }
    [BindProperty] public DateOnly? Day { get; set; }
    [BindProperty] public string? Supplier { get; set; }
    [BindProperty] public string? Reference { get; set; }
    [BindProperty] public string? Quantity { get; set; }
    [BindProperty] public string? UnitCost { get; set; }
    [BindProperty] public string? Reason { get; set; }
    public PestLotView Lot { get; private set; } = null!;
    public PestPurchaseDetail? Detail { get; private set; }
    public PestPurchasePreview? Preview { get; private set; }
    public string Back => $"{Request.PathBase}/produtos/{Lot.Record.Id:D}";
    public string Root => Back + "/compras";
    public string FormAddress => Root + (Detail is { } selected ? $"/{selected.Purchase.Id:D}" : "/nova");

    public async Task OnGetAsync([FromRoute] Guid id, [FromRoute] Guid? compra, CancellationToken ct)
    {
        await LoadAsync(id, compra, ct);
        Version = Lot.Record.Version;
        Day = PestMonitoring.Today;
        Supplier = Lot.Record.Supplier;
    }

    public Task<IActionResult> OnPostPreverAsync([FromRoute] Guid id, [FromRoute] Guid? compra, CancellationToken ct) =>
        compra.HasValue ? Task.FromResult<IActionResult>(BadRequest()) : SaveAsync(id, false, ct);
    public Task<IActionResult> OnPostAsync([FromRoute] Guid id, [FromRoute] Guid? compra, CancellationToken ct) =>
        compra.HasValue ? Task.FromResult<IActionResult>(BadRequest()) : SaveAsync(id, true, ct);

    public async Task<IActionResult> OnPostEstornarAsync([FromRoute] Guid id, [FromRoute] Guid compra, CancellationToken ct)
    {
        await LoadAsync(id, compra, ct);
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os dados do estorno.");
            await inventory.ReversePurchaseAsync(id, compra, new(Operation, Version, Reason), ct);
            TempData["RegistroSalvo"] = "Estorno registrado no estoque.";
            return LocalRedirect(FormAddress);
        }
        catch (ConcurrentEdit error) { return FormError(error.Message, 409); }
        catch (Tonni.Application.InvalidData error) { return FormError(error.Message); }
    }

    private async Task<IActionResult> SaveAsync(Guid id, bool confirm, CancellationToken ct)
    {
        await LoadAsync(id, null, ct);
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os dados da compra.");
            var input = new PestPurchaseInput(Operation, Version, Day, Supplier, Reference, CommercialNumber.Parse(Quantity, "Quantidade"),
                CommercialNumber.Parse(UnitCost, "Custo unitário"));
            if (!confirm)
            {
                Preview = await inventory.PreviewPurchaseAsync(id, input, ct);
                return Page();
            }
            var saved = await inventory.ReceivePurchaseAsync(id, input, ct);
            TempData["RegistroSalvo"] = "Compra registrada e estoque atualizado.";
            return LocalRedirect($"{Root}/{saved:D}");
        }
        catch (ConcurrentEdit error) { return FormError(error.Message, 409); }
        catch (Tonni.Application.InvalidData error) { return FormError(error.Message); }
    }

    private async Task LoadAsync(Guid id, Guid? purchase, CancellationToken ct)
    {
        inventory.RequirePurchases();
        Lot = await inventory.GetAsync(id, ct);
        if (purchase.HasValue) Detail = await inventory.PurchaseAsync(id, purchase.Value, ct);
    }
}
