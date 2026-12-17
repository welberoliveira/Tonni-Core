using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;
using Tonni.Modules;

namespace Tonni.Web.Pages;

public abstract class SstAgendaPage(SstAgenda service) : RecordForm
{
    protected SstAgenda Agenda { get; } = service;
    [BindProperty(SupportsGet = true, Name = "pai")] public Guid? Site { get; set; }
    [BindProperty(SupportsGet = true, Name = "empregador")] public Guid? Employer { get; set; }
    [BindProperty(SupportsGet = true, Name = "ghe")] public Guid? Group { get; set; }
    [BindProperty(SupportsGet = true, Name = "responsavel")] public Guid? Responsible { get; set; }
    [BindProperty(SupportsGet = true, Name = "tipo")] public string? Kind { get; set; }
    [BindProperty(SupportsGet = true, Name = "situacao")] public string? State { get; set; }
    [BindProperty(SupportsGet = true, Name = "de")] public DateOnly? From { get; set; }
    [BindProperty(SupportsGet = true, Name = "ate")] public DateOnly? To { get; set; }
    [BindProperty(SupportsGet = true, Name = "data")] public DateOnly? Anchor { get; set; }
    [BindProperty(SupportsGet = true, Name = "modo")] public string? Mode { get; set; }
    [BindProperty(SupportsGet = true, Name = "minha")] public bool Mine { get; set; }
    [BindProperty(SupportsGet = true, Name = "de-obrigacoes")] public bool FromObligations { get; set; }
    [BindProperty(SupportsGet = true, Name = "por-pagina")] public int? PerPage { get; set; }
    public int Index => Math.Clamp(PageNumber ?? 1, 1, 10000);
    public static string? Iso(DateOnly? day) => day?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    public static string Display(DateOnly? day) => day?.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture) ?? "—";
    public static string Code(SstAgendaActivity row) => RecordCode.Format(row.Number, SstAgenda.Prefix);
    public string BasePath => $"{Request.PathBase}/agenda";
    public string OriginScreen => FromObligations ? "/obrigacoes" : "";
    protected SstAgendaFilter Filter => new(Site, Employer, Group, Responsible, Kind, Search, From, To, State, Mine);
    public string Link(string suffix = "", int? page = null, string? handler = null, string? mode = null, DateOnly? day = null,
        string? state = null, bool? mine = null, bool allEmployers = false) =>
        QueryHelpers.AddQueryString(BasePath + suffix, new Dictionary<string, string?>
        {
            ["pai"] = allEmployers ? null : Site?.ToString("D"), ["empregador"] = allEmployers ? null : Employer?.ToString("D"),
            ["ghe"] = allEmployers ? null : Group?.ToString("D"),
            ["responsavel"] = (mine ?? Mine) ? null : Responsible?.ToString("D"), ["tipo"] = Kind, ["situacao"] = state ?? State, ["q"] = Search,
            ["de"] = Iso(From), ["ate"] = Iso(To), ["data"] = Iso(day ?? Anchor), ["modo"] = mode ?? Mode, ["minha"] = (mine ?? Mine) ? "true" : null,
            ["de-obrigacoes"] = FromObligations ? "true" : null,
            ["por-pagina"] = PerPage?.ToString(CultureInfo.InvariantCulture),
            ["p"] = (page ?? Index) > 1 ? (page ?? Index).ToString(CultureInfo.InvariantCulture) : null, ["handler"] = handler
        });
    public string Source(SstAgendaItem row) => row.Source switch
    {
        SstAgenda.Manual => Link($"/{row.Id:D}"),
        SstAgenda.RiskReview => $"{Request.PathBase}/pgr/{row.Id:D}",
        SstAgenda.ReviewOccurrence when row.RelatedProgram is Guid program => $"{Request.PathBase}/pgr/{program:D}#ocorrencias-pgr",
        SstAgenda.PcmsoAnnual => $"{Request.PathBase}/pcmso/{row.Id:D}/relatorio-anual",
        SstAgenda.EsocialDeadlineSource when row.EsocialPreparation is { } preparation => EsocialSource(preparation, row.Site),
        _ => $"{Request.PathBase}/{row.Source}/{row.Id:D}"
    };

    private string EsocialSource(EsocialPreparationLink link, Guid site)
    {
        var root = $"{Request.PathBase}/eventos-esocial";
        if (link.EventId is Guid current) return root + $"/{current:D}";
        if (!link.MayPrepare) return $"{Request.PathBase}/acidentes/{link.SourceId:D}";
        return QueryHelpers.AddQueryString(root + (link.Kind == SstEsocialSources.Exposure ? "/sinalizacoes" : "/novo"),
            new Dictionary<string, string?>
            {
                ["tipo"] = link.Kind == SstEsocialSources.Exposure ? null : link.Kind,
                ["empregador"] = link.Employer.ToString("D"),
                ["origem"] = link.Kind == SstEsocialSources.Exposure ? null : link.SourceId.ToString("D"),
                ["estabelecimento"] = link.Kind == SstEsocialSources.Exposure ? site.ToString("D") : null,
                ["ambiente"] = IntegrationCatalog.Production
            });
    }
}

[ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
public sealed class SstAgendaDirectoryModel(SstAgenda service, SstInspections inspections, SstPrevention prevention) : SstAgendaPage(service)
{
    public bool Obligations { get; private set; }
    public string Screen => Obligations ? "/obrigacoes" : "";
    public bool Calendar => !Obligations && Mode != "lista";
    public string Title => Obligations ? (Mine ? "Minha jornada" : "Obrigações e vencimentos") : "Agenda de SST";
    public IReadOnlyList<SstAgendaSite> Sites { get; private set; } = [];
    public IReadOnlyList<SstChoice> Groups { get; private set; } = [];
    public IReadOnlyList<SstChoice> People { get; private set; } = [];
    public IReadOnlyList<SstAgendaItem> Rows { get; private set; } = [];
    public SstAgendaDetail? Detail { get; private set; }
    public bool HasNext { get; private set; }
    public SstObligationPage? ObligationPage { get; private set; }
    public DateTimeOffset? CheckedAt { get; private set; }
    public DateOnly CalendarStart { get; private set; }
    public DateOnly CalendarEnd { get; private set; }
    public string? Reason { get; private set; }
    public bool MayEdit => Detail is { } entry && Agenda.MayEdit(entry.Record);
    public bool MayReopen => Detail is { } entry && Agenda.Administrator && entry.Record.Status != SstAgenda.Planned;
    public bool MayMark(SstAgendaItem row) => Agenda.MayManageObligation(row);

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, [FromRoute] string? tela, CancellationToken ct)
    {
        Agenda.Require();
        Obligations = !string.IsNullOrWhiteSpace(tela);
        FromObligations |= Obligations;
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os filtros da agenda.");
        if (id.HasValue) Detail = await Agenda.ReadAsync(id.Value, ct);
        else await LoadAsync(ct);
        return Page();
    }

    public async Task<IActionResult> OnPostSituacaoAsync([FromRoute] Guid id, int version, string? status, string? reason, CancellationToken ct)
    {
        Reason = reason;
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira a situação e o motivo.");
            await Agenda.ChangeAsync(id, new(version, status, reason), ct);
            TempData["RegistroSalvo"] = status == SstAgenda.Planned ? "Atividade reaberta." : "Atividade encerrada.";
            return LocalRedirect(Link($"/{id:D}"));
        }
        catch (Tonni.Application.InvalidData error) { Detail = await Agenda.ReadAsync(id, ct); return FormError(error.Message); }
        catch (ConcurrentEdit error) { Detail = await Agenda.ReadAsync(id, ct); return FormError(error.Message, 409); }
    }

    public async Task<IActionResult> OnPostObrigacaoAsync(SstObligationChange input, CancellationToken ct)
    {
        Obligations = true;
        FromObligations = true;
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira a obrigação e o motivo.");
            await Agenda.DismissAsync(input, ct);
            TempData["RegistroSalvo"] = input.Ignore ? "Obrigação ignorada para este prazo." : "Obrigação reativada.";
            return LocalRedirect(Link(Screen));
        }
        catch (Tonni.Application.InvalidData error) { await LoadAsync(ct); return FormError(error.Message); }
        catch (ConcurrentEdit error) { await LoadAsync(ct); return FormError(error.Message, 409); }
    }

    public string? Adjacent(int step)
    {
        var day = Anchor ?? SstAgenda.Today;
        try
        {
            var next = Mode == "mes" ? day.AddMonths(step) : day.AddDays(Mode == "semana" ? 7 * step : step);
            return next.Year >= 1000 ? Link(page: 1, day: next) : null;
        }
        catch (ArgumentOutOfRangeException) { return null; }
    }

    private async Task LoadAsync(CancellationToken ct)
    {
        Agenda.Require();
        Sites = await Agenda.SitesAsync(false, ct);
        Groups = await inspections.GroupOptionsAsync(ct);
        People = await prevention.AssigneesAsync(ct);
        if (Obligations)
        {
            State ??= "abertas";
            ObligationPage = await Agenda.ObligationsAsync(Filter, Index, PerPage ?? SstAgenda.PageSize, ct);
            Rows = ObligationPage.Rows;
            HasNext = ObligationPage.HasNext;
            CheckedAt = DateTimeOffset.UtcNow;
            return;
        }
        Mode ??= "mes";
        if (Mode is not ("mes" or "semana" or "dia" or "lista")) throw new Tonni.Application.InvalidData("Selecione mês, semana, dia ou lista.");
        if (Mode == "lista")
        {
            var page = await Agenda.ListAsync(Filter, false, Index, ct);
            Rows = page.Rows;
            HasNext = page.HasNext;
            return;
        }
        Anchor ??= SstAgenda.Today;
        if (Anchor.Value.Year < 1000) throw new Tonni.Application.InvalidData("Informe uma data válida a partir do ano 1000.");
        var anchor = Anchor.Value;
        var first = Mode switch
        {
            "mes" => new DateOnly(anchor.Year, anchor.Month, 1),
            "semana" => DateOnly.FromDayNumber(Math.Max(new DateOnly(1000, 1, 1).DayNumber, anchor.DayNumber - (((int)anchor.DayOfWeek + 6) % 7))),
            _ => anchor
        };
        var last = Mode switch
        {
            "mes" => new DateOnly(anchor.Year, anchor.Month, DateTime.DaysInMonth(anchor.Year, anchor.Month)),
            "semana" => DateOnly.FromDayNumber(Math.Min(DateOnly.MaxValue.DayNumber, first.DayNumber + 6)),
            _ => anchor
        };
        CalendarStart = first;
        CalendarEnd = last;
        Rows = await Agenda.CalendarAsync(Filter with { From = first, To = last }, ct);
    }
}
