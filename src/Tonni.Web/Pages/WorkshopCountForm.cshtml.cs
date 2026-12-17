using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class WorkshopCountFormModel(WorkshopCounting counting, WorkshopInventory stock) : PageModel
{
    private sealed record ReviewedCount(string? Category, string? Brand, WorkshopCountInputLine[] Items);
    public const int CatalogPageSize = 12;
    [BindProperty] public Guid Operation { get; set; } = Guid.NewGuid();
    [BindProperty] public string? CountText { get; set; }
    [BindProperty] public string? Reason { get; set; }
    [BindProperty] public string? Review { get; set; }
    [BindProperty(SupportsGet = true, Name = "q")] public string? Search { get; set; }
    [BindProperty(SupportsGet = true, Name = "p")] public int? ListPage { get; set; }
    [BindProperty(SupportsGet = true, Name = "material")] public Guid? SourceMaterial { get; set; }
    [BindProperty(SupportsGet = true, Name = "categoria")] public string? Category { get; set; }
    [BindProperty(SupportsGet = true, Name = "marca")] public string? Brand { get; set; }
    [BindProperty] public int CatalogPage { get; set; } = 1;
    public IReadOnlyList<string> Brands { get; private set; } = [];
    public IReadOnlyList<WorkshopStockRow> Candidates { get; private set; } = [];
    public IReadOnlyList<WorkshopCountLine>? Preview { get; private set; }
    public string? Error { get; private set; }
    public string Back => SourceMaterial is { } material ? $"{Request.PathBase}/estoque/{material:D}" :
        WorkshopCountHistoryModel.Address(Request, null, Search, ListPage);

    public async Task OnGetAsync(CancellationToken ct)
    {
        stock.Require(manage: true);
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira o material de origem.");
        if (SourceMaterial.HasValue)
        {
            var item = await stock.GetAsync(SourceMaterial.Value, ct);
            if (!item.Active) throw new Tonni.Application.InvalidData("Selecione um lote ativo para a contagem.");
            CountText = item.Code + ": ";
            Category ??= item.Category;
            Brand ??= item.Brand;
        }
        await LoadCatalogAsync(ct);
    }

    public async Task<IActionResult> OnPostFiltrarAsync(int? paginaLotes, CancellationToken ct)
    {
        stock.Require(manage: true);
        Review = null;
        CatalogPage = Math.Clamp(paginaLotes ?? 1, 1, 10000);
        try { await LoadCatalogAsync(ct); return Page(); }
        catch (Tonni.Application.InvalidData error) { return RenderError(error.Message, 400); }
    }

    public async Task<IActionResult> OnPostAdicionarAsync(Guid lote, CancellationToken ct)
    {
        stock.Require(manage: true);
        Review = null;
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os dados da contagem.");
            var code = await counting.CandidateCodeAsync(lote, Category, Brand, ct);
            var lines = (CountText ?? "").Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
            if (!lines.Any(line => string.Equals(line.Split(':', 2)[0].Trim(), code, StringComparison.OrdinalIgnoreCase)))
            {
                if (lines.Length >= WorkshopCounting.MaximumLots || (CountText?.Length ?? 0) + code.Length + 3 > 4500)
                    throw new Tonni.Application.InvalidData($"Selecione até {WorkshopCounting.MaximumLots} lotes por contagem.");
                CountText = (string.IsNullOrWhiteSpace(CountText) ? "" : CountText.TrimEnd() + "\n") + code + ": ";
                ModelState.Remove(nameof(CountText));
            }
            await LoadCatalogAsync(ct);
            return Page();
        }
        catch (Tonni.Application.InvalidData error) { return await FailedAsync(error.Message, 400, ct); }
    }

    public async Task<IActionResult> OnPostPreverAsync(CancellationToken ct)
    {
        stock.Require(manage: true);
        try
        {
            Preview = await counting.PreviewAsync(ReadLines(), ct, Category, Brand);
            Review = JsonSerializer.Serialize(new ReviewedCount(Category, Brand,
                Preview.Select(row => new WorkshopCountInputLine(row.Code, row.Counted, row.Version)).ToArray()));
            await LoadCatalogAsync(ct);
            return Page();
        }
        catch (Tonni.Application.InvalidData error) { return await FailedAsync(error.Message, 400, ct); }
    }

    public async Task<IActionResult> OnPostConfirmarAsync(CancellationToken ct)
    {
        stock.Require(manage: true);
        try
        {
            var lines = ReadLines();
            var confirmation = Review is { Length: > 0 and <= 8000 } ? JsonSerializer.Deserialize<ReviewedCount>(Review) : null;
            var reviewed = confirmation?.Items;
            if (reviewed is null || reviewed.Length != lines.Length || reviewed.Any(row => row is null)
                || confirmation!.Category != Category || confirmation.Brand != Brand
                || !reviewed.OrderBy(row => row.Code, StringComparer.Ordinal).Select(row => (row.Code, row.Counted))
                    .SequenceEqual(lines.Select(row => (row.Code, row.Counted))))
                throw new Tonni.Application.InvalidData("Confira a prévia sempre que alterar a contagem.");
            var result = await counting.CommitAsync(new(Operation, Reason, reviewed, Category, Brand), ct);
            TempData["RegistroSalvo"] = "Contagem confirmada.";
            return LocalRedirect(WorkshopCountHistoryModel.Address(Request, result.Id, Search, ListPage));
        }
        catch (JsonException) { return await FailedAsync("Confira novamente a prévia da contagem.", 400, ct); }
        catch (Tonni.Application.InvalidData error) { return await FailedAsync(error.Message, 400, ct); }
        catch (ConcurrentEdit error) { return await FailedAsync(error.Message, 409, ct); }
    }

    private WorkshopCountInputLine[] ReadLines()
    {
        if (!ModelState.IsValid || Operation == Guid.Empty || CountText is not { Length: > 0 and <= 4500 })
            throw new Tonni.Application.InvalidData("Informe os lotes e as quantidades contadas.");
        return CountText.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Select(line =>
        {
            var parts = line.Split(':', StringSplitOptions.TrimEntries);
            if (parts.Length != 2) throw new Tonni.Application.InvalidData("Informe um lote por linha no formato código: quantidade.");
            return new WorkshopCountInputLine(parts[0].ToUpperInvariant(), WorkshopStockModel.ReadQuantity(parts[1]));
        }).OrderBy(row => row.Code, StringComparer.Ordinal).ToArray();
    }

    private async Task LoadCatalogAsync(CancellationToken ct)
    {
        CatalogPage = Math.Clamp(CatalogPage, 1, 10000);
        Brands = await stock.BrandsAsync(false, ct);
        Candidates = await stock.ListAsync(null, Category, false, CatalogPage, CatalogPageSize, ct, Brand);
    }

    private async Task<IActionResult> FailedAsync(string message, int status, CancellationToken ct)
    {
        try { await LoadCatalogAsync(ct); }
        catch (Tonni.Application.InvalidData) { }
        return RenderError(message, status);
    }

    private IActionResult RenderError(string message, int status)
    {
        Review = null;
        Preview = null;
        Error = message;
        Response.StatusCode = status;
        return Page();
    }
}
