using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Tonni.Application;
using Tonni.Modules;

namespace Tonni.Web.Pages;

public sealed class WaterPurchaseFormModel(WaterPurchasing purchasing, WaterInventory inventory, PurchaseFormDrafts drafts) : WaterBuyingPage(purchasing)
{
    [BindProperty] public WaterPurchaseInput Input { get; set; } = new(Guid.Empty, Guid.Empty, Guid.Empty, 1, null, null);
    public WaterPurchaseRow? Detail { get; private set; }
    public IReadOnlyList<WaterStockChoice> Products { get; private set; } = [];
    public IReadOnlyList<WorkshopSupplierOption> Suppliers { get; private set; } = [];
    public string Form => Link(Detail is { } row ? $"/{row.Purchase.Id:D}/editar" : "/novo");
    public string Back => Link(Detail is { } row ? $"/{row.Purchase.Id:D}" : "");
    public string NewSupplier => Link(Detail is { } row ? $"/{row.Purchase.Id:D}/editar" : "/novo", handler: "NovoFornecedor");

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, Guid? rascunhoCompra, Guid? fornecedorCriado, CancellationToken ct)
    {
        await LoadAsync(id, ct);
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira o fornecedor e o produto informados.");
        if (Detail is { } row)
        {
            if (row.Status != WaterPurchasing.Pending) return LocalRedirect(Back);
            var item = row.Purchase;
            Input = new(Guid.NewGuid(), item.SupplierId, item.ProductId, item.Quantity,
                item.Value?.ToString("0.00", CultureInfo.GetCultureInfo("pt-BR")), item.Expected, item.Version);
        }
        else Input = new(Guid.NewGuid(), SupplierFilter ?? Guid.Empty, ProductFilter ?? Guid.Empty, 1, null, null);
        if (rascunhoCompra.HasValue)
            drafts.Restore(ModelState, rascunhoCompra.Value, id, Input.Version, fornecedorCriado, "Input.SupplierId",
                Suppliers.Any(row => row.Id == fornecedorCriado));
        return Page();
    }

    public async Task<IActionResult> OnPostNovoFornecedorAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        await LoadAsync(id, ct);
        try
        {
            if (Detail is { } row && (row.Status != WaterPurchasing.Pending || row.Purchase.Version != Input.Version))
                throw new ConcurrentEdit();
            return LocalRedirect(drafts.Start(Request, Form, id, Input.Version, await Request.ReadFormAsync(ct)));
        }
        catch (ConcurrentEdit error) { return FormError(error.Message, 409); }
        catch (Tonni.Application.InvalidData error) { return FormError(error.Message); }
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        await LoadAsync(id, ct);
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os dados da compra.");
            var saved = await Purchasing.SavePurchaseAsync(id, Input, ct);
            TempData["RegistroSalvo"] = "Compra salva.";
            return LocalRedirect(Link($"/{saved:D}"));
        }
        catch (ConcurrentEdit error) { return FormError(error.Message, StatusCodes.Status409Conflict); }
        catch (Tonni.Application.InvalidData error) { return FormError(error.Message); }
    }

    private async Task LoadAsync(Guid? id, CancellationToken ct)
    {
        Purchasing.Require(manage: true);
        if (id.HasValue) Detail = await Purchasing.PurchaseAsync(id.Value, ct);
        Products = await inventory.ProductsAsync(true, ct);
        Suppliers = await Purchasing.ActiveSuppliersAsync(ct);
    }
}
