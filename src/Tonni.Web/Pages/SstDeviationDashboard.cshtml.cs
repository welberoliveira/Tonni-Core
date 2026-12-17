using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class SstDeviationDashboardModel(SstDeviationReports reports, SstDeviationConfiguration configuration,
    SstAgenda agenda, SstRelationships relationships, Access access) : RecordForm
{
    [BindProperty(SupportsGet = true, Name = "de")] public DateOnly? From { get; set; }
    [BindProperty(SupportsGet = true, Name = "ate")] public DateOnly? Through { get; set; }
    [BindProperty(SupportsGet = true, Name = "estabelecimento")] public Guid? Site { get; set; }
    [BindProperty(SupportsGet = true, Name = "estabelecimentoPrincipal")] public Guid? PrincipalSite { get; set; }
    [BindProperty(SupportsGet = true, Name = "auditor")] public Guid? Auditor { get; set; }
    [BindProperty(SupportsGet = true, Name = "lider")] public Guid? Leader { get; set; }
    [BindProperty(SupportsGet = true, Name = "rota")] public string? Route { get; set; }
    [BindProperty(SupportsGet = true, Name = "vinculo")] public string? Employment { get; set; }
    [BindProperty(SupportsGet = true, Name = "terceira")] public Guid? Contractor { get; set; }
    [BindProperty(SupportsGet = true, Name = "categoria")] public string? Category { get; set; }
    [BindProperty(SupportsGet = true, Name = "categoriaExata")] public bool ExactCategory { get; set; }

    public SstDeviationReport? Report { get; private set; }
    public SstDeviationReportOptions Options { get; private set; } = new([], [], []);
    public IReadOnlyList<SstChoice> Sites { get; private set; } = [];
    public IReadOnlyList<SstEmployerChoice> Contractors { get; private set; } = [];
    public IReadOnlyList<SstDeviationCategoryRow> Categories { get; private set; } = [];
    public bool MayManage => SstDeviationConfiguration.MayManage(access.Unit);
    public int Index => Math.Clamp(PageNumber ?? 1, 1, 10000);
    public string BasePath => $"{Request.PathBase}{SstDeviationConfiguration.Path}";
    private static string? Day(DateOnly? value) => value?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    public string Address(int? page = null, string? section = null, string? category = null) =>
        QueryHelpers.AddQueryString(BasePath, new Dictionary<string, string?>
        {
            ["de"] = Day(Report?.From ?? From), ["ate"] = Day(Report?.Through ?? Through), ["estabelecimento"] = Site?.ToString("D"),
            ["estabelecimentoPrincipal"] = PrincipalSite?.ToString("D"),
            ["auditor"] = Auditor?.ToString("D"), ["lider"] = Leader?.ToString("D"), ["rota"] = Route, ["vinculo"] = Employment,
            ["terceira"] = Contractor?.ToString("D"), ["categoria"] = category ?? Category,
            ["categoriaExata"] = category is not null and not "sem-categoria" || category is null && ExactCategory ? "true" : null,
            ["handler"] = section is null ? null : "Exportar",
            ["secao"] = section, ["p"] = page is > 1 ? page.Value.ToString(CultureInfo.InvariantCulture) : null
        });

    public async Task<IActionResult> OnGetAsync(CancellationToken ct)
    {
        reports.Require();
        Response.Headers.CacheControl = "no-store";
        await LoadAsync(ct);
        try { Report = await reports.ReadAsync(Filter(), Index, ct); return Page(); }
        catch (Tonni.Application.InvalidData error) { return FormError(error.Message); }
    }

    public async Task<IActionResult> OnGetExportarAsync(string? secao, CancellationToken ct)
    {
        reports.Require();
        Response.Headers.CacheControl = "no-store";
        try
        {
            var csv = await reports.ExportAsync(Filter(), secao ?? "tudo", ct);
            return File(csv.Content, csv.MediaType, csv.Name);
        }
        catch (Tonni.Application.InvalidData error) { await LoadAsync(ct); return FormError(error.Message); }
    }

    private SstDeviationFilter Filter()
    {
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os filtros do Controle de desvios.");
        Guid? categoryId = null;
        if (Category is { Length: > 0 } selected && selected != "sem-categoria")
            categoryId = Guid.TryParse(selected, out var id) ? id : throw new Tonni.Application.InvalidData("Selecione uma categoria válida.");
        return new(From, Through, Site, Auditor, Leader, Route, Employment, Contractor, categoryId, Category == "sem-categoria", ExactCategory, PrincipalSite);
    }

    private async Task LoadAsync(CancellationToken ct)
    {
        Options = await reports.OptionsAsync(ct);
        Sites = (await agenda.SitesAsync(false, ct)).Select(row => new SstChoice(row.Id, $"{row.Employer} · {row.Establishment}")).ToArray();
        Contractors = await relationships.EmployersAsync(false, ct);
        Categories = await configuration.CategoryOptionsAsync(null, ct, includeArchived: true);
    }
}
