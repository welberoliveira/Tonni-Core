using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public abstract class SstPreventionPage(SstPrevention service) : RecordForm
{
    protected SstPrevention Prevention { get; } = service;
    [BindProperty(SupportsGet = true, Name = "ghe")] public Guid? Group { get; set; }
    [BindProperty(SupportsGet = true, Name = "origem")] public Guid? Source { get; set; }
    [BindProperty(SupportsGet = true, Name = "filtro")] public string? Filter { get; set; }
    [BindProperty(SupportsGet = true, Name = "estabelecimento")] public Guid? Site { get; set; }
    [BindProperty(SupportsGet = true, Name = "grupo")] public string? EmployerGroup { get; set; }
    [BindProperty(SupportsGet = true, Name = "empregador")] public Guid? Employer { get; set; }
    [BindProperty(SupportsGet = true, Name = "ambienteExterno")] public Guid? ExternalEnvironment { get; set; }
    [BindProperty(SupportsGet = true, Name = "cbo")] public string? Cbo { get; set; }
    [BindProperty(SupportsGet = true, Name = "monitoramento")] public string? MonitoringFilter { get; set; }
    [BindProperty(SupportsGet = true, Name = "prioridade")] public byte? PriorityFilter { get; set; }
    [BindProperty(SupportsGet = true, Name = "situacao")] public string? InventoryStatusFilter { get; set; }
    public string InventoryStatus => InventoryStatusFilter ?? (Archived ? SstPrevention.ArchivedRiskStatus : SstPrevention.ActiveRiskStatus);
    public bool BrowsingArchive => IsRisk ? InventoryStatus == SstPrevention.ArchivedRiskStatus : Archived;
    public string Resource { get; private set; } = "";
    public bool IsRisk => Resource == SstPrevention.Risks;
    public bool IsAction => Resource == SstPrevention.Actions;
    public bool MayMaintain => Resource != SstPrevention.Programs || Prevention.IsAdministrator;
    public bool MayArchive => Prevention.IsAdministrator;
    public bool MayExport => Prevention.MayExport;
    public string Title => IsRisk ? "Matriz e inventário de riscos" : IsAction ? "Planos de ação" : "Programa de Gerenciamento de Riscos";
    public string NewLabel => IsRisk ? "Registrar avaliação" : IsAction ? "Abrir ação" : "Cadastrar PGR";
    public string EditLabel => IsRisk ? "Editar avaliação" : IsAction ? "Editar ação" : "Editar PGR";
    public int Index => Math.Clamp(PageNumber ?? 1, 1, 10000);

    protected void SetResource(string resource)
    {
        Prevention.Require(resource);
        Resource = resource;
    }

    public string Link(string suffix = "", int? page = null, string? handler = null, Guid? file = null) =>
        QueryHelpers.AddQueryString($"{Request.PathBase}/{Resource}{suffix}", new Dictionary<string, string?>
        {
            ["q"] = Search, ["ghe"] = Group?.ToString("D"), ["origem"] = Source?.ToString("D"), ["filtro"] = Filter,
            ["estabelecimento"] = Site?.ToString("D"), ["ambienteExterno"] = ExternalEnvironment?.ToString("D"),
            ["arquivados"] = Archived ? "true" : null, ["p"] = (page ?? Index) > 1 ? (page ?? Index).ToString(CultureInfo.InvariantCulture) : null,
            ["cbo"] = IsRisk ? Cbo : null, ["monitoramento"] = IsRisk ? MonitoringFilter : null,
            ["prioridade"] = IsRisk ? PriorityFilter?.ToString(CultureInfo.InvariantCulture) : null,
            ["situacao"] = IsRisk ? InventoryStatusFilter : null, ["grupo"] = IsRisk ? EmployerGroup : null,
            ["empregador"] = IsRisk ? Employer?.ToString("D") : null,
            ["handler"] = handler, ["arquivo"] = file?.ToString("D")
        });
}

