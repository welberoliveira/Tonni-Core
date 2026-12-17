using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public abstract class SstAccidentPage(SstAccidents service) : RecordForm
{
    protected SstAccidents Accidents { get; } = service;
    [BindProperty(SupportsGet = true, Name = "pai")] public Guid? Parent { get; set; }
    [BindProperty(SupportsGet = true, Name = "empregador")] public Guid? Employer { get; set; }
    [BindProperty(SupportsGet = true, Name = "grupo")] public string? EmployerGroup { get; set; }
    protected IReadOnlyList<SstEmployerSiteOption> ScopeOptions { get; set; } = [];
    public SstEmployerScopeFields ScopeFields => new(EmployerGroup, Employer, Parent, ScopeOptions);
    [BindProperty(SupportsGet = true, Name = "situacao")] public string? State { get; set; }
    [BindProperty(SupportsGet = true, Name = "tipo")] public string? AccidentType { get; set; }
    [BindProperty(SupportsGet = true, Name = "de")] public DateOnly? From { get; set; }
    [BindProperty(SupportsGet = true, Name = "ate")] public DateOnly? To { get; set; }
    [BindProperty(SupportsGet = true, Name = "situacaoEsocial")] public string? EsocialStatus { get; set; }
    [BindProperty(SupportsGet = true, Name = "ambienteEsocial")] public string? EsocialEnvironment { get; set; }
    [BindProperty(SupportsGet = true, Name = "incluirArquivadas")] public bool IncludeArchived { get; set; }
    [BindProperty(SupportsGet = true, Name = "limite")] public int? PageSize { get; set; }
    public string? FirstDay => From?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    public string? LastDay => To?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    public int Index => Math.Clamp(PageNumber ?? 1, 1, 10000);
    public string Link(string suffix = "", int? page = null, string? handler = null, Guid? file = null) => QueryHelpers.AddQueryString(
        $"{Request.PathBase}/acidentes{suffix}", new Dictionary<string, string?>(ScopeQuery) { ["q"] = Search,
            ["situacao"] = State, ["tipo"] = AccidentType, ["arquivados"] = Archived ? "true" : null,
            ["situacaoEsocial"] = EsocialStatus, ["ambienteEsocial"] = EsocialEnvironment,
            ["incluirArquivadas"] = IncludeArchived ? "true" : null,
            ["limite"] = PageSize.HasValue ? SstEsocialEvents.NormalizePageSize(PageSize).ToString(CultureInfo.InvariantCulture) : null,
            ["p"] = (page ?? Index) > 1 ? (page ?? Index).ToString(CultureInfo.InvariantCulture) : null, ["handler"] = handler, ["arquivo"] = file?.ToString("D") });
    protected Dictionary<string, string?> ScopeQuery => new()
    {
        ["grupo"] = EmployerGroup, ["empregador"] = Employer?.ToString("D"), ["pai"] = Parent?.ToString("D"), ["de"] = FirstDay, ["ate"] = LastDay
    };
    public string DashboardLink => QueryHelpers.AddQueryString($"{Request.PathBase}/acidentes/painel", ScopeQuery);
}

public sealed class SstAccidentListModel(SstAccidents service) : SstAccidentPage(service)
{
    public IReadOnlyList<SstAccidentView> Rows { get; private set; } = [];
    public SstAccidentView? Detail { get; private set; }
    public SstAccidentDraftData? Draft { get; private set; }
    public bool HasNext { get; private set; }
    public int RowsPerPage => SstEsocialEvents.NormalizePageSize(PageSize);
    public bool Administrator => Accidents.Administrator;
    public bool MayReport => Accidents.CanReport;
    public bool MayPrepare => Accidents.CanPrepare;
    public bool MayEdit => Detail is { } view && Accidents.CanEdit(view.Record);
    public bool MayOpenAction => Detail is { } view && Accidents.CanOpenAction(view.Record);

    public async Task OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        Response.Headers.CacheControl = "no-store";
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os filtros da investigação.");
        if (id is Guid record) await LoadAsync(record, ct);
        else
        {
            ScopeOptions = await Accidents.SiteOptionsAsync(ct);
            var page = await Accidents.BrowseAsync(new(Search, Parent, State, Archived, From, To, EsocialStatus, EsocialEnvironment,
                IncludeArchived, PageSize, AccidentType, Employer, EmployerGroup), Index, ct);
            Rows = page.Rows;
            HasNext = page.HasNext;
        }
    }

    public async Task<IActionResult> OnGetArquivoAsync([FromRoute] Guid id, Guid arquivo, CancellationToken ct) => Download(await Accidents.EvidenceAsync(id, arquivo, ct));
    public async Task<IActionResult> OnGetRelatorioAsync([FromRoute] Guid id, CancellationToken ct) => Download(await Accidents.ReportAsync(id, ct));

    public async Task<IActionResult> OnPostRascunhoAsync([FromRoute] Guid id, CancellationToken ct)
    {
        try
        {
            await Accidents.DraftAsync(id, true, ct);
            TempData["RegistroSalvo"] = "Rascunho interno S-2210 preparado.";
            return LocalRedirect(Link($"/{id:D}") + "#rascunho-esocial");
        }
        catch (Tonni.Application.InvalidData error) { await LoadAsync(id, ct); return FormError(error.Message); }
    }

    public async Task<IActionResult> OnPostSituacaoAsync([FromRoute] Guid id, bool active, int version, CancellationToken ct)
    {
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira a situação e a versão do registro.");
            await Accidents.SetActiveAsync(id, version, active, ct);
            TempData["RegistroSalvo"] = active ? "Ocorrência restaurada." : "Ocorrência arquivada.";
            return LocalRedirect(Link($"/{id:D}"));
        }
        catch (Tonni.Application.InvalidData error) { await LoadAsync(id, ct); return FormError(error.Message); }
        catch (ConcurrentEdit error) { await LoadAsync(id, ct); return FormError(error.Message, 409); }
    }

    private FileContentResult Download(SstPreventionFile file) => File(file.Content, file.MediaType, file.Name);

    private async Task LoadAsync(Guid id, CancellationToken ct)
    {
        Detail = await Accidents.ReadAsync(id, ct);
        if (MayPrepare && Detail.Record.Status == SstAccidents.Closed) Draft = await Accidents.DraftAsync(id, false, ct);
    }
}
