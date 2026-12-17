using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public abstract class WaterStockPage(WaterInventory inventory) : RecordForm
{
    protected WaterInventory Inventory { get; } = inventory;
    [BindProperty(SupportsGet = true, Name = "produto")] public Guid? ProductFilter { get; set; }
    [BindProperty(SupportsGet = true, Name = "ordem")] public Guid? OrderFilter { get; set; }
    [BindProperty(SupportsGet = true, Name = "compra")] public Guid? PurchaseFilter { get; set; }
    [BindProperty(SupportsGet = true, Name = "tipo")] public string? Kind { get; set; }
    [BindProperty(SupportsGet = true, Name = "inicio")] public DateOnly? From { get; set; }
    [BindProperty(SupportsGet = true, Name = "fim")] public DateOnly? To { get; set; }
    public bool MayAdjust => Inventory.MayAdjust;
    public bool MayReadPurchases => Inventory.MayReadPurchases;
    public int Index => Math.Clamp(PageNumber ?? 1, 1, 10000);
    public string Root => $"{Request.PathBase}/estoque";
    public string Link(string suffix = "", int? page = null, string? handler = null) => QueryHelpers.AddQueryString(Root + suffix, new Dictionary<string, string?>
    {
        ["produto"] = ProductFilter?.ToString("D"), ["ordem"] = OrderFilter?.ToString("D"), ["compra"] = PurchaseFilter?.ToString("D"),
        ["tipo"] = Kind, ["inicio"] = Iso(From), ["fim"] = Iso(To), ["q"] = Search,
        ["p"] = (page ?? Index) > 1 ? (page ?? Index).ToString(CultureInfo.InvariantCulture) : null, ["handler"] = handler
    });
    public static string? Iso(DateOnly? day) => day?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
}

public sealed class WaterStockLedgerModel(WaterInventory inventory) : WaterStockPage(inventory)
{
    public WaterMovementPage? Results { get; private set; }
    public WaterMovementRow? Detail { get; private set; }
    public IReadOnlyList<WaterStockChoice> Products { get; private set; } = [];

    public async Task OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os filtros do estoque.");
        if (id.HasValue) Detail = await Inventory.GetAsync(id.Value, ct);
        else
        {
            Results = await Inventory.ListAsync(new(ProductFilter, OrderFilter, PurchaseFilter, null, Kind, From, To, Search), Index, ct);
            Products = await Inventory.ProductsAsync(false, ct);
        }
    }
}
