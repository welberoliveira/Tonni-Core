using Microsoft.AspNetCore.Mvc.RazorPages;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class WorkshopMovementsModel(WorkshopInventory stock) : PageModel
{
    public IReadOnlyList<WorkshopStockEntry> Rows { get; private set; } = [];
    public string? Search { get; private set; }
    public string? Kind { get; private set; }
    public int PageNumber { get; private set; }
    public const int PageSize = 25;
    public static IReadOnlyList<string> Kinds { get; } = ["Entrada", "Saída", "Ajuste"];
    public bool MayManage => stock.MayManage;
    public bool Finance => stock.MayReadCosts;

    public async Task OnGetAsync(string? q, string? tipo, int? p, CancellationToken ct)
    {
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os filtros dos movimentos.");
        PageNumber = Math.Clamp(p ?? 1, 1, 10000);
        Search = q;
        Kind = tipo;
        Rows = await stock.MovementsAsync(Search, Kind, PageNumber, PageSize, ct);
    }
}
