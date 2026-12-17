using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class SecurityTriageModel(SecurityOperations service) : PageModel
{
    public OccurrenceRow? Detail { get; private set; }
    public IReadOnlyList<OccurrenceRow> Rows { get; private set; } = [];
    public IReadOnlyList<SecurityOption> Technicians { get; private set; } = [];
    public string? Search { get; private set; }
    public string SelectedState { get; private set; } = "Aberta";
    public int PageNumber { get; private set; }
    public const int PageSize = 25;
    public string? Error { get; private set; }
    [BindProperty] public Guid Technician { get; set; }
    [BindProperty] public string Priority { get; set; } = "Normal";
    [BindProperty] public string? Deadline { get; set; }
    [BindProperty] public bool CreateOrder { get; set; } = true;
    [BindProperty] public string? Note { get; set; }
    [BindProperty] public int Version { get; set; }

    public async Task<IActionResult> OnGetAsync(Guid? id, string? q, string? status, int? p, CancellationToken ct)
    {
        service.Require(admin: true);
        if (id.HasValue)
        {
            await LoadAsync(id.Value, ct);
            var item = Detail!.Occurrence;
            if (item.Resolved.HasValue) return RedirectToPage("/SecurityOccurrences", new { id });
            Technician = item.AssigneeId ?? Guid.Empty;
            Priority = item.Priority;
            Deadline = Ui.DateTimeLocal(item.Due ?? DateTimeOffset.UtcNow.AddDays(1));
            Version = item.Version;
        }
        else
        {
            Search = q;
            SelectedState = status ?? "Aberta";
            PageNumber = Math.Clamp(p ?? 1, 1, 10000);
            Rows = await service.OccurrencesAsync(q, SelectedState, null, false, (PageNumber - 1) * PageSize, PageSize, ct);
        }
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(Guid id, CancellationToken ct)
    {
        service.Require(admin: true);
        if (!ModelState.IsValid || !DateTime.TryParseExact(Deadline, "yyyy-MM-ddTHH:mm", System.Globalization.CultureInfo.InvariantCulture,
            System.Globalization.DateTimeStyles.None, out var local)) return await RetryAsync(id, "Confira o responsável, a prioridade e o prazo.", 400, ct);
        try
        {
            await service.TriageAsync(id, new TriageInput(Technician, Priority, Ui.LocalTime(local), CreateOrder, Note, Version), ct);
            TempData["RegistroSalvo"] = "Ocorrência encaminhada.";
            return RedirectToPage("/SecurityOccurrences", new { id });
        }
        catch (Tonni.Application.InvalidData error) { return await RetryAsync(id, error.Message, 400, ct); }
        catch (ConcurrentEdit error) { return await RetryAsync(id, error.Message, 409, ct); }
    }

    private async Task LoadAsync(Guid id, CancellationToken ct)
    {
        Detail = await service.OccurrenceAsync(id, ct);
        Technicians = await service.TechniciansAsync(ct);
    }

    private async Task<IActionResult> RetryAsync(Guid id, string error, int status, CancellationToken ct)
    {
        await LoadAsync(id, ct);
        Error = error;
        Response.StatusCode = status;
        return Page();
    }
}
