using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public abstract class SstRiskObservationPage : RecordForm
{
    [BindProperty(SupportsGet = true, Name = "estabelecimento")] public Guid? Site { get; set; }
    [BindProperty(SupportsGet = true, Name = "trabalhador")] public string? Worker { get; set; }
    [BindProperty(SupportsGet = true, Name = "risco")] public string? Risk { get; set; }
    [BindProperty(SupportsGet = true, Name = "tipo")] public string? Kind { get; set; }
    [BindProperty(SupportsGet = true, Name = "de")] public DateOnly? From { get; set; }
    [BindProperty(SupportsGet = true, Name = "ate")] public DateOnly? Through { get; set; }
    public const string None = "sem-vinculo";
    public int Index => Math.Clamp(PageNumber ?? 1, 1, 10000);
    public string BasePath => $"{Request.PathBase}{SstRiskObservations.Path}";
    public string Address(string suffix = "", int? page = null, string? handler = null, string? kind = null, string? risk = null, string? worker = null,
        SstRiskObservationPeriod? period = null) => QueryHelpers.AddQueryString(BasePath + suffix, new Dictionary<string, string?>
        {
            ["q"] = Search, ["estabelecimento"] = Site?.ToString("D"), ["trabalhador"] = worker ?? Worker, ["risco"] = risk ?? Risk,
            ["tipo"] = kind ?? Kind, ["de"] = (period?.From ?? From)?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            ["ate"] = (period?.Through ?? Through)?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            ["arquivados"] = Archived ? "true" : null, ["p"] = (page ?? Index) > 1 ? (page ?? Index).ToString(CultureInfo.InvariantCulture) : null,
            ["handler"] = handler
        });
    protected static Guid? FilterId(string? value) => value is null or "" or None ? null
        : Guid.TryParse(value, out var id) ? id : throw new Tonni.Application.InvalidData("Confira o risco e o trabalhador selecionados.");
}

public sealed class SstRiskObservationDirectoryModel(SstRiskObservations service, SstAgenda agenda, SstStructure structure)
    : SstRiskObservationPage
{
    public SstRiskObservationView? Detail { get; private set; }
    public SstRiskObservationResults? Results { get; private set; }
    public SstRiskObservationDashboard? Totals { get; private set; }
    public SstRiskObservationPeriod? Period { get; private set; }
    public IReadOnlyList<SstAgendaSite> Sites { get; private set; } = [];
    public IReadOnlyList<SstChoice> Workers { get; private set; } = [];
    public IReadOnlyList<SstChoice> Risks { get; private set; } = [];
    public bool Dashboard => Request.Path == SstRiskObservations.Path + "/painel";
    public bool MayReport => service.MayReport;
    public bool Administrator => service.Administrator;
    public bool MayEdit => Detail is { } row && service.MayEdit(row);
    public string FilterPath => Dashboard ? BasePath + "/painel" : BasePath;

    public string Recorte(string? kind = null, string? risk = null, string? worker = null) =>
        Address(page: 1, kind: kind, risk: risk, worker: worker, period: Period);

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        Response.Headers.CacheControl = "no-store";
        if (Dashboard) service.RequireReport();
        else service.Require();
        if (id.HasValue)
        {
            Detail = await service.ReadAsync(id.Value, ct);
            return Page();
        }
        await LoadOptionsAsync(ct);
        try
        {
            var filter = Filter();
            Period = SstRiskObservations.Period(filter.From, filter.Through);
            if (Dashboard) Totals = await service.DashboardAsync(filter, ct);
            else Results = await service.ListAsync(filter, Index, ct);
            return Page();
        }
        catch (Tonni.Application.InvalidData error) { return FormError(error.Message); }
    }

    public async Task<IActionResult> OnGetExportarAsync(CancellationToken ct)
    {
        Response.Headers.CacheControl = "no-store";
        service.RequireReport();
        try
        {
            var rows = await service.ExportAsync(Filter(), ct);
            return File(SstRiskObservationOutput.Csv(rows), SstRiskObservationOutput.ContentType, SstRiskObservationOutput.FileName);
        }
        catch (Tonni.Application.InvalidData error) { await LoadOptionsAsync(ct); return FormError(error.Message); }
    }

    public async Task<IActionResult> OnPostSituacaoAsync([FromRoute] Guid id, bool active, int version, CancellationToken ct)
    {
        service.Require();
        if (!service.Administrator) throw new AccessDenied();
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira a situação do informe.");
            await service.SetActiveAsync(id, active, version, ct);
            TempData["RegistroSalvo"] = active ? "Informe restaurado." : "Informe arquivado.";
            return LocalRedirect(Address($"/{id:D}"));
        }
        catch (Tonni.Application.InvalidData error) { Detail = await service.ReadAsync(id, ct); return FormError(error.Message); }
        catch (ConcurrentEdit error) { Detail = await service.ReadAsync(id, ct); return FormError(error.Message, 409); }
    }

    private SstRiskObservationFilter Filter()
    {
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os filtros dos informes.");
        return new(Search, Site, FilterId(Worker), FilterId(Risk), Kind, From, Through, Archived, Worker == None, Risk == None);
    }

    private async Task LoadOptionsAsync(CancellationToken ct)
    {
        Sites = await agenda.SitesAsync(false, ct);
        Workers = await structure.WorkerChoicesAsync(null, ct, activeOnly: false);
        Risks = await service.RiskChoicesAsync(false, null, ct);
    }
}
