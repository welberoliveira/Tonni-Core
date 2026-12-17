using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class SecuritySystemsModel(SecurityOperations service) : PageModel
{
    public IReadOnlyList<SystemRow> Rows { get; private set; } = [];
    public IReadOnlyList<SecurityOption> Sites { get; private set; } = [];
    public SystemRow? Detail { get; private set; }
    public Guid? Site { get; private set; }
    public string? Search { get; private set; }
    public bool Archived { get; private set; }
    public int PageNumber { get; private set; }
    public const int PageSize = 25;

    public async Task OnGetAsync(Guid? id, Guid? unidade, string? q, bool arquivados, int? p, CancellationToken ct)
    {
        Site = unidade;
        Search = q;
        Archived = arquivados;
        PageNumber = Math.Clamp(p ?? 1, 1, 10000);
        if (id.HasValue) Detail = await service.SystemAsync(id.Value, ct);
        else
        {
            Sites = await service.SiteOptionsAsync(ct);
            Rows = await service.SystemsAsync(q, Site, Archived, (PageNumber - 1) * PageSize, PageSize, ct);
        }
    }

    public async Task<IActionResult> OnPostSituacaoAsync(Guid id, int version, bool active, Guid? unidade, string? q, int? p, CancellationToken ct)
    {
        await service.SetSystemActiveAsync(id, active, version, ct);
        TempData["RegistroSalvo"] = active ? "Sistema restaurado." : "Sistema arquivado.";
        return RedirectToPage(new { unidade, q, p, arquivados = active });
    }
}
