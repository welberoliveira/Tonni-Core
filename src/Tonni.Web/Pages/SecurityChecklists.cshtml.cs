using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class SecurityChecklistsModel(SecurityChecklists checklists, Access access) : PageModel
{
    public IReadOnlyList<SecurityChecklistRow> Rows { get; private set; } = [];
    public SecurityChecklistRow? Detail { get; private set; }
    public IReadOnlyList<int> Revisions { get; private set; } = [];
    public bool MayEdit => access.Unit.Administrator;
    public string? Search { get; private set; }
    public bool Archived { get; private set; }
    public int PageNumber { get; private set; }
    public const int PageSize = 25;

    public async Task OnGetAsync(Guid? id, int? revisao, string? q, bool arquivados, int? p, CancellationToken ct)
    {
        Search = q;
        Archived = arquivados;
        PageNumber = Math.Clamp(p ?? 1, 1, 10000);
        if (id.HasValue)
        {
            Detail = await checklists.GetAsync(id.Value, revisao, ct);
            Revisions = await checklists.RevisionNumbersAsync(id.Value, ct);
        }
        else Rows = await checklists.ListAsync(q, Archived, (PageNumber - 1) * PageSize, PageSize, ct);
    }

    public async Task<IActionResult> OnPostSituacaoAsync(Guid id, int version, bool active, CancellationToken ct)
    {
        await checklists.SetActiveAsync(id, active, version, ct);
        TempData["RegistroSalvo"] = active ? "Modelo restaurado." : "Modelo arquivado.";
        return RedirectToPage(new { id });
    }
}
