using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class WorkshopStockFormModel(WorkshopInventory stock, PurchaseFormDrafts drafts) : RecordForm
{
    [BindProperty] public WorkshopMaterialInput Input { get; set; } = new(null, null, null, null, null, null, null);
    [BindProperty] public string? Opening { get; set; }
    [BindProperty] public string? CostText { get; set; }
    [BindProperty] public string? SalePrice { get; set; }
    [BindProperty] public string? PurchasePrice { get; set; }
    [BindProperty] public bool PricesPosted { get; set; }
    [BindProperty(SupportsGet = true, Name = "categoria")] public string? Category { get; set; }
    [BindProperty(SupportsGet = true, Name = "marca")] public string? BrandFilter { get; set; }
    [BindProperty(SupportsGet = true, Name = "tipo")] public string? TypeFilter { get; set; }
    [BindProperty(SupportsGet = true, Name = "quantidade")] public string? BalanceFilter { get; set; }
    [BindProperty(SupportsGet = true, Name = "ordenar")] public string? Sort { get; set; }
    [BindProperty(SupportsGet = true, Name = "rascunhoCompra")] public Guid? PurchaseDraft { get; set; }
    public WorkshopStockRow? Detail { get; private set; }
    public bool Finance => stock.MayReadCosts;
    public IReadOnlyList<string> Brands { get; private set; } = [];
    public IReadOnlyList<string> ProductTypes { get; private set; } = [];
    private PurchaseFormDraft? Source { get; set; }
    public string Back => Source?.Return() ?? Link(Detail is { } detail ? $"/{detail.Id:D}" : "");
    public string Link(string suffix = "") => WorkshopStockModel.Address(Request, suffix, Search, Category, PageNumber, Archived, brand: BrandFilter,
        productType: TypeFilter, balance: BalanceFilter, sort: Sort);

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        await LoadAsync(id, false, ct);
        if (id.HasValue)
        {
            if (!Detail!.Active) return LocalRedirect(Back);
            Input = new(Detail.Code, Detail.Name, Detail.Category, Detail.Batch, Detail.Unit, Detail.Location, Detail.Supplier,
                Version: Detail.Version, Brand: Detail.Brand, ProductType: Detail.ProductType);
            var culture = CultureInfo.GetCultureInfo("pt-BR");
            SalePrice = Detail.Prices?.SalePrice?.ToString("0.00", culture);
            PurchasePrice = Detail.Prices?.PurchasePrice?.ToString("0.00##", culture);
        }
        return Page();
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        await LoadAsync(id, true, ct);
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os dados do material.");
            var opening = string.IsNullOrWhiteSpace(Opening) ? Input.OpeningBalance : WorkshopStockModel.ReadQuantity(Opening);
            var cost = string.IsNullOrWhiteSpace(CostText) ? Input.UnitCost : WorkshopStockModel.ReadQuantity(CostText, "um custo unitário");
            var prices = PricesPosted ? new WorkshopMaterialPrices(Price(SalePrice, "um preço de venda"),
                Price(PurchasePrice, "um preço de compra")) : Input.Prices;
            var saved = await stock.SaveAsync(id, Input with { OpeningBalance = opening, Brand = Input.Brand ?? "", UnitCost = cost, Prices = prices, ProductType = Input.ProductType ?? "" }, ct);
            TempData["RegistroSalvo"] = "Material salvo.";
            return LocalRedirect(Source?.Return(saved) ?? Link($"/{saved:D}"));
        }
        catch (ConcurrentEdit error) { return FormError(error.Message, 409); }
        catch (Tonni.Application.InvalidData error) { return FormError(error.Message); }
    }

    private static decimal? Price(string? value, string field) => string.IsNullOrWhiteSpace(value) ? null : WorkshopStockModel.ReadQuantity(value, field);

    private async Task LoadAsync(Guid? id, bool saving, CancellationToken ct)
    {
        stock.Require(manage: true);
        Brands = await stock.BrandOptionsAsync(ct);
        ProductTypes = await stock.ProductTypeOptionsAsync(ct);
        if (Request.Query.ContainsKey("rascunhoCompra") && !PurchaseDraft.HasValue || PurchaseDraft.HasValue && id.HasValue)
            throw new MissingRecord();
        if (PurchaseDraft.HasValue) Source = await drafts.SourceAsync(PurchaseDraft.Value, PurchaseDraftDestination.Material, saving, ct);
        if (id.HasValue) Detail = await stock.GetAsync(id.Value, ct);
    }
}
