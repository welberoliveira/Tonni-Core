using Microsoft.AspNetCore.Mvc;
using Tonni.Application;
using Tonni.Modules;

namespace Tonni.Web.Pages;

public sealed class SstPpeSheetModel(SstPpe ppe, SstPpeSheets service, SstAgenda agenda) : RecordForm
{
    [BindProperty(SupportsGet = true, Name = "pai")] public Guid? Site { get; set; }
    [BindProperty(SupportsGet = true, Name = "projeto")] public Guid? Project { get; set; }
    [BindProperty(SupportsGet = true, Name = "outrosProjetos")] public bool OtherProjects { get; set; }
    [BindProperty(SupportsGet = true, Name = "trabalhador")] public Guid[] WorkerIds { get; set; } = [];
    [BindProperty(SupportsGet = true, Name = "todos")] public bool All { get; set; }
    [BindProperty(SupportsGet = true, Name = "inativos")] public bool? LegacyInactive { get; set; }
    [BindProperty(SupportsGet = true, Name = "estabelecimentosInativos")] public bool? InactiveEmployersAndSites { get; set; }
    [BindProperty(SupportsGet = true, Name = "trabalhadoresInativos")] public bool? InactiveWorkers { get; set; }
    public SstPpeInactivity Inactivity => new((InactiveEmployersAndSites ?? LegacyInactive) == true, (InactiveWorkers ?? LegacyInactive) == true);
    [BindProperty(SupportsGet = true, Name = "retroativas")] public bool IncludeHistorical { get; set; }
    [BindProperty(SupportsGet = true, Name = "protocolos")] public bool IncludeProtocols { get; set; }
    [BindProperty(SupportsGet = true, Name = "material")] public string? Material { get; set; }
    [BindProperty(SupportsGet = true, Name = "de")] public DateOnly? From { get; set; }
    [BindProperty(SupportsGet = true, Name = "ate")] public DateOnly? To { get; set; }
    public IReadOnlyList<SstChoice> Workers { get; private set; } = [];
    public IReadOnlyList<SstChoice> Sites { get; private set; } = [];
    public IReadOnlyList<SstChoice> Projects { get; private set; } = [];
    public IReadOnlyList<SstPpeDelivery>? Rows { get; private set; }
    public IReadOnlyList<SstPpeHistoricalSheet> Historical { get; private set; } = [];
    public IReadOnlyList<SstPpeSigningProtocol> Protocols { get; private set; } = [];
    public string BasePath => $"{Request.PathBase}/epis";
    public bool ShowHistorical => IncludeHistorical && (Project is null || OtherProjects) && Material is null or "" or SstPpe.AllMaterials;
    private SstPpeSheet Scope => new(Site, WorkerIds, All, Inactivity, From, To, Material, Project, OtherProjects);

    public async Task<IActionResult> OnGetAsync(string? acao, CancellationToken ct)
    {
        ppe.RequireReport();
        From ??= SstPpe.Today.AddMonths(-1);
        To ??= SstPpe.Today;
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os trabalhadores e as datas.");
            _ = SstPpe.MaterialIsPpe(Material);
            if (acao == "pdf")
            {
                var data = await service.PdfAsync(Scope, IncludeHistorical, ct, IncludeProtocols);
                return File(data.Content, data.MediaType, data.Name);
            }
            if (acao == "previa")
            {
                var preview = await service.PreviewAsync(Scope, IncludeHistorical, ct, IncludeProtocols);
                Rows = preview.Deliveries;
                Historical = preview.Historical;
                Protocols = preview.Protocols;
            }
            await LoadAsync(ct);
            return Page();
        }
        catch (Tonni.Application.InvalidData error) { await LoadAsync(ct, true); return FormError(error.Message); }
    }

    private async Task LoadAsync(CancellationToken ct, bool fallback = false)
    {
        Projects = await ppe.ProjectChoicesAsync(true, Inactivity.EmployersAndSites, ct);
        Workers = await service.WorkersAsync(Inactivity, ShowHistorical, ct, fallback ? null : Project, fallback ? null : Site);
        Sites = (await agenda.SitesAsync(!Inactivity.EmployersAndSites, ct)).Select(site => new SstChoice(site.Id, $"{site.Employer} · {site.Establishment}")).ToArray();
    }
}
