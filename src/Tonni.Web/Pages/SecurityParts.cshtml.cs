using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class SecurityPartsModel(SecurityInventory inventory, WorkService work, Access access) : PageModel
{
    public IReadOnlyList<SecurityPartRow> Rows { get; private set; } = [];
    public IReadOnlyList<SecurityMovementRow> Movements { get; private set; } = [];
    public SecurityPartRow? Detail { get; private set; }
    public WorkView? Order { get; private set; }
    public string? Search { get; private set; }
    public bool Archived { get; private set; }
    public bool MayArchive => access.Unit.Administrator;
    public int PageNumber { get; private set; }
    public int MovementPage { get; private set; }
    public const int PageSize = 25;

    public async Task OnGetAsync(Guid? id, string? q, bool arquivados, Guid? ordem, int? p, int? m, CancellationToken ct)
    {
        inventory.Require();
        Search = q;
        Archived = arquivados;
        PageNumber = Math.Clamp(p ?? 1, 1, 10000);
        MovementPage = Math.Clamp(m ?? 1, 1, 10000);
        if (ordem.HasValue) Order = await work.GetAsync(ordem.Value, false, ct);
        if (id.HasValue)
        {
            Detail = await inventory.GetAsync(id.Value, ct);
            Movements = await inventory.HistoryAsync(id, null, (MovementPage - 1) * PageSize, PageSize, ct);
        }
        else
        {
            Rows = await inventory.ListAsync(q, Archived, (PageNumber - 1) * PageSize, PageSize, ct);
            if (ordem.HasValue) Movements = await inventory.HistoryAsync(null, ordem, (MovementPage - 1) * PageSize, PageSize, ct);
        }
    }

    public async Task<IActionResult> OnPostSituacaoAsync(Guid id, int version, bool active, string? q, int? p, CancellationToken ct)
    {
        await inventory.SetActiveAsync(id, active, version, ct);
        TempData["RegistroSalvo"] = active ? "Peça restaurada." : "Peça arquivada.";
        return RedirectToPage(new { q, p, arquivados = active });
    }
}
