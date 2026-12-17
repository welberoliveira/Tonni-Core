using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class SecurityPlansModel(SecurityScheduling scheduling, SecurityPmoc pmoc) : PageModel
{
    public MaintenanceRow? Detail { get; private set; }
    public bool ShowPmoc { get; private set; }
    public IReadOnlyList<MaintenanceRow> Rows { get; private set; } = [];
    public string? Search { get; private set; }
    public bool Archived { get; private set; }
    public int PageNumber { get; private set; }
    public string? Error { get; private set; }
    public const int PageSize = 25;

    public async Task OnGetAsync(Guid? id, string? q, bool arquivados, int? p, CancellationToken ct)
    {
        Search = q;
        Archived = arquivados;
        PageNumber = Math.Clamp(p ?? 1, 1, 10000);
        if (id.HasValue) await LoadDetailAsync(id.Value, ct);
        else Rows = await scheduling.PlansAsync(q, Archived, (PageNumber - 1) * PageSize, PageSize, ct);
    }

    public async Task<IActionResult> OnPostGerarAsync(Guid id, int version, CancellationToken ct)
    {
        try
        {
            var visit = await scheduling.GenerateAsync(id, version, ct);
            TempData["RegistroSalvo"] = "Visita programada. A próxima data do plano foi atualizada.";
            return RedirectToPage("/SecurityAgenda", new { id = visit });
        }
        catch (Tonni.Application.InvalidData error) { return await RetryAsync(id, error.Message, 400, ct); }
        catch (ConcurrentEdit error) { return await RetryAsync(id, error.Message, 409, ct); }
    }

    public async Task<IActionResult> OnPostSituacaoAsync(Guid id, int version, bool active, CancellationToken ct)
    {
        try
        {
            await scheduling.SetPlanActiveAsync(id, active, version, ct);
            TempData["RegistroSalvo"] = active ? "Plano restaurado." : "Plano arquivado.";
            return RedirectToPage(new { id });
        }
        catch (Tonni.Application.InvalidData error) { return await RetryAsync(id, error.Message, 400, ct); }
    }

    private async Task<IActionResult> RetryAsync(Guid id, string error, int status, CancellationToken ct)
    {
        await LoadDetailAsync(id, ct);
        Error = error;
        Response.StatusCode = status;
        return Page();
    }

    private async Task LoadDetailAsync(Guid id, CancellationToken ct)
    {
        Detail = await scheduling.PlanAsync(id, ct);
        ShowPmoc = await pmoc.ShowInPlanAsync(id, ct);
    }
}
