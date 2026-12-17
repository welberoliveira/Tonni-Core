using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public abstract class PestStockPageModel(PestInventory inventory) : RecordForm
{
    protected PestInventory Inventory { get; } = inventory;
    [BindProperty(Name = "produto", SupportsGet = true)] public Guid? ProductId { get; set; }
    [BindProperty(Name = "deposito", SupportsGet = true)] public string? Depot { get; set; }
    [BindProperty(Name = "vencidos", SupportsGet = true)] public bool Expired { get; set; }
    public bool MayManage => Inventory.MayManage;
    public string BasePath => $"{Request.PathBase}/produtos";
    public int Index => Math.Clamp(PageNumber ?? 1, 1, 10000);
    public string Link(string suffix = "", string? handler = null, int? page = null, int? history = null, Guid? file = null) =>
        QueryHelpers.AddQueryString(BasePath + suffix, new Dictionary<string, string?>
        {
            ["produto"] = ProductId?.ToString("D"), ["deposito"] = Depot, ["q"] = Search, ["p"] = (page ?? PageNumber)?.ToString(CultureInfo.InvariantCulture),
            ["arquivados"] = Archived ? "true" : null, ["vencidos"] = Expired ? "true" : null,
            ["historico"] = history?.ToString(CultureInfo.InvariantCulture), ["arquivo"] = file?.ToString("D"), ["handler"] = handler
        });
    public static string Quantity(decimal value) => value.ToString("0.###", CultureInfo.GetCultureInfo("pt-BR"));
    protected static decimal ReadQuantity(string? value) =>
        decimal.TryParse(value?.Trim().Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var amount)
            ? amount : throw new Tonni.Application.InvalidData("Informe uma quantidade numérica.");
}

public sealed class PestStockDirectoryModel(PestInventory inventory) : PestStockPageModel(inventory)
{
    public bool MayPurchase => Inventory.MayManagePurchase;
    [BindProperty(Name = "historico", SupportsGet = true)] public int? HistoryPage { get; set; }
    [BindProperty] public string? Kind { get; set; }
    [BindProperty] public string? QuantityText { get; set; }
    [BindProperty] public string? Reason { get; set; }
    [BindProperty] public IFormFile? ReferenceFile { get; set; }
    public Guid Operation { get; private set; } = Guid.NewGuid();
    public PestStockPage? Results { get; private set; }
    public PestLotDetail? Detail { get; private set; }
    public PestMovePreview? Preview { get; private set; }
    public IReadOnlyList<PestChoice> Products { get; private set; } = [];

    public async Task OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        Inventory.Require();
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os filtros dos lotes.");
        if (id.HasValue) await LoadAsync(id.Value, ct);
        else
        {
            Products = await Inventory.ProductsAsync(ct);
            Results = await Inventory.ListAsync(Search, ProductId, Depot, Archived, Expired, Index, ct);
        }
    }

    public async Task<IActionResult> OnPostPreverAsync([FromRoute] Guid id, int version, Guid operation, CancellationToken ct)
    {
        Operation = operation;
        try
        {
            Preview = await Inventory.PreviewMoveAsync(id, new(Kind, ReadQuantity(QuantityText), Reason, version, operation), ct);
            await LoadAsync(id, ct);
            return Page();
        }
        catch (ConcurrentEdit error) { return await RetryAsync(id, error, 409, ct); }
        catch (Tonni.Application.InvalidData error) { return await RetryAsync(id, error, 400, ct); }
    }

    public async Task<IActionResult> OnPostMovimentarAsync([FromRoute] Guid id, int version, Guid operation, CancellationToken ct)
    {
        Operation = operation;
        try
        {
            await Inventory.MoveAsync(id, new(Kind, ReadQuantity(QuantityText), Reason, version, operation), ct);
            return Changed(id, "Movimentação registrada.");
        }
        catch (ConcurrentEdit error) { return await RetryAsync(id, error, 409, ct); }
        catch (Tonni.Application.InvalidData error) { return await RetryAsync(id, error, 400, ct); }
    }

    public async Task<IActionResult> OnPostSituacaoAsync([FromRoute] Guid id, bool active, int version, CancellationToken ct)
    {
        try
        {
            await Inventory.SetActiveAsync(id, new(active, version), ct);
            return Changed(id, active ? "Lote restaurado." : "Lote arquivado.");
        }
        catch (ConcurrentEdit error) { return await RetryAsync(id, error, 409, ct); }
        catch (Tonni.Application.InvalidData error) { return await RetryAsync(id, error, 400, ct); }
    }

    public async Task<IActionResult> OnPostAnexarAsync([FromRoute] Guid id, int version, Guid operation, CancellationToken ct)
    {
        Inventory.Require(true);
        try
        {
            var file = ReferenceFile ?? throw new Tonni.Application.InvalidData("Selecione a ficha de referência.");
            await using var content = file.OpenReadStream();
            await Inventory.AttachAsync(id, version, operation, new(file.FileName, content, file.Length), ct);
            return Changed(id, "Ficha de referência anexada.");
        }
        catch (ConcurrentEdit error) { return await RetryAsync(id, error, 409, ct); }
        catch (Tonni.Application.InvalidData error) { return await RetryAsync(id, error, 400, ct); }
    }

    public async Task<IActionResult> OnGetArquivoAsync([FromRoute] Guid id, Guid arquivo, CancellationToken ct)
    {
        var file = await Inventory.DownloadAsync(id, arquivo, ct);
        return File(file.Bytes, file.Media, file.Name);
    }

    private async Task LoadAsync(Guid id, CancellationToken ct) => Detail = await Inventory.DetailAsync(id, HistoryPage ?? 1, ct);

    private IActionResult Changed(Guid id, string message)
    {
        TempData["RegistroSalvo"] = message;
        return LocalRedirect(Link($"/{id:D}"));
    }

    private async Task<IActionResult> RetryAsync(Guid id, Exception error, int status, CancellationToken ct)
    {
        await LoadAsync(id, ct);
        return FormError(error.Message, status);
    }
}
