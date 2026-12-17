using Microsoft.AspNetCore.Mvc.RazorPages;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class WorkshopSealsModel(WorkService work) : PageModel
{
    public IReadOnlyList<WorkshopSealTrace> Rows { get; private set; } = [];
    public string? Search { get; private set; }
    public string? Status { get; private set; }
    public int PageNumber { get; private set; }
    public const int PageSize = 25;

    public async Task OnGetAsync(string? q, string? situacao, int? p, CancellationToken ct)
    {
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os filtros de selos.");
        Search = q;
        Status = situacao;
        PageNumber = Math.Clamp(p ?? 1, 1, 10000);
        Rows = await work.SealsAsync(Search, Status, PageNumber, PageSize, ct);
    }
}
