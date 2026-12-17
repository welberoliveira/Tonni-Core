using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public abstract class SstArchivePageModel : RecordForm
{
    [BindProperty(SupportsGet = true, Name = "empregador")] public Guid? Employer { get; set; }
    [BindProperty(SupportsGet = true, Name = "estabelecimento")] public Guid? Site { get; set; }
    [BindProperty(SupportsGet = true, Name = "trabalhador")] public Guid? Worker { get; set; }
    [BindProperty(SupportsGet = true, Name = "cipa")] public Guid? Cipa { get; set; }
    [BindProperty(SupportsGet = true, Name = "terceiro")] public Guid? ThirdParty { get; set; }
    [BindProperty(SupportsGet = true, Name = "categoria")] public string? Category { get; set; }
    [BindProperty(SupportsGet = true, Name = "situacao")] public string? Status { get; set; }
    [BindProperty(SupportsGet = true, Name = "vigente")] public DateOnly? ValidOn { get; set; }
    [BindProperty(SupportsGet = true, Name = "vinculo")] public string? DocumentScope { get; set; }
    public int Index => Math.Clamp(PageNumber ?? 1, 1, 10000);
    public string BasePath => $"{Request.PathBase}/arquivo-digital";

    public string Link(string suffix = "", int? page = null, string? handler = null) =>
        Address(BasePath + suffix, Status, DocumentScope, page ?? Index, handler);

    protected string Address(string path, string? status, string? scope, int? page, string? handler = null) =>
        QueryHelpers.AddQueryString(path, new Dictionary<string, string?>
    {
        ["q"] = Search, ["empregador"] = Employer?.ToString("D"), ["estabelecimento"] = Site?.ToString("D"),
        ["trabalhador"] = Worker?.ToString("D"), ["cipa"] = Cipa?.ToString("D"), ["categoria"] = Category, ["situacao"] = status, ["vinculo"] = scope,
        ["terceiro"] = ThirdParty?.ToString("D"),
        ["vigente"] = ValidOn?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        ["p"] = page is > 1 ? page.Value.ToString(CultureInfo.InvariantCulture) : null, ["handler"] = handler
    });
}

public sealed class SstArchiveDirectoryModel(SstArchive archive, SstRelationships relationships, SstAgenda agenda,
    SstStructure structure, Access access) : SstArchivePageModel
{
    public IReadOnlyList<SstEmployerChoice> Employers { get; private set; } = [];
    public IReadOnlyList<SstAgendaSite> Sites { get; private set; } = [];
    public IReadOnlyList<SstChoice> Workers { get; private set; } = [];
    public IReadOnlyList<SstArchiveCipaChoice> Cipas { get; private set; } = [];
    public IReadOnlyList<SstChoice> ThirdParties { get; private set; } = [];
    public IReadOnlyList<string> Categories => archive.Categories;
    public bool Templates => access.CanManageCompany;
    public bool ManageRules => archive.CanManageRules;
    public string? ReviewReason { get; private set; }
    public SstArchiveDetail? Detail { get; private set; }
    public SstArchivePage? Results { get; private set; }
    public SstArchiveSummary? Summary { get; private set; }
    public string DashboardPath => BasePath + "/painel";
    public bool Dashboard => Request.Path == "/arquivo-digital/painel";
    public string? SelectedStatus => Dashboard && string.IsNullOrEmpty(Status) ? SstArchive.All : Status;
    public string DashboardLink => Address(DashboardPath, Status, DocumentScope, null);
    public string NewLink => Address(BasePath + "/novo", SelectedStatus, DocumentScope, Index);

    public string Documents(string? scope = null, string? status = null) =>
        Address(BasePath, status ?? SelectedStatus, scope ?? DocumentScope, null);

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        Response.Headers.CacheControl = "no-store";
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os filtros do arquivo digital.");
        archive.Require();
        if (id.HasValue) Detail = await archive.DetailAsync(id.Value, ct);
        else
        {
            Employers = await relationships.EmployersAsync(false, ct);
            Sites = await agenda.SitesAsync(false, ct);
            Workers = await structure.WorkerChoicesAsync(null, ct, activeOnly: false);
            Cipas = await archive.CipaChoicesAsync(false, ct);
            ThirdParties = await structure.ThirdPartyOptionsAsync(null, true, ct);
            var filter = new SstArchiveFilter(Search, Employer, Site, Worker, Category, SelectedStatus, ValidOn, DocumentScope, Cipa, ThirdParty);
            if (Dashboard) Summary = await archive.DashboardAsync(filter, ct);
            else Results = await archive.ListAsync(filter, Index, ct);
        }
        return Page();
    }

    public async Task<IActionResult> OnGetArquivoAsync([FromRoute] Guid id, [FromQuery] int revisao, [FromQuery] bool previa, CancellationToken ct)
    {
        Response.Headers.CacheControl = "no-store";
        if (!ModelState.IsValid || revisao < 1) throw new Tonni.Application.InvalidData("Selecione a revisão do arquivo.");
        var file = await archive.FileAsync(id, revisao, previa, ct);
        return previa ? File(file.Bytes, SstArchiveApi.PreviewType(Response, file)) : File(file.Bytes, file.MediaType, file.Name);
    }

    public async Task<IActionResult> OnPostSituacaoAsync([FromRoute] Guid id, int version, bool active, CancellationToken ct)
    {
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira a situação do documento.");
            await archive.SetActiveAsync(id, version, active, ct);
            TempData["RegistroSalvo"] = active ? "Documento restaurado." : "Documento arquivado.";
            return LocalRedirect(Link($"/{id:D}"));
        }
        catch (Tonni.Application.InvalidData error) { Detail = await archive.DetailAsync(id, ct); return FormError(error.Message); }
        catch (ConcurrentEdit error) { Detail = await archive.DetailAsync(id, ct); return FormError(error.Message, 409); }
    }

    public async Task<IActionResult> OnPostRevisarAsync([FromRoute] Guid id, int version, bool? approved, string? reason, CancellationToken ct)
    {
        ReviewReason = reason;
        try
        {
            if (!ModelState.IsValid || !approved.HasValue) throw new Tonni.Application.InvalidData("Selecione a decisão sobre a revisão.");
            await archive.ReviewRevisionAsync(id, new(version, approved.Value, reason), ct);
            TempData["RegistroSalvo"] = approved.Value ? "Revisão aprovada." : "Revisão devolvida para correção.";
            return LocalRedirect(Link($"/{id:D}"));
        }
        catch (Tonni.Application.InvalidData error) { Detail = await archive.DetailAsync(id, ct); return FormError(error.Message); }
        catch (ConcurrentEdit error) { Detail = await archive.DetailAsync(id, ct); return FormError(error.Message, 409); }
    }
}
