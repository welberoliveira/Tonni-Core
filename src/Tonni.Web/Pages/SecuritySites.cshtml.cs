using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class SecuritySitesModel(SecurityOperations service, Access access) : PageModel
{
    public IReadOnlyList<SiteRow> Rows { get; private set; } = [];
    public SiteRow? Detail { get; private set; }
    public string? Search { get; private set; }
    public bool Archived { get; private set; }
    public bool MayPrepareQuote => SecurityQuotes.CanManage(access.Unit);
    public int PageNumber { get; private set; }
    public const int PageSize = 25;

    public async Task OnGetAsync(Guid? id, string? q, bool arquivados, int? p, CancellationToken ct)
    {
        Search = q;
        Archived = arquivados;
        PageNumber = Math.Clamp(p ?? 1, 1, 10000);
        if (id.HasValue) Detail = await service.SiteAsync(id.Value, ct);
        else Rows = await service.SitesAsync(q, Archived, (PageNumber - 1) * PageSize, PageSize, ct);
    }

    public async Task<IActionResult> OnPostSituacaoAsync(Guid id, int version, bool active, string? q, int? p, CancellationToken ct)
    {
        await service.SetSiteActiveAsync(id, active, version, ct);
        TempData["RegistroSalvo"] = active ? "Unidade restaurada." : "Unidade arquivada.";
        return RedirectToPage(new { q, p, arquivados = active });
    }
}
