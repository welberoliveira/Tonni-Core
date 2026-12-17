using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class WaterAdjustmentFormModel(WaterInventory inventory) : WaterStockPage(inventory)
{
    [BindProperty] public WaterAdjustmentInput Input { get; set; } = new(Guid.Empty, Guid.Empty, null, 1, default, null);
    public IReadOnlyList<WaterStockChoice> Products { get; private set; } = [];
    public WaterAdjustmentPreview? Preview { get; private set; }

    public async Task OnGetAsync(CancellationToken ct)
    {
        await LoadAsync(ct);
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira o produto informado.");
        Input = new(Guid.NewGuid(), ProductFilter ?? Guid.Empty, WaterInventory.Increase, 1, WaterPricing.Today, null);
    }

    public Task<IActionResult> OnPostAsync(CancellationToken ct) => ProcessAsync(false, ct);
    public Task<IActionResult> OnPostPreviaAsync(CancellationToken ct) => ProcessAsync(true, ct);

    private async Task<IActionResult> ProcessAsync(bool preview, CancellationToken ct)
    {
        await LoadAsync(ct);
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os dados do ajuste.");
            if (preview)
            {
                Preview = await Inventory.PreviewAsync(Input, ct);
                Input = Input with { Confirmation = Preview.Signature };
                ModelState.Remove("Input.Confirmation");
                return Page();
            }
            var id = await Inventory.AdjustAsync(Input, ct);
            TempData["RegistroSalvo"] = "Ajuste registrado.";
            return LocalRedirect(Link($"/{id:D}"));
        }
        catch (ConcurrentEdit error) { return FormError(error.Message, StatusCodes.Status409Conflict); }
        catch (Tonni.Application.InvalidData error) { return FormError(error.Message); }
    }

    private async Task LoadAsync(CancellationToken ct)
    {
        Inventory.Require(manage: true);
        Products = await Inventory.ProductsAsync(true, ct);
    }
}
