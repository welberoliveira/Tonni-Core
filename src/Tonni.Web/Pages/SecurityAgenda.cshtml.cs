using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class SecurityAgendaModel(SecurityScheduling scheduling, SecurityOperations security, Access access) : PageModel
{
    private const int PageSize = 28;
    private static readonly DateOnly FirstDate = new(2000, 1, 1);
    private static readonly DateOnly LastDate = new(2100, 12, 31);
    public const string Unassigned = "sem-tecnico";
    public static CultureInfo Portuguese { get; } = CultureInfo.GetCultureInfo("pt-BR");
    public static IReadOnlyList<(string Key, string Label)> Views { get; } =
        [("dia", "Dia"), ("semana", "Semana"), ("mes", "Mês"), ("lista", "Lista")];

    [BindProperty(SupportsGet = true, Name = "visao")] public string? ViewFilter { get; set; }
    [BindProperty(SupportsGet = true, Name = "data")] public DateOnly? DayFilter { get; set; }
    [BindProperty(SupportsGet = true, Name = "inicio")] public DateOnly? FromFilter { get; set; }
    [BindProperty(SupportsGet = true, Name = "fim")] public DateOnly? ToFilter { get; set; }
    [BindProperty(SupportsGet = true, Name = "unidade")] public Guid? Site { get; set; }
    [BindProperty(SupportsGet = true, Name = "tecnico")] public string? TechnicianFilter { get; set; }
    [BindProperty(SupportsGet = true, Name = "plano")] public Guid? Plan { get; set; }
    [BindProperty(SupportsGet = true, Name = "status")] public string? State { get; set; }
    [BindProperty(SupportsGet = true, Name = "p")] public int? PageFilter { get; set; }

    public VisitRow? Detail { get; private set; }
    public IReadOnlyList<VisitRow> Rows { get; private set; } = [];
    public IReadOnlyList<SecurityOption> Sites { get; private set; } = [];
    public IReadOnlyList<SecurityOption> Technicians { get; private set; } = [];
    public bool MayManage => access.Unit.Administrator;
    public bool WithoutTechnician => TechnicianFilter == Unassigned;
    public Guid? Technician { get; private set; }
    public string Mode { get; private set; } = "lista";
    public bool IsList => Mode == "lista";
    public DateOnly Today => SecurityScheduling.LocalDate(DateTimeOffset.UtcNow);
    public DateOnly Anchor { get; private set; }
    public DateOnly Start { get; private set; }
    public DateOnly End { get; private set; }
    public int PageNumber { get; private set; }
    public bool HasNext { get; private set; }
    public string? Error { get; private set; }
    public string RangeLabel => Mode switch
    {
        "mes" => Start.ToString("MMMM 'de' yyyy", Portuguese),
        "dia" => Start.ToString("dddd, d 'de' MMMM 'de' yyyy", Portuguese),
        _ => $"{Display(Start)} a {Display(End)}"
    };

    public async Task OnGetAsync(Guid? id, CancellationToken ct)
    {
        security.Require(admin: WithoutTechnician);
        ReadFilters();
        if (id is Guid visit)
        {
            Detail = await scheduling.VisitAsync(visit, ct);
            return;
        }

        Sites = await security.SiteOptionsAsync(ct);
        if (MayManage) Technicians = await security.TechniciansAsync(ct);
        if (IsList)
        {
            var page = await scheduling.VisitsAsync(Start, End, Site, Technician, Plan, State,
                (PageNumber - 1) * PageSize, PageSize + 1, ct, WithoutTechnician);
            HasNext = page.Count > PageSize && PageNumber < 10000;
            Rows = page.Take(PageSize).ToArray();
        }
        else Rows = await scheduling.CalendarVisitsAsync(Start, End, Site, Technician, Plan, State, ct, WithoutTechnician);
    }

    public string Link(Guid? id = null, string? mode = null, DateOnly? day = null, int? page = null, string? handler = null)
    {
        var view = mode ?? Mode;
        var parameters = new Dictionary<string, string?>
        {
            ["visao"] = view, ["unidade"] = Site?.ToString("D"), ["tecnico"] = TechnicianFilter, ["plano"] = Plan?.ToString("D"),
            ["status"] = State, ["id"] = id?.ToString("D"), ["handler"] = handler
        };
        if (view == "lista")
        {
            var start = day ?? (IsList ? Start : Anchor);
            var length = IsList ? End.DayNumber - Start.DayNumber : 30;
            parameters["inicio"] = Iso(start);
            parameters["fim"] = Iso(Clamp(start.AddDays(length)));
            var number = page ?? PageNumber;
            if (number > 1) parameters["p"] = number.ToString(CultureInfo.InvariantCulture);
        }
        else parameters["data"] = Iso(day ?? Anchor);
        return QueryHelpers.AddQueryString(Request.PathBase + "/agenda", parameters);
    }

    public string VisitForm(Guid? id = null) =>
        QueryHelpers.AddQueryString(RecordForm.Address(Request, "agenda", id, null, null, false, Site),
            new Dictionary<string, string?> { ["voltarAgenda"] = Link(), ["data"] = id is null ? Iso(Anchor) : null });

    public string? Adjacent(int direction)
    {
        if ((direction < 0 && Start == FirstDate) || (direction > 0 && End == LastDate)) return null;
        var next = Mode switch
        {
            "mes" => Start.AddMonths(direction),
            "semana" => Monday(Anchor).AddDays(7 * direction),
            "dia" => Anchor.AddDays(direction),
            _ => Start.AddDays((End.DayNumber - Start.DayNumber + 1) * direction)
        };
        return Link(day: Clamp(next), page: 1);
    }

    public DateOnly FirstDisplayDay(VisitRow row) => ClampToPeriod(SecurityScheduling.LocalDate(row.Visit.Starts));

    public ILookup<DateOnly, VisitRow> CalendarDays() => Rows.SelectMany(row =>
    {
        var first = FirstDisplayDay(row);
        var last = ClampToPeriod(SecurityScheduling.LocalDate(row.Visit.Ends.AddTicks(-1)));
        return Enumerable.Range(0, last.DayNumber - first.DayNumber + 1).Select(offset => (Day: first.AddDays(offset), Row: row));
    }).ToLookup(item => item.Day, item => item.Row);

    public static string VisitHours(VisitRow row, DateOnly day)
    {
        var first = SecurityScheduling.LocalDate(row.Visit.Starts);
        var last = SecurityScheduling.LocalDate(row.Visit.Ends);
        var start = first < day ? "00:00" : SecurityScheduling.LocalTime(row.Visit.Starts).ToString("HH:mm", Portuguese);
        var end = last > day ? "24:00" : SecurityScheduling.LocalTime(row.Visit.Ends).ToString("HH:mm", Portuguese);
        return $"{start}–{end}";
    }

    public static DateOnly Monday(DateOnly day) => day.AddDays(-((int)day.DayOfWeek + 6) % 7);
    public static string Display(DateOnly day) => day.ToString("dd/MM/yyyy", Portuguese);
    public static string Iso(DateOnly day) => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    public async Task<IActionResult> OnPostCancelarAsync(Guid id, int version, CancellationToken ct)
    {
        ReadFilters();
        try
        {
            await scheduling.CancelAsync(id, version, ct);
            TempData["RegistroSalvo"] = "Visita cancelada.";
            return LocalRedirect(Link(id));
        }
        catch (Tonni.Application.InvalidData error) { return await RetryAsync(id, error.Message, 400, ct); }
        catch (ConcurrentEdit error) { return await RetryAsync(id, error.Message, 409, ct); }
    }

    public async Task<IActionResult> OnPostOrdemAsync(Guid id, int version, CancellationToken ct)
    {
        ReadFilters();
        try
        {
            var order = await scheduling.OpenOrderAsync(id, version, ct);
            TempData["RegistroSalvo"] = "Ordem vinculada à visita.";
            return RedirectToPage("/Orders", new { id = order });
        }
        catch (Tonni.Application.InvalidData error) { return await RetryAsync(id, error.Message, 400, ct); }
        catch (ConcurrentEdit error) { return await RetryAsync(id, error.Message, 409, ct); }
    }

    private void ReadFilters()
    {
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os filtros da agenda.");
        Mode = ViewFilter ?? "lista";
        if (!Views.Any(view => view.Key == Mode)) throw new Tonni.Application.InvalidData("Selecione uma visão válida da agenda.");
        if (!string.IsNullOrEmpty(TechnicianFilter) && !WithoutTechnician)
        {
            if (!Guid.TryParse(TechnicianFilter, out var id)) throw new Tonni.Application.InvalidData("Selecione um responsável válido.");
            Technician = id;
        }
        Anchor = IsList ? FromFilter ?? DayFilter ?? Today : DayFilter ?? FromFilter ?? Today;
        if (Anchor < FirstDate || Anchor > LastDate) throw new Tonni.Application.InvalidData("Selecione uma data válida para a agenda.");
        var monday = Monday(Anchor);
        Start = Mode switch { "semana" => Clamp(monday), "mes" => new(Anchor.Year, Anchor.Month, 1), _ => Anchor };
        End = Mode switch
        {
            "semana" => Clamp(monday.AddDays(6)),
            "mes" => Start.AddMonths(1).AddDays(-1),
            "dia" => Start,
            _ => ToFilter ?? Clamp(Start.AddDays(30))
        };
        if (End < Start || End > LastDate || End.DayNumber - Start.DayNumber > 92)
            throw new Tonni.Application.InvalidData("Selecione um período de até 93 dias.");
        PageNumber = IsList ? Math.Clamp(PageFilter ?? 1, 1, 10000) : 1;
    }

    private DateOnly ClampToPeriod(DateOnly day) => day < Start ? Start : day > End ? End : day;
    private static DateOnly Clamp(DateOnly day) => day < FirstDate ? FirstDate : day > LastDate ? LastDate : day;

    private async Task<IActionResult> RetryAsync(Guid id, string error, int status, CancellationToken ct)
    {
        Detail = await scheduling.VisitAsync(id, ct);
        Error = error;
        Response.StatusCode = status;
        return Page();
    }
}
