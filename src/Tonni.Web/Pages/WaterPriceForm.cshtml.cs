using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Tonni.Application;
using Tonni.Modules;

namespace Tonni.Web.Pages;

public sealed class WaterPriceFormModel(WaterPricing pricing) : WaterPricePageModel(pricing)
{
    [BindProperty] public WaterPriceInput Input { get; set; } = new(Guid.Empty, null, default, null, null, null, null);
    [BindProperty] public string Mode { get; set; } = WaterOrderFields.Exchange;
    [BindProperty] public int Quantity { get; set; } = 1;
    public WaterPriceRow? Detail { get; private set; }
    public WaterPriceTotals? Preview { get; private set; }
    public IReadOnlyList<WaterPriceChoice> Products { get; private set; } = [];
    public string Form(string? handler = null) => Link(Detail is { } row ? $"/{row.Price.Id:D}/editar" : "/novo", handler: handler);
    public string Back => Link(Detail is { } row ? $"/{row.Price.Id:D}" : "");

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        await LoadAsync(id, ct);
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira o produto informado.");
        if (Detail is { } row)
        {
            if (!row.Price.Active || !row.ProductActive) return LocalRedirect(Back);
            var price = row.Price;
            Input = new(price.ProductId, price.District, price.StartsOn, Money(price.Exchange), Money(price.WithoutExchange),
                Money(price.SingleSale), Money(price.DeliveryFee), price.Version);
        }
        else Input = Input with { ProductId = ProductFilter ?? Guid.Empty, StartsOn = WaterPricing.Today };
        return Page();
    }

    public Task<IActionResult> OnPostAsync([FromRoute] Guid? id, CancellationToken ct) => ProcessAsync(id, false, ct);
    public Task<IActionResult> OnPostPreviaAsync([FromRoute] Guid? id, CancellationToken ct) => ProcessAsync(id, true, ct);

    private async Task<IActionResult> ProcessAsync(Guid? id, bool preview, CancellationToken ct)
    {
        await LoadAsync(id, ct);
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os campos da tabela de preços.");
            if (preview)
            {
                Preview = await Pricing.PreviewAsync(id, Input, Mode, Quantity, ct);
                return Page();
            }
            var saved = await Pricing.SaveAsync(id, Input, ct);
            TempData["RegistroSalvo"] = "Tabela de preços salva.";
            return LocalRedirect(Link($"/{saved:D}"));
        }
        catch (ConcurrentEdit error) { return FormError(error.Message, StatusCodes.Status409Conflict); }
        catch (Tonni.Application.InvalidData error) { return FormError(error.Message); }
    }

    private async Task LoadAsync(Guid? id, CancellationToken ct)
    {
        Pricing.RequireManage();
        if (id.HasValue) Detail = await Pricing.DetailAsync(id.Value, ct);
        else Products = await Pricing.ProductsAsync(false, ct);
    }

    private static string Money(decimal amount) => amount.ToString("0.00", CultureInfo.GetCultureInfo("pt-BR"));
}
