using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public abstract class PestVisitPageModel(PestVisits visits) : RecordForm
{
    protected PestVisits Visits { get; } = visits;
    [BindProperty(Name = "ordem", SupportsGet = true)] public Guid? Order { get; set; }
    [BindProperty(Name = "tecnico", SupportsGet = true)] public Guid? Technician { get; set; }
    [BindProperty(Name = "situacao", SupportsGet = true)] public string? State { get; set; }
    [BindProperty(Name = "data", SupportsGet = true)] public DateOnly? Date { get; set; }
    [BindProperty(Name = "modo", SupportsGet = true)] public string? ViewMode { get; set; }
    public bool Returns => Request.Path.StartsWithSegments("/retornos");
    public bool MayManage => Visits.MayManage;
    public string BasePath => $"{Request.PathBase}/{(Returns ? "retornos" : "visitas")}";
    public string Mode => ViewMode ?? (Returns || Order.HasValue ? "Lista" : "Semana");
    public DateOnly Anchor => Date ?? PestMonitoring.Today;
    public int Index => Math.Clamp(PageNumber ?? 1, 1, 10000);
    public static string? Iso(DateOnly? day) => day?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    public string Link(string suffix = "", string? handler = null, Guid? order = null, int? page = null, string? mode = null,
        DateOnly? day = null, Guid? previous = null) => QueryHelpers.AddQueryString(BasePath + suffix, new Dictionary<string, string?>
    {
        ["ordem"] = (order ?? Order)?.ToString("D"), ["tecnico"] = Technician?.ToString("D"), ["situacao"] = State, ["q"] = Search,
        ["data"] = Iso(day ?? Date), ["modo"] = mode ?? ViewMode, ["handler"] = handler,
        ["p"] = (page ?? PageNumber)?.ToString(CultureInfo.InvariantCulture), ["anterior"] = previous?.ToString("D")
    });
}

public sealed class PestVisitDirectoryModel(PestVisits visits, PestRouting routing, WorkshopReceivables receivables) : PestVisitPageModel(visits)
{
    public static IReadOnlyList<string> Modes { get; } = ["Dia", "Semana", "Mês", "Lista", "Por situação"];
    public PestVisitPage? Results { get; private set; }
    public PestVisitDetail? Detail { get; private set; }
    public PestVisitSource? Source { get; private set; }
    public IReadOnlyList<PestChoice> Technicians { get; private set; } = [];
    public DateOnly? First { get; private set; }
    public DateOnly? Last { get; private set; }
    public string? EnteredNote { get; private set; }
    public string? EnteredArea { get; private set; }
    public PestRoutePosition? Route { get; private set; }
    public PestVisitCharge? Charge { get; private set; }

    public async Task OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        Visits.Require();
        if (!ModelState.IsValid || !Modes.Contains(Mode) || Anchor.Year is < 2001 or > 2099)
            throw new Tonni.Application.InvalidData("Confira a data e os filtros da agenda.");
        if (id.HasValue)
        {
            await LoadAsync(id.Value, ct);
            return;
        }
        Technicians = await Visits.TechniciansAsync(ct);
        (DateOnly? Start, DateOnly? End) period = Mode switch
        {
            "Dia" => (Anchor, Anchor),
            "Semana" => Week(Anchor),
            "Mês" => (new DateOnly(Anchor.Year, Anchor.Month, 1), new DateOnly(Anchor.Year, Anchor.Month, DateTime.DaysInMonth(Anchor.Year, Anchor.Month))),
            _ => (null, null)
        };
        (First, Last) = period;
        Results = await Visits.ListAsync(new(Search, Order, Technician, State, First, Last, Returns), Index, ct);
    }

    public async Task<IActionResult> OnPostCancelarAsync([FromRoute] Guid id, int version, string? nota, CancellationToken ct) =>
        await ChangeAsync(id, version, nota, null, true, ct);
    public async Task<IActionResult> OnPostConcluirAsync([FromRoute] Guid id, int version, string? nota, string? area, CancellationToken ct) =>
        await ChangeAsync(id, version, nota, area, false, ct);

    public async Task<IActionResult> OnPostAreaAsync([FromRoute] Guid id, int version, string? area, CancellationToken ct)
    {
        EnteredArea = area;
        try
        {
            await Visits.SetTreatedAreaAsync(id, version, ReadArea(area), ct);
            TempData["RegistroSalvo"] = "Área tratada atualizada.";
            return LocalRedirect(Link($"/{id:D}"));
        }
        catch (ConcurrentEdit error) { await LoadAsync(id, ct); return FormError(error.Message, 409); }
        catch (Tonni.Application.InvalidData error) { await LoadAsync(id, ct); return FormError(error.Message); }
    }

    private async Task<IActionResult> ChangeAsync(Guid id, int version, string? note, string? area, bool cancel, CancellationToken ct)
    {
        EnteredNote = note;
        EnteredArea = area;
        try
        {
            await Visits.ChangeAsync(id, new(version, note, ReadArea(area)), cancel, ct);
            TempData["RegistroSalvo"] = cancel ? "Visita cancelada." : "Visita concluída.";
            return LocalRedirect(Link($"/{id:D}"));
        }
        catch (ConcurrentEdit error) { await LoadAsync(id, ct); return FormError(error.Message, 409); }
        catch (Tonni.Application.InvalidData error) { await LoadAsync(id, ct); return FormError(error.Message); }
    }

    private static decimal? ReadArea(string? text) => string.IsNullOrWhiteSpace(text) ? null : CommercialNumber.Parse(text, "Área tratada");

    private async Task LoadAsync(Guid id, CancellationToken ct)
    {
        Detail = await Visits.DetailAsync(id, ct);
        Route = await routing.ForVisitAsync(Detail.Item.Visit, ct);
        if (Detail.Item.Visit is { Completed: not null, Kind: PestVisits.Recurring } recurring)
            Charge = await receivables.PestVisitChargeAsync(recurring.Id, ct);
        if (MayManage && Detail.Item.Visit.Completed.HasValue)
            Source = await Visits.SourceAsync(Detail.Item.Visit.OrderId, ct);
    }

    private static (DateOnly, DateOnly) Week(DateOnly anchor)
    {
        var first = anchor.AddDays(-(((int)anchor.DayOfWeek + 6) % 7));
        return (first, first.AddDays(6));
    }
}
