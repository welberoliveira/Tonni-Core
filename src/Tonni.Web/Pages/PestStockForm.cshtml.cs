using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class PestStockFormModel(PestInventory inventory) : PestStockPageModel(inventory)
{
    [BindProperty] public PestLotInput Input { get; set; } = new(null, null, null, null, null, null, null);
    [BindProperty] public string? OpeningText { get; set; }
    public PestLotView? Detail { get; private set; }
    public IReadOnlyList<PestChoice> Products { get; private set; } = [];
    public string Back => Link(Detail is null ? "" : $"/{Detail.Record.Id:D}");
    public string FormAddress => Link(Detail is null ? "/novo" : $"/{Detail.Record.Id:D}/editar");

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        await LoadAsync(id, ct);
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os dados do lote.");
        if (Detail is { Record: var row })
        {
            if (!row.Active) return LocalRedirect(Back);
            Input = new(row.ProductId, row.Batch, row.Depot, row.Unit, row.Supplier, row.ExpiresOn, null, row.Version);
        }
        else Input = new(ProductId, null, Depot, "L", null, null, null, Operation: Guid.NewGuid());
        return Page();
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        await LoadAsync(id, ct);
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os dados do lote.");
            var opening = string.IsNullOrWhiteSpace(OpeningText) ? Input.Opening : ReadQuantity(OpeningText);
            var saved = await Inventory.SaveAsync(id, Input with { Opening = opening }, ct);
            TempData["RegistroSalvo"] = "Lote salvo.";
            return LocalRedirect(Link($"/{saved:D}"));
        }
        catch (ConcurrentEdit error) { return FormError(error.Message, 409); }
        catch (Tonni.Application.InvalidData error) { return FormError(error.Message); }
    }

    private async Task LoadAsync(Guid? id, CancellationToken ct)
    {
        Inventory.Require(true);
        if (id.HasValue) Detail = await Inventory.GetAsync(id.Value, ct);
        Products = await Inventory.ProductsAsync(ct);
        if (Detail is { Record: var row } && Products.All(item => item.Id != row.ProductId))
            Products = [.. Products, new(row.ProductId, Detail.Product)];
    }
}
