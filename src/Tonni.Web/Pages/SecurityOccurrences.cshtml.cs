using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class SecurityOccurrencesModel(SecurityOperations service, Access access) : PageModel
{
    public IReadOnlyList<OccurrenceRow> Rows { get; private set; } = [];
    public IReadOnlyList<OccurrenceHistoryRow> History { get; private set; } = [];
    public IReadOnlyList<SecurityOption> Sites { get; private set; } = [];
    public OccurrenceRow? Detail { get; private set; }
    public string? Search { get; private set; }
    public string? Status { get; private set; }
    public Guid? Site { get; private set; }
    public int PageNumber { get; private set; }
    public const int PageSize = 25;
    public bool MayTriage => access.Unit.Administrator;
    public string? Error { get; private set; }
    public string? Resolution { get; private set; }
    public string? ReopeningReason { get; private set; }

    public async Task OnGetAsync(Guid? id, string? q, string? status, Guid? unidade, int? p, CancellationToken ct)
    {
        Search = q;
        Status = status;
        Site = unidade;
        PageNumber = Math.Clamp(p ?? 1, 1, 10000);
        if (id.HasValue) await LoadDetailAsync(id.Value, ct);
        else
        {
            Sites = await service.SiteOptionsAsync(ct);
            Rows = await service.OccurrencesAsync(q, status, unidade, false, (PageNumber - 1) * PageSize, PageSize, ct);
        }
    }

    public async Task<IActionResult> OnPostResolverAsync(Guid id, int version, string? resolution, CancellationToken ct)
    {
        try
        {
            await service.ResolveAsync(id, version, resolution, ct);
            TempData["RegistroSalvo"] = "Ocorrência resolvida.";
            return RedirectToPage(new { id });
        }
        catch (Tonni.Application.InvalidData error)
        {
            Resolution = resolution;
            return await RetryAsync(id, error.Message, StatusCodes.Status400BadRequest, ct);
        }
    }

    public async Task<IActionResult> OnPostReabrirAsync(Guid id, int version, string? reason, CancellationToken ct)
    {
        try
        {
            await service.ReopenAsync(id, version, reason, ct);
            TempData["RegistroSalvo"] = "Ocorrência reaberta.";
            return RedirectToPage(new { id });
        }
        catch (Exception error) when (error is Tonni.Application.InvalidData or ConcurrentEdit)
        {
            ReopeningReason = reason;
            var status = error is ConcurrentEdit ? StatusCodes.Status409Conflict : StatusCodes.Status400BadRequest;
            return await RetryAsync(id, error.Message, status, ct);
        }
    }

    private async Task<IActionResult> RetryAsync(Guid id, string message, int status, CancellationToken ct)
    {
        await LoadDetailAsync(id, ct);
        Error = message;
        Response.StatusCode = status;
        return Page();
    }

    private async Task LoadDetailAsync(Guid id, CancellationToken ct)
    {
        Detail = await service.OccurrenceAsync(id, ct);
        History = await service.HistoryAsync(id, ct);
    }
}
