using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class ExtinguisherAgendaModel(ExtinguisherSchedule schedule, Access access, TeamAdministration team, FiscalDocuments fiscal) : PageModel
{
    public ExtinguisherAppointmentRow? Detail { get; private set; }
    public IReadOnlyList<ExtinguisherAppointmentRow> Rows { get; private set; } = [];
    public bool MayManage => access.Unit.Administrator;
    public bool MayContact => ExtinguisherAgendaDocuments.MayContact(access.Unit);
    public IReadOnlyList<TeamMember> Technicians { get; private set; } = [];
    public Guid? Technician { get; private set; }
    private IReadOnlyDictionary<Guid, Guid> Charges { get; set; } = new Dictionary<Guid, Guid>();
    public string? FiscalLink(ExtinguisherAppointmentRow entry) => entry.Appointment.OrderId is Guid order
        && Charges.TryGetValue(order, out var charge) ? $"{Request.PathBase}/fiscal/novo?origem=cobranca:{charge:D}" : null;
    public DateOnly From { get; private set; }
    public DateOnly To { get; private set; }
    public string? Kind { get; private set; }
    public string? State { get; private set; }
    public string? Search { get; private set; }
    public int PageNumber { get; private set; }
    public string? Error { get; private set; }
    public const int PageSize = 25;

    public static string Time(int? minutes) => minutes is int value ? new TimeOnly(value / 60, value % 60).ToString("HH:mm") : "Sem horário definido";

    public async Task OnGetAsync(Guid? id, DateOnly? inicio, DateOnly? fim, string? tipo, string? situacao, string? q, Guid? tecnico, int? p, CancellationToken ct)
    {
        schedule.Require();
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os filtros da agenda.");
        From = inicio ?? ExtinguisherAgendaModelDate.Today;
        To = fim ?? ExtinguisherAgendaModelDate.End(From);
        Kind = tipo;
        State = situacao;
        Search = q;
        Technician = tecnico;
        PageNumber = Math.Clamp(p ?? 1, 1, 10000);
        if (id.HasValue)
        {
            Detail = await schedule.GetAsync(id.Value, ct);
            Charges = await fiscal.WorkshopAgendaChargesAsync([Detail], ct);
        }
        else
        {
            if (MayManage) Technicians = await team.AssigneesAsync(ct);
            Rows = await schedule.ListAsync(From, To, Kind, State, Search, PageNumber, PageSize, ct, Technician);
            Charges = await fiscal.WorkshopAgendaChargesAsync(Rows, ct);
        }
    }

    public async Task<IActionResult> OnPostCancelarAsync(Guid id, int version, CancellationToken ct)
    {
        try
        {
            await schedule.CancelAsync(id, version, ct);
            TempData["RegistroSalvo"] = "Compromisso cancelado.";
            return RedirectToPage(new { id });
        }
        catch (Tonni.Application.InvalidData error) { return await RetryAsync(id, error, 400, ct); }
        catch (ConcurrentEdit error) { return await RetryAsync(id, error, 409, ct); }
    }

    public async Task<IActionResult> OnPostConfirmarAsync(Guid id, int version, int confirmationVersion, bool confirmed, CancellationToken ct)
    {
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os dados da confirmação.");
            await schedule.ConfirmVisitAsync(id, version, confirmationVersion, confirmed, ct);
            TempData["RegistroSalvo"] = confirmed ? "Visita confirmada." : "Confirmação retirada.";
            return RedirectToPage(new { id });
        }
        catch (Tonni.Application.InvalidData error) { return await RetryAsync(id, error, 400, ct); }
        catch (ConcurrentEdit error) { return await RetryAsync(id, error, 409, ct); }
    }

    public async Task<IActionResult> OnPostOrdemAsync(Guid id, int version, CancellationToken ct)
    {
        try
        {
            var order = await schedule.OpenOrderAsync(id, version, ct);
            TempData["RegistroSalvo"] = "Ordem vinculada à agenda.";
            return RedirectToPage("/Orders", new { id = order });
        }
        catch (Tonni.Application.InvalidData error) { return await RetryAsync(id, error, 400, ct); }
        catch (ConcurrentEdit error) { return await RetryAsync(id, error, 409, ct); }
    }

    private async Task<IActionResult> RetryAsync(Guid id, Exception error, int status, CancellationToken ct)
    {
        Detail = await schedule.GetAsync(id, ct);
        Charges = await fiscal.WorkshopAgendaChargesAsync([Detail], ct);
        Error = error.Message;
        Response.StatusCode = status;
        return Page();
    }
}