public sealed class SstPreventionDirectoryModel(SstPrevention service) : SstPreventionPage(service)
{
    public IReadOnlyList<SstPreventionRow> Rows { get; private set; } = [];
    public IReadOnlyList<SstChoice> Groups { get; private set; } = [];
    public SstProgramScopeChoices? ProgramScopes { get; private set; }
    public SstRiskInventoryChoices? InventoryScopes { get; private set; }
    public SstPreventionRow? Detail { get; private set; }
    public SstProgramPreview? Preview { get; private set; }
    public IReadOnlyList<SstEvidenceRow> Evidence { get; private set; } = [];
    public IReadOnlyList<SstRevisionRow> Revisions { get; private set; } = [];
    public IReadOnlyList<SstPgrReviewRow> ReviewOccurrences { get; private set; } = [];
    public bool MayReviewOccurrences => Resource == SstPrevention.Programs && Prevention.MayReviewOccurrences;
    [BindProperty] public SstPgrReviewInput? ReviewInput { get; set; }
    public IReadOnlyList<SstPreventionRow>? Matrix { get; private set; }
    public IReadOnlyList<SstRiskMatrixPanel> MatrixPanels { get; private set; } = [];
    public Guid Operation { get; } = Guid.NewGuid();

    public async Task<IActionResult> OnGetAsync([FromRoute] string recurso, [FromRoute] Guid? id, CancellationToken ct)
    {
        SetResource(recurso);
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os filtros informados.");
        if (id is Guid record) await LoadAsync(record, ct);
        else
        {
            if (IsRisk) InventoryScopes = await Prevention.RiskInventoryChoicesAsync(ct);
            Groups = InventoryScopes?.Groups ?? await Prevention.SourcesAsync(SstPrevention.Risks, Group, ct);
            if (recurso == SstPrevention.Programs) ProgramScopes = await Prevention.ProgramScopeChoicesAsync(Site, Group, ExternalEnvironment, ct);
            Rows = await Prevention.ListAsync(recurso, Search, Group, Source, Filter, Archived, Index, ct,
                Site, ExternalEnvironment, Cbo, MonitoringFilter, PriorityFilter, InventoryStatusFilter, EmployerGroup, Employer);
        }
        return Page();
    }

    public async Task<IActionResult> OnGetMatrizAsync([FromRoute] string recurso, [FromRoute] Guid? id, CancellationToken ct)
    {
        SetResource(recurso);
        if (!IsRisk || id.HasValue) throw new MissingRecord();
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os filtros informados.");
        Matrix = await Prevention.MatrixAsync(new(Search, Group, Source, Filter, Archived, Cbo, MonitoringFilter, PriorityFilter, InventoryStatusFilter,
            EmployerGroup, Employer, Site), ct);
        MatrixPanels = await Prevention.RiskMatrixPanelsAsync(Matrix, ct);
        return Page();
    }

    public async Task<IActionResult> OnGetPreviaAsync([FromRoute] string recurso, [FromRoute] Guid id, bool pdf, bool word, CancellationToken ct)
    {
        SetResource(recurso);
        if (recurso != SstPrevention.Programs) throw new MissingRecord();
        var source = await Prevention.PreviewAsync(id, ct);
        if (word) return Download(SstPrevention.PreviewWord(source));
        if (pdf) return Download(SstPrevention.PreviewPdf(source));
        Preview = source;
        Detail = source.Program;
        return Page();
    }

    public async Task<IActionResult> OnGetRelatorioAsync([FromRoute] string recurso, [FromRoute] Guid? id, CancellationToken ct)
    {
        SetResource(recurso);
        if (!IsAction || id.HasValue) throw new MissingRecord();
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os filtros informados.");
        return Download(await Prevention.ActionReportAsync(Search, Group, Source, Filter, Archived, ct));
    }

    public async Task<IActionResult> OnGetArquivoAsync([FromRoute] string recurso, [FromRoute] Guid id, Guid arquivo, bool word, CancellationToken ct)
    {
        SetResource(recurso);
        return Download(recurso switch
        {
            SstPrevention.Actions => await Prevention.EvidenceFileAsync(id, arquivo, ct),
            SstPrevention.Programs => await Prevention.IssuedFileAsync(id, arquivo, word, ct),
            _ => throw new MissingRecord()
        });
    }

