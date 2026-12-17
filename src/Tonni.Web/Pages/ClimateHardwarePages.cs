using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class ClimateHardwareShopModel(ClimateHardwareOrders shop) : PageModel
{
    public ClimateHardwarePage<ClimateHardwareProduct> Result { get; private set; } = new([], 0, 1, 24);
    public string? Search { get; private set; }
    public bool MayOrder => shop.MayOrder;
    public string ShopPath => Request.PathBase + ClimateHardwareOrders.Shop;
    public string OrdersPath => Request.PathBase + ClimateHardwareOrders.Orders;
    public string PageUrl(int page) => QueryHelpers.AddQueryString(ShopPath, new Dictionary<string, string?>
    {
        ["q"] = Search, ["p"] = page.ToString()
    });

    public async Task OnGetAsync(string? q, int? p, CancellationToken ct)
    {
        Search = q;
        Result = await shop.CatalogAsync(q, p ?? 1, ct);
    }
}

public sealed class ClimateHardwareOrdersModel(ClimateHardwareOrders shop, IConfiguration configuration) : PageModel
{
    public static IReadOnlyList<(string Value, string Label)> States { get; } =
    [
        ("", "Todas"), (ClimateHardwareOrders.Pending, "Aguardando pagamento"), (ClimateHardwareOrders.Paid, "Pago"),
        (ClimateHardwareOrders.Shipped, "Enviado"), (ClimateHardwareOrders.Delivered, "Entregue"), (ClimateHardwareOrders.Cancelled, "Cancelado")
    ];
    public ClimateHardwarePage<ClimateHardwareOrderSummary> Result { get; private set; } = new([], 0, 1, 25);
    public ClimateHardwareOrderView? Detail { get; private set; }
    public string? Search { get; private set; }
    public string? Situation { get; private set; }
    public string? Error { get; private set; }
    public string ShopPath => Request.PathBase + ClimateHardwareOrders.Shop;
    public string OrdersPath => Request.PathBase + ClimateHardwareOrders.Orders;
    public bool MayOrder => shop.MayOrder;
    public string PaymentInstructions => configuration["Tonni:ClimateHardware:PaymentInstructions"] is { Length: > 0 } instructions
        ? instructions : "Consulte o Suporte Técnico com o código do pedido para receber as instruções de pagamento.";

    public string Link(string suffix = "", int? page = null) => QueryHelpers.AddQueryString(OrdersPath + suffix, new Dictionary<string, string?>
    {
        ["q"] = Search, ["situacao"] = Situation, ["p"] = page?.ToString(), ["tamanho"] = Result.Size == 25 ? null : Result.Size.ToString()
    });

    public async Task OnGetAsync([FromRoute] Guid? id, string? q, string? situacao, int? p, int? tamanho, CancellationToken ct)
    {
        Response.Headers.CacheControl = "no-store";
        Search = q;
        Situation = situacao;
        if (id is Guid order) Detail = await shop.GetAsync(order, ct);
        else Result = await shop.ListAsync(q, situacao, p ?? 1, tamanho ?? 25, ct);
    }

    public async Task<IActionResult> OnPostCancelarAsync([FromRoute] Guid id, int version, CancellationToken ct)
    {
        Response.Headers.CacheControl = "no-store";
        try
        {
            if (!ModelState.IsValid) throw new InvalidData("Confira a versão do pedido.");
            await shop.CancelAsync(id, version, ct);
            TempData["RegistroSalvo"] = "Pedido cancelado e itens devolvidos ao estoque.";
            return LocalRedirect(Link($"/{id:D}"));
        }
        catch (InvalidData error) { Error = error.Message; Response.StatusCode = 400; }
        catch (ConcurrentEdit error) { Error = error.Message; Response.StatusCode = 409; }
        Detail = await shop.GetAsync(id, ct);
        return Page();
    }
}

public sealed class ClimateHardwareFormModel(ClimateHardwareOrders shop) : RecordForm
{
    public sealed class ItemInput
    {
        public Guid OfferId { get; set; }
        public int Quantity { get; set; }
        public string Amount { get; set; } = "";
    }

    [BindProperty] public Guid Operation { get; set; } = Guid.NewGuid();
    [BindProperty] public int Version { get; set; }
    [BindProperty] public ClimateHardwareAddress Delivery { get; set; } = new(null, null, null, null, null, null, null, null);
    [BindProperty] public List<ItemInput> Items { get; set; } = [];
    public IReadOnlyList<ClimateHardwareProduct> Products { get; private set; } = [];
    public Guid? Id { get; private set; }
    public string OrdersPath => Request.PathBase + ClimateHardwareOrders.Orders;
    public string Back => Id is Guid id ? $"{OrdersPath}/{id:D}" : OrdersPath;
    public string FormPath => Id is Guid id ? $"{OrdersPath}/{id:D}/editar" : OrdersPath + "/novo";

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, Guid? produto, CancellationToken ct)
    {
        Response.Headers.CacheControl = "no-store";
        shop.RequireWrite();
        Id = id;
        if (id is Guid key)
        {
            var detail = await shop.GetAsync(key, ct);
            if (!detail.Pending) return LocalRedirect(Back);
            Version = detail.Version;
            Delivery = detail.Address;
            Items = detail.Items.Select(item => new ItemInput { OfferId = item.OfferId, Amount = item.Amount.ToString(System.Globalization.CultureInfo.InvariantCulture), Quantity = item.Quantity }).ToList();
        }
        else if (produto.HasValue) Items = [new() { OfferId = produto.Value, Quantity = 1 }];
        await LoadAsync(ct);
        return Page();
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        Response.Headers.CacheControl = "no-store";
        shop.RequireWrite();
        Id = id;
        try
        {
            if (!ModelState.IsValid || Items.Any(item => item.Quantity < 0)) throw new InvalidData("Confira os dados do pedido e as quantidades.");
            var items = Items.Where(item => item.Quantity > 0).Select(item =>
            {
                if (!decimal.TryParse(item.Amount, System.Globalization.NumberStyles.AllowDecimalPoint,
                    System.Globalization.CultureInfo.InvariantCulture, out var amount))
                    throw new InvalidData("Confira o preço apresentado para a placa.");
                return new ClimateHardwareSelection(item.OfferId, item.Quantity, amount);
            }).ToArray();
            var order = await shop.SaveAsync(id, new(Operation, Version, Delivery, items), ct);
            TempData["RegistroSalvo"] = id.HasValue ? "Pedido atualizado." : "Pedido registrado. Acompanhe o pagamento nesta ficha.";
            return LocalRedirect($"{OrdersPath}/{order:D}");
        }
        catch (InvalidData error) { await LoadAsync(ct); return FormError(error.Message, 400); }
        catch (ConcurrentEdit error) { await LoadAsync(ct); return FormError(error.Message, 409); }
    }

    private async Task LoadAsync(CancellationToken ct)
    {
        Products = await shop.ChoicesAsync(Id, ct);
        var quantities = Items.GroupBy(item => item.OfferId).ToDictionary(group => group.Key, group => group.First().Quantity);
        Items = Products.Select(product => new ItemInput
        {
            OfferId = product.Id, Amount = product.Amount.ToString(System.Globalization.CultureInfo.InvariantCulture), Quantity = Math.Clamp(quantities.GetValueOrDefault(product.Id), 0, 99)
        }).ToList();
    }
}
