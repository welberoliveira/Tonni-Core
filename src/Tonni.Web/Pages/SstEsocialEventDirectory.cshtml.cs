using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using System.Text;
using Tonni.Application;
using Tonni.Modules;

namespace Tonni.Web.Pages;

public sealed class SstEsocialEventDirectoryModel(SstEsocialEvents service, Access access) : RecordForm
{
    [BindProperty(SupportsGet = true, Name = "tipo")] public string? Kind { get; set; }
    [BindProperty(SupportsGet = true, Name = "empregador")] public Guid? Employer { get; set; }
    [BindProperty(SupportsGet = true, Name = "ambiente")] public string? Environment { get; set; }
    [BindProperty(SupportsGet = true, Name = "situacao")] public string? Status { get; set; }
    [BindProperty(SupportsGet = true, Name = "estabelecimento")] public string? Establishment { get; set; }
    [BindProperty(SupportsGet = true, Name = "trabalhador")] public string? Worker { get; set; }
    [BindProperty(SupportsGet = true, Name = "medico")] public string? Professional { get; set; }
    [BindProperty(SupportsGet = true, Name = "exame")] public string? ExamKind { get; set; }
    [BindProperty(SupportsGet = true, Name = "ghe")] public string? Group { get; set; }
    [BindProperty(SupportsGet = true, Name = "grupo")] public string? EmployerGroup { get; set; }
    [BindProperty(SupportsGet = true, Name = "de")] public DateOnly? From { get; set; }
    [BindProperty(SupportsGet = true, Name = "ate")] public DateOnly? Through { get; set; }
    [BindProperty(SupportsGet = true, Name = "inativos")] public bool IncludeInactive { get; set; }
    [BindProperty(SupportsGet = true, Name = "limite")] public int? PageSize { get; set; }
    [BindProperty(SupportsGet = true, Name = "volta")] public string? ReturnTo { get; set; }
    public bool Returns => Request.Path.StartsWithSegments("/retornos");
    public string BasePath => $"{Request.PathBase}/{(Returns ? "retornos" : "eventos-esocial")}";
    public string EventsPath => $"{Request.PathBase}/eventos-esocial";
    public string ReturnsPath => $"{Request.PathBase}/retornos";
    public string? DashboardReturn => LocalReturn(ReturnTo, SstEsocialEvents.DashboardPath);
    public bool MayConfigure => access.Unit.Administrator;
    public bool MayExportExposure => access.Unit.Can(Permission.Reports);
    public bool Medical => !Returns && Kind == SstEsocialSources.Medical;
    public bool Exposure => !Returns && Kind == SstEsocialSources.Exposure;
    public bool MayDispatch => MayExportExposure && (Exposure && Rows.Any(CanSelect) ||
        Medical && (string.IsNullOrEmpty(Environment) || Environment == IntegrationCatalog.Testing));
    public int DispatchLimit => Medical ? SstEsocialEvents.MedicalDispatchLimit : SstEsocialEvents.ExposureDispatchLimit;
    public EsocialEventDetail? Detail { get; private set; }
    public EsocialEventPreview? Preview { get; private set; }
    public string? Reason { get; private set; }
    public IReadOnlyList<EsocialEventRow> Rows { get; private set; } = [];
    public IReadOnlyList<EsocialEmployer> Employers { get; private set; } = [];
    public IEnumerable<string> EmployerGroups => Employers.Select(item => item.Group).OfType<string>()
        .Where(group => !string.IsNullOrWhiteSpace(group)).Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.CurrentCultureIgnoreCase);
    public bool HasNext { get; private set; }
    public int PageIndex => Math.Clamp(PageNumber ?? 1, 1, 3000);
    public int RowsPerPage => SstEsocialEvents.NormalizePageSize(PageSize);
    private EsocialEventFilter Filter => new(Search, Kind, Employer, Environment, Status, Establishment, Worker, Professional,
        ExamKind, Group, From, Through, IncludeInactive, PageSize, EmployerGroup);

    public static bool CanSelect(EsocialEventRow row) => row.Environment == IntegrationCatalog.Testing
        && row.Status is SstEsocialEvents.Validated or SstEsocialEvents.Pending;

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        Response.Headers.CacheControl = "no-store";
        if (id is Guid current) Detail = await service.DetailAsync(current, ct);
        else
        {
            Employers = await service.EmployersAsync(ct);
            try
            {
                if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os filtros informados.");
                (Rows, HasNext) = await service.ListAsync(Filter, PageIndex, Returns, ct);
            }
            catch (Tonni.Application.InvalidData error) { return FormError(error.Message); }
        }
        return Page();
    }

    public async Task<IActionResult> OnGetPlanilhaAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        if (id.HasValue || !Exposure) return NotFound();
        service.Require();
        access.Require(Permission.Reports);
        Response.Headers.CacheControl = "no-store";
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os filtros informados.");
            var rows = await service.ExportExposureAsync(Filter, ct);
            return File(SstExposureSpreadsheet.Write(rows), SpreadsheetExport.ContentType, "eventos-s-2240.xlsx");
        }
        catch (Tonni.Application.InvalidData error)
        {
            Employers = await service.EmployersAsync(ct);
            return FormError(error.Message);
        }
    }

    public Task<IActionResult> OnPostPreviaXmlAsync([FromRoute] Guid id, int version, IFormFile? arquivo, CancellationToken ct) => ValidateAsync(id, version, arquivo, false, ct);
    public Task<IActionResult> OnPostValidarXmlAsync([FromRoute] Guid id, int version, IFormFile? arquivo, CancellationToken ct) => ValidateAsync(id, version, arquivo, true, ct);
    public Task<IActionResult> OnPostAssinarAsync([FromRoute] Guid id, EsocialEventAction input, IFormFile? arquivo, CancellationToken ct) => MutateAsync(id, async () =>
    {
        service.Require();
        await service.QueueSignatureAsync(id, input, await ReadXmlAsync(arquivo, ct), ct);
        return Notice(id, "Assinatura enfileirada. Confira o resultado no histórico da revisão.");
    }, ct);
    public Task<IActionResult> OnPostEnviarAsync([FromRoute] Guid id, EsocialEventAction input, CancellationToken ct) => MutateAsync(id, async () =>
    {
        await service.SendAsync(id, input, ct);
        return Notice(id, "Envio enfileirado para produção restrita.", true);
    }, ct);
    public Task<IActionResult> OnPostConsultarAsync([FromRoute] Guid id, EsocialEventAction input, CancellationToken ct) => MutateAsync(id, async () =>
    {
        await service.QueryAsync(id, input, ct);
        return Notice(id, "Consulta do protocolo enfileirada.", true);
    }, ct);
    public Task<IActionResult> OnPostPreviaRevisaoAsync([FromRoute] Guid id, EsocialEventAction input, CancellationToken ct) => MutateAsync(id, async () =>
    {
        Reason = input.Reason;
        Preview = await service.CorrectAsync(id, input, false, ct);
        Detail = await service.DetailAsync(id, ct);
        return Page();
    }, ct);
    public Task<IActionResult> OnPostRevisarAsync([FromRoute] Guid id, EsocialEventAction input, CancellationToken ct) => MutateAsync(id, async () =>
    {
        await service.CorrectAsync(id, input, true, ct);
        return Notice(id, "Nova revisão em rascunho criada.");
    }, ct);

    public string Address(int page, Guid? id = null)
    {
        var query = QueryString.Empty;
        if (!string.IsNullOrWhiteSpace(Search)) query = query.Add("q", Search);
        if (!string.IsNullOrWhiteSpace(Kind)) query = query.Add("tipo", Kind);
        if (Employer.HasValue) query = query.Add("empregador", Employer.Value.ToString("D"));
        if (!string.IsNullOrWhiteSpace(Environment)) query = query.Add("ambiente", Environment);
        if (!string.IsNullOrWhiteSpace(Status)) query = query.Add("situacao", Status);
        if (Medical || Exposure)
        {
            if (!string.IsNullOrWhiteSpace(Establishment)) query = query.Add("estabelecimento", Establishment);
            if (!string.IsNullOrWhiteSpace(Worker)) query = query.Add("trabalhador", Worker);
            if (Medical && !string.IsNullOrWhiteSpace(Professional)) query = query.Add("medico", Professional);
            if (Medical && !string.IsNullOrWhiteSpace(ExamKind)) query = query.Add("exame", ExamKind);
            if (Medical && !string.IsNullOrWhiteSpace(EmployerGroup)) query = query.Add("grupo", EmployerGroup);
            if (Exposure && !string.IsNullOrWhiteSpace(Group)) query = query.Add("ghe", Group);
            if (Exposure && IncludeInactive) query = query.Add("inativos", "true");
            if (From.HasValue) query = query.Add("de", From.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
            if (Through.HasValue) query = query.Add("ate", Through.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
            if (PageSize.HasValue) query = query.Add("limite", RowsPerPage.ToString(CultureInfo.InvariantCulture));
        }
        var path = id.HasValue ? $"{BasePath}/{id:D}" : BasePath;
        return path + query.Add("p", page.ToString(CultureInfo.InvariantCulture));
    }

    private Task<IActionResult> ValidateAsync(Guid id, int version, IFormFile? file, bool save, CancellationToken ct) => MutateAsync(id, async () =>
    {
        service.Require();
        Preview = await service.ValidateXmlAsync(id, version, await ReadXmlAsync(file, ct), save, ct);
        if (save) return Notice(id, "XML assinado validado localmente.");
        Detail = await service.DetailAsync(id, ct);
        return Page();
    }, ct);

    private static async Task<string> ReadXmlAsync(IFormFile? file, CancellationToken ct)
    {
        if (file is null || file.Length is < 1 or > 500_000) throw new Tonni.Application.InvalidData("Selecione um XML de até 500 kB.");
        try
        {
            using var reader = new StreamReader(file.OpenReadStream(), new UTF8Encoding(false, true), detectEncodingFromByteOrderMarks: false);
            return (await reader.ReadToEndAsync(ct)).TrimStart('\uFEFF');
        }
        catch (DecoderFallbackException) { throw new Tonni.Application.InvalidData("Envie o XML com codificação UTF-8."); }
    }

    private async Task<IActionResult> MutateAsync(Guid id, Func<Task<IActionResult>> action, CancellationToken ct)
    {
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os campos da operação.");
            return await action();
        }
        catch (Exception error) when (error is Tonni.Application.InvalidData or ConcurrentEdit or ExternalUnavailable)
        {
            Detail = await service.DetailAsync(id, ct);
            return FormError(error.Message, error is ConcurrentEdit ? 409 : error is ExternalUnavailable ? 503 : 400);
        }
    }

    private IActionResult Notice(Guid id, string message, bool returns = false)
    {
        TempData["RegistroSalvo"] = message;
        return LocalRedirect(DetailAddress(id, returns));
    }

    public string DetailAddress(Guid id, bool returns, string? handler = null) =>
        QueryHelpers.AddQueryString($"{(returns ? ReturnsPath : EventsPath)}/{id:D}",
            new Dictionary<string, string?> { ["volta"] = DashboardReturn, ["handler"] = handler });
}
