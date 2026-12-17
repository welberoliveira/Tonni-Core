using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public abstract class SstCertificatePageModel(SstCertificates service, SstAgenda agenda, SstInspections inspections) : RecordForm
{
    protected SstCertificates Service { get; } = service;
    [BindProperty(Name = "trabalhador", SupportsGet = true)] public Guid? Worker { get; set; }
    [BindProperty(Name = "atendimento", SupportsGet = true)] public Guid? Encounter { get; set; }
    [BindProperty(Name = "empregador", SupportsGet = true)] public Guid? Employer { get; set; }
    [BindProperty(Name = "grupo", SupportsGet = true)] public string? EmployerGroup { get; set; }
    [BindProperty(Name = "pai", SupportsGet = true)] public Guid? Site { get; set; }
    [BindProperty(Name = "ghe", SupportsGet = true)] public Guid? Group { get; set; }
    [BindProperty(Name = "tipo", SupportsGet = true)] public string? Kind { get; set; }
    [BindProperty(Name = "situacao", SupportsGet = true)] public string? State { get; set; }
    [BindProperty(Name = "de", SupportsGet = true)] public DateOnly? From { get; set; }
    [BindProperty(Name = "ate", SupportsGet = true)] public DateOnly? To { get; set; }
    [BindProperty(Name = "hoje", SupportsGet = true)] public bool Today { get; set; }
    public string BasePath => $"{Request.PathBase}/atestados";
    public int Index => Math.Clamp(PageNumber ?? 1, 1, 10000);
    public bool MayReport => Service.MayReport;
    public IReadOnlyList<SstAgendaSite> Sites { get; private set; } = [];
    public IReadOnlyList<SstChoice> Groups { get; private set; } = [];
    public SstCertificateFilter Filter => new(Worker, Encounter, Employer, Site, Group, Search, State, Kind, From, To, Today, EmployerGroup);

    protected async Task LoadFiltersAsync(CancellationToken ct)
    {
        Sites = await agenda.SitesAsync(false, ct);
        Groups = await inspections.GroupOptionsAsync(ct);
    }

    public string Link(string suffix = "", int? page = null, string? handler = null, Guid? file = null, SstCertificateFilter? filter = null,
        string? period = null, string? format = null)
    {
        var f = filter ?? Filter;
        return QueryHelpers.AddQueryString(BasePath + suffix, new Dictionary<string, string?> { ["q"] = f.Search,
            ["trabalhador"] = f.Worker?.ToString("D"), ["atendimento"] = f.Encounter?.ToString("D"), ["empregador"] = f.Employer?.ToString("D"),
            ["pai"] = f.Site?.ToString("D"), ["grupo"] = f.EmployerGroup, ["ghe"] = f.Group?.ToString("D"), ["tipo"] = f.Kind, ["situacao"] = f.Status,
            ["de"] = SstAgendaPage.Iso(f.From), ["ate"] = SstAgendaPage.Iso(f.To), ["hoje"] = f.Today ? "true" : null,
            ["p"] = (page ?? Index) > 1 ? (page ?? Index).ToString(CultureInfo.InvariantCulture) : null,
            ["handler"] = handler, ["arquivo"] = file?.ToString("D"), ["periodo"] = period, ["formato"] = format });
    }
}

public sealed class SstCertificateDirectoryModel(SstCertificates service, SstAgenda agenda, SstInspections inspections)
    : SstCertificatePageModel(service, agenda, inspections)
{
    public SstCertificatePage? Results { get; private set; }
    public SstCertificateDetail? Detail { get; private set; }
    public string? Reason { get; private set; }

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        Service.Require();
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os filtros dos atestados.");
        if (id.HasValue) Detail = await Service.ReadAsync(id.Value, ct);
        else
        {
            await LoadFiltersAsync(ct);
            Results = await Service.ListAsync(Filter, Index, ct);
        }
        return Page();
    }

    public async Task<IActionResult> OnPostSituacaoAsync([FromRoute] Guid id, int version, string? destino, string? motivo, CancellationToken ct)
    {
        Service.Require();
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira a situação do atestado.");
            await Service.ChangeAsync(id, new(version, destino, motivo), ct);
            TempData["RegistroSalvo"] = "Situação do atestado atualizada.";
            return LocalRedirect(Link($"/{id:D}"));
        }
        catch (Tonni.Application.InvalidData error)
        {
            Reason = motivo;
            Detail = await Service.ReadAsync(id, ct);
            return FormError(error.Message);
        }
        catch (ConcurrentEdit error)
        {
            Detail = await Service.ReadAsync(id, ct);
            return FormError(error.Message, 409);
        }
    }

    public async Task<IActionResult> OnGetArquivoAsync([FromRoute] Guid id, Guid arquivo, CancellationToken ct) =>
        AsFile(await Service.DownloadAsync(id, arquivo, ct));

    public async Task<IActionResult> OnGetPreviaAsync([FromRoute] Guid id, CancellationToken ct) => AsFile(await Service.PreviewAsync(id, ct));

    private IActionResult AsFile(SstPreventionFile file) => File(file.Content, file.MediaType, file.Name);
}
