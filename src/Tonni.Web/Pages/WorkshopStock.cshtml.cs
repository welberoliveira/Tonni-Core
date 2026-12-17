using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class WorkshopStockModel(WorkshopInventory stock) : PageModel
{
    [BindProperty(SupportsGet = true, Name = "q")] public string? Search { get; set; }
    [BindProperty(SupportsGet = true, Name = "categoria")] public string? Category { get; set; }
    [BindProperty(SupportsGet = true, Name = "marca")] public string? Brand { get; set; }
    [BindProperty(SupportsGet = true, Name = "tipo")] public string? ProductType { get; set; }
    [BindProperty(SupportsGet = true, Name = "quantidade")] public string? BalanceFilter { get; set; }
    [BindProperty(SupportsGet = true, Name = "ordenar")] public string? Sort { get; set; }
    [BindProperty(SupportsGet = true, Name = "entradas")] public int? IncomingPage { get; set; }
    [BindProperty(SupportsGet = true, Name = "saidas")] public int? OutgoingPage { get; set; }
    [BindProperty(SupportsGet = true, Name = "p")] public int? ListPage { get; set; }
    [BindProperty(SupportsGet = true, Name = "arquivados")] public bool Archived { get; set; }
    [BindProperty(SupportsGet = true, Name = "historico")] public int? HistoryPage { get; set; }
    public const int PageSize = 25;
    public int PageNumber => Math.Clamp(ListPage ?? 1, 1, 10000);
    public int MovementPage => Math.Clamp(HistoryPage ?? 1, 1, 10000);
    public bool MayManage => stock.MayManage;
    public bool Finance => stock.MayReadCosts;
    public Guid Operation { get; } = Guid.NewGuid();
    public WorkshopStockControlPage? Control { get; private set; }
    public WorkshopStockForecast? Forecast { get; private set; }
    public IReadOnlyList<string> ProductTypes { get; private set; } = [];
    public IReadOnlyList<string> Brands { get; private set; } = [];
    public WorkshopStockRow? Detail { get; private set; }
    public IReadOnlyList<WorkshopStockEntry> Movements { get; private set; } = [];
    public string? Error { get; private set; }
    [BindProperty] public string? MovementKind { get; set; }
    [BindProperty] public string? QuantityText { get; set; }
    [BindProperty] public string? Reason { get; set; }

    public static string Quantity(decimal amount) => amount.ToString("0.###", CultureInfo.GetCultureInfo("pt-BR"));
    public static string Cost(decimal? amount) => amount is decimal value
        ? "R$ " + value.ToString("#,0.00##", CultureInfo.GetCultureInfo("pt-BR")) : "A informar";
    public static decimal ReadQuantity(string? text, string field = "uma quantidade") =>
        decimal.TryParse(text?.Trim().Replace(',', '.'), NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign,
            CultureInfo.InvariantCulture, out var quantity) ? quantity : throw new Tonni.Application.InvalidData($"Informe {field} em números.");

    public static string Address(HttpRequest request, string suffix, string? search, string? category, int? page, bool archived,
        int? history = null, string? brand = null, string? productType = null, string? balance = null, string? sort = null,
        int? incoming = null, int? outgoing = null)
        => QueryHelpers.AddQueryString($"{request.PathBase}/estoque{suffix}", new Dictionary<string, string?>
        {
            ["q"] = search, ["categoria"] = category, ["marca"] = brand, ["p"] = page?.ToString(CultureInfo.InvariantCulture),
            ["tipo"] = productType, ["quantidade"] = balance, ["ordenar"] = sort,
            ["arquivados"] = archived ? "true" : null, ["historico"] = history?.ToString(CultureInfo.InvariantCulture),
            ["entradas"] = incoming?.ToString(CultureInfo.InvariantCulture), ["saidas"] = outgoing?.ToString(CultureInfo.InvariantCulture)
        });

    public string Link(string suffix = "", int? page = null, int? history = null, int? incoming = null, int? outgoing = null) =>
        Address(Request, suffix, Search, Category, page ?? Control?.Filter.Page ?? ListPage, Archived, history, Brand, ProductType, BalanceFilter, Sort,
            incoming, outgoing);

    public string Action(Guid id, string handler) => QueryHelpers.AddQueryString(Link($"/{id:D}"), "handler", handler);

    public async Task OnGetAsync(Guid? id, CancellationToken ct)
    {
        stock.Require();
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os filtros de estoque.");
        if (id.HasValue) await LoadAsync(id.Value, ct);
        else
        {
            Control = await stock.ControlAsync(new(Search, Category, Brand, ProductType, BalanceFilter, Sort, Archived, PageNumber, PageSize), ct);
            Brands = await stock.BrandsAsync(Archived, ct);
            ProductTypes = await stock.ProductTypesAsync(Archived, ct);
        }
    }

    public async Task<IActionResult> OnPostMovimentarAsync(Guid id, int version, Guid operation, CancellationToken ct)
    {
        stock.Require(manage: true);
        try
        {
            await stock.MoveAsync(id, new(operation, MovementKind, ReadQuantity(QuantityText), Reason, version), ct);
            TempData["RegistroSalvo"] = "Movimentação registrada.";
            return LocalRedirect(Link($"/{id:D}"));
        }
        catch (ConcurrentEdit error) { return await RetryAsync(id, error, 409, ct); }
        catch (Tonni.Application.InvalidData error) { return await RetryAsync(id, error, 400, ct); }
    }

    public async Task<IActionResult> OnPostSituacaoAsync(Guid id, bool active, int version, CancellationToken ct)
    {
        try
        {
            await stock.SetActiveAsync(id, active, version, ct);
            TempData["RegistroSalvo"] = active ? "Material restaurado." : "Material arquivado.";
            return LocalRedirect(Link($"/{id:D}"));
        }
        catch (ConcurrentEdit error) { return await RetryAsync(id, error, 409, ct); }
        catch (Tonni.Application.InvalidData error) { return await RetryAsync(id, error, 400, ct); }
    }

    private async Task LoadAsync(Guid id, CancellationToken ct)
    {
        Detail = await stock.GetAsync(id, ct);
        Movements = await stock.HistoryAsync(id, MovementPage, PageSize, ct);
        Forecast = await stock.ForecastAsync(id, IncomingPage ?? 1, OutgoingPage ?? 1, ct);
    }

    private async Task<IActionResult> RetryAsync(Guid id, Exception error, int status, CancellationToken ct)
    {
        await LoadAsync(id, ct);
        Error = error.Message;
        Response.StatusCode = status;
        return Page();
    }
}