    public async Task<IActionResult> OnPostSituacaoAsync([FromRoute] string recurso, [FromRoute] Guid id, int version, bool active, CancellationToken ct)
    {
        SetResource(recurso);
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira a situação e a versão do registro.");
            await Prevention.SetActiveAsync(recurso, id, version, active, ct);
            TempData["RegistroSalvo"] = active ? "Registro restaurado." : "Registro arquivado.";
            return LocalRedirect(Link($"/{id:D}"));
        }
        catch (Tonni.Application.InvalidData error) { await LoadAsync(id, ct); return FormError(error.Message); }
        catch (ConcurrentEdit error) { await LoadAsync(id, ct); return FormError(error.Message, 409); }
    }

    public async Task<IActionResult> OnPostEmitirAsync([FromRoute] string recurso, [FromRoute] Guid id, Guid operation, string fingerprint, bool confirmReviews, CancellationToken ct)
    {
        SetResource(recurso);
        if (recurso != SstPrevention.Programs) throw new MissingRecord();
        try
        {
            await Prevention.IssueAsync(id, operation, fingerprint, ct, confirmReviews);
            TempData["RegistroSalvo"] = "Revisão emitida. Consulte os arquivos no histórico do PGR.";
            return LocalRedirect(Link($"/{id:D}"));
        }
        catch (Tonni.Application.InvalidData error) { await LoadAsync(id, ct); return FormError(error.Message); }
        catch (ConcurrentEdit error) { await LoadAsync(id, ct); return FormError(error.Message, 409); }
    }

    public async Task<IActionResult> OnPostOcorrenciaAsync([FromRoute] string recurso, [FromRoute] Guid id, CancellationToken ct)
    {
        SetResource(recurso);
        if (recurso != SstPrevention.Programs) throw new MissingRecord();
        try
        {
            if (!ModelState.IsValid || ReviewInput is null) throw new Tonni.Application.InvalidData("Confira os dados da ocorrência.");
            await Prevention.RegisterReviewAsync(id, ReviewInput, ct);
            TempData["RegistroSalvo"] = "Ocorrência registrada no PGR e na agenda de obrigações.";
            return LocalRedirect(Link($"/{id:D}") + "#ocorrencias-pgr");
        }
        catch (Tonni.Application.InvalidData error) { await LoadAsync(id, ct); return FormError(error.Message); }
        catch (ConcurrentEdit error) { await LoadAsync(id, ct); return FormError(error.Message, 409); }
    }

    public async Task<IActionResult> OnPostCancelarOcorrenciaAsync([FromRoute] string recurso, [FromRoute] Guid id,
        Guid occurrence, string? cancellationReason, CancellationToken ct)
    {
        SetResource(recurso);
        if (recurso != SstPrevention.Programs) throw new MissingRecord();
        try
        {
            await Prevention.CancelReviewAsync(id, occurrence, cancellationReason, ct);
            TempData["RegistroSalvo"] = "Ocorrência cancelada com justificativa.";
            return LocalRedirect(Link($"/{id:D}") + "#ocorrencias-pgr");
        }
        catch (Tonni.Application.InvalidData error) { await LoadAsync(id, ct); return FormError(error.Message); }
        catch (ConcurrentEdit error) { await LoadAsync(id, ct); return FormError(error.Message, 409); }
    }

    private async Task LoadAsync(Guid id, CancellationToken ct)
    {
        Detail = await Prevention.ReadAsync(Resource, id, ct);
        if (IsAction) Evidence = await Prevention.EvidenceAsync(id, ct);
        if (Resource == SstPrevention.Programs && MayExport) Revisions = await Prevention.RevisionsAsync(id, ct);
        if (MayReviewOccurrences) ReviewOccurrences = await Prevention.ReviewOccurrencesAsync(id, ct);
    }

    private FileContentResult Download(SstPreventionFile report) => File(report.Content, report.MediaType, report.Name);
}
