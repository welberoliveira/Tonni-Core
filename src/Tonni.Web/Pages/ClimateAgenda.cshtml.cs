using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public abstract class ClimateAgendaPage(ClimateAgenda service) : RecordForm
{
    protected ClimateAgenda Agenda { get; } = service;
    [BindProperty(SupportsGet = true, Name = "inicio")] public DateOnly? Start { get; set; }
    [BindProperty(SupportsGet = true, Name = "fim")] public DateOnly? End { get; set; }
    [BindProperty(SupportsGet = true, Name = "tecnico")] public Guid? Technician { get; set; }
    [BindProperty(SupportsGet = true, Name = "status")] public string? State { get; set; }
    public bool MayManage => Agenda.Manage;
    public bool MayEdit => Agenda.MayEdit;
    public bool MayFilterTechnicians => Agenda.MayFilterTechnicians;
    public int Index => Math.Clamp(PageNumber ?? 1, 1, 10000);

    public string Link(string suffix = "", int? page = null, DateOnly? from = null, DateOnly? to = null) => QueryHelpers.AddQueryString($"{Request.PathBase}/agenda{suffix}",
        new Dictionary<string, string?> { ["inicio"] = (from ?? Start)?.ToString("yyyy-MM-dd"), ["fim"] = (to ?? End)?.ToString("yyyy-MM-dd"),
            ["tecnico"] = Technician?.ToString("D"), ["status"] = State, ["q"] = Search,
            ["p"] = (page ?? PageNumber) is > 1 and { } index ? index.ToString(System.Globalization.CultureInfo.InvariantCulture) : null });
}

public sealed record ClimateAgendaDay(DateOnly Date, IReadOnlyList<ClimateVisitRow> Visits);

public sealed class ClimateAgendaModel(ClimateAgenda service, ClimatePlans plans) : ClimateAgendaPage(service)
{
    public ClimateVisitRow? Detail { get; private set; }
    public IReadOnlyList<ClimateVisitRow> Rows { get; private set; } = [];
    public IReadOnlyList<ClimateChoice> Technicians { get; private set; } = [];
    public IReadOnlyList<ClimateAgendaDay> Days { get; private set; } = [];
    public bool WeekTruncated { get; private set; }
    public string ShiftWeek(int days)
    {
        var first = Start!.Value.AddDays(days);
        var last = first.AddDays(6);
        return Link(page: 1, from: first, to: last);
    }

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        Agenda.Require();
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os filtros da agenda.");
        if (id.HasValue) Detail = await Agenda.GetAsync(id.Value, ct);
        else
        {
            Start ??= ClimateAgenda.LocalDay(DateTimeOffset.UtcNow);
            if (Start.Value.Year is < 2000 or > 2100) throw new Tonni.Application.InvalidData("Informe uma data inicial válida.");
            End ??= Start.Value.AddDays(30);
            if (MayFilterTechnicians) Technicians = await plans.TechniciansAsync(ct);
            Rows = await Agenda.ListAsync(Start.Value, End.Value, Technician, State, Search, Index, ct);
            var lastDay = End.Value < Start.Value.AddDays(6) ? End.Value : Start.Value.AddDays(6);
            var appointments = await Agenda.WeekAsync(Start.Value, lastDay, Technician, State, Search, ct);
            WeekTruncated = appointments.Count > 500;
            var byDay = appointments.Take(500).ToLookup(row => ClimateAgenda.LocalDay(row.Visit.Starts));
            Days = Enumerable.Range(0, lastDay.DayNumber - Start.Value.DayNumber + 1).Select(index => Start.Value.AddDays(index))
                .Select(day => new ClimateAgendaDay(day, byDay[day].ToArray())).ToArray();
        }
        return Page();
    }

    public async Task<IActionResult> OnPostCancelarAsync([FromRoute] Guid id, int version, CancellationToken ct)
    {
        Agenda.Require(true);
        try
        {
            await Agenda.CancelAsync(id, version, ct);
            TempData["RegistroSalvo"] = "Visita cancelada. A ordem permanece disponível para reagendar.";
            return LocalRedirect(Link($"/{id:D}"));
        }
        catch (Tonni.Application.InvalidData error) { Detail = await Agenda.GetAsync(id, ct); return FormError(error.Message); }
        catch (ConcurrentEdit error) { Detail = await Agenda.GetAsync(id, ct); return FormError(error.Message, 409); }
    }
}
