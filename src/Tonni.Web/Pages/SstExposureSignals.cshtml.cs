using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;
using Tonni.Modules;

namespace Tonni.Web.Pages;

[ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
public sealed class SstExposureSignalsModel(SstEsocialEvents events, SstAgenda agenda, SstInspections inspections) : RecordForm
{
    [BindProperty(SupportsGet = true, Name = "empregador")] public Guid? Employer { get; set; }
    [BindProperty(SupportsGet = true, Name = "estabelecimento")] public Guid? Site { get; set; }
    [BindProperty(SupportsGet = true, Name = "ghe")] public Guid? Group { get; set; }
    [BindProperty(SupportsGet = true, Name = "ambiente")] public string? Environment { get; set; }
    [BindProperty(SupportsGet = true, Name = "confirmados")] public bool IncludeConfirmed { get; set; }
    [BindProperty] public Guid Operation { get; set; }
    [BindProperty] public List<SstExposureSignalSelection> Items { get; set; } = [];
    [BindProperty] public int[] Selected { get; set; } = [];

    public string Root => Request.PathBase + SstEsocialEvents.ExposureSignalsPath;
    public int Index => Math.Clamp(PageNumber ?? 1, 1, 3000);
    public SstExposureSignalPage Listing { get; private set; } = new([], false);
    public IReadOnlyList<SstAgendaSite> Sites { get; private set; } = [];
    public IReadOnlyList<SstChoice> Groups { get; private set; } = [];

    public string Link(int page) => QueryHelpers.AddQueryString(Root, new Dictionary<string, string?>
    {
        ["empregador"] = Employer?.ToString("D"), ["estabelecimento"] = Site?.ToString("D"), ["ghe"] = Group?.ToString("D"),
        ["ambiente"] = Environment, ["confirmados"] = IncludeConfirmed ? "true" : null,
        ["p"] = page > 1 ? page.ToString(CultureInfo.InvariantCulture) : null
    });

    public string EventLink(SstExposureSignal row) => row.EventId is Guid id ? $"{Request.PathBase}/eventos-esocial/{id:D}"
        : QueryHelpers.AddQueryString($"{Request.PathBase}/eventos-esocial/novo", new Dictionary<string, string?>
        {
            ["tipo"] = SstEsocialSources.Exposure, ["origem"] = row.ReportId.ToString("D"), ["empregador"] = row.EmployerId.ToString("D"),
            ["ambiente"] = Environment
        });

    public string NewReportLink(SstExposureSignal row) =>
        QueryHelpers.AddQueryString($"{Request.PathBase}/laudos/novo", new Dictionary<string, string?>
        {
            ["tipo"] = SstTechnicalReports.Ppp, ["empregador"] = row.EmployerId.ToString("D"),
            ["estabelecimento"] = row.SiteId.ToString("D"), ["ghe"] = row.GroupId?.ToString("D"), ["trabalhador"] = row.WorkerId.ToString("D")
        });

    public async Task<IActionResult> OnGetAsync(CancellationToken ct)
    {
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os filtros da fila.");
        await LoadAsync(ct);
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        try
        {
            if (!ModelState.IsValid || Selected.Length == 0 || Selected.Distinct().Count() != Selected.Length
                || Items.Count > SstEsocialEvents.ExposureSignalPageSize || Selected.Any(index => index < 0 || index >= Items.Count))
                throw new Tonni.Application.InvalidData("Selecione os PPPs que devem entrar no lote.");
            var batch = new SstExposureSignalBatch(Operation, Environment, Selected.Select(index => Items[index]).ToArray());
            var result = await events.PrepareExposureSignalsAsync(batch, ct);
            var changed = result.Count(row => row.Changed);
            TempData["RegistroSalvo"] = changed == 0 ? "Os rascunhos da seleção já estão preparados."
                : $"{changed} rascunho(s) preparado(s). Confira na carteira de eventos.";
            return LocalRedirect(Link(1));
        }
        catch (Exception error) when (error is Tonni.Application.InvalidData or ConcurrentEdit)
        {
            Items = [];
            Selected = [];
            ModelState.Clear();
            await LoadAsync(ct);
            return FormError(error.Message, error is ConcurrentEdit ? 409 : 400);
        }
    }

    private async Task LoadAsync(CancellationToken ct)
    {
        Environment ??= IntegrationCatalog.Production;
        Listing = await events.ExposureSignalsAsync(new(Employer, Site, Group, Environment, IncludeConfirmed), Index, ct);
        Sites = await agenda.SitesAsync(false, ct);
        Groups = await inspections.GroupOptionsAsync(ct);
        Operation = Guid.NewGuid();
    }
}
