using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class SecurityMonitoringModel(SecurityOperations service) : PageModel
{
    public IReadOnlyList<OccurrenceRow> Rows { get; private set; } = [];
    public IReadOnlyList<MonitoringSource> Sources { get; private set; } = [];
    public string? Search { get; private set; }
    public int PageNumber { get; private set; }
    public const int PageSize = 25;
    public string? Error { get; private set; }
    [BindProperty] public MonitoringInput Input { get; set; } = new("", "", "Demonstração", "Alarme", "Normal", null, null);

    public async Task OnGetAsync(string? q, int? p, CancellationToken ct) => await LoadAsync(q, p, ct);

    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        service.Require(admin: true);
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os campos do evento.");
            var receipt = await service.ReceiveAsync(Input, ct);
            TempData["RegistroSalvo"] = receipt.Repeated ? "Protocolo já recebido. A ocorrência existente foi recuperada." : "Evento recebido e ocorrência aberta.";
            return RedirectToPage("/SecurityOccurrences", new { id = receipt.OccurrenceId });
        }
        catch (Tonni.Application.InvalidData error)
        {
            await LoadAsync(null, null, ct);
            Error = error.Message;
            Response.StatusCode = StatusCodes.Status400BadRequest;
            return Page();
        }
    }

    private async Task LoadAsync(string? q, int? p, CancellationToken ct)
    {
        Search = q;
        PageNumber = Math.Clamp(p ?? 1, 1, 10000);
        Rows = await service.OccurrencesAsync(Search, null, null, true, (PageNumber - 1) * PageSize, PageSize, ct);
        Sources = await service.MonitoringSourcesAsync(ct);
    }
}
