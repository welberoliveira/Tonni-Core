using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed record SstCompanyBreakdown(string Title, string Unit, IReadOnlyList<SstAbsenceMetric> Rows);

public sealed class SstCompanyDashboardModel(SstCompanyDashboard service, SstFapRecords fap, SstExposureRecords exposure) : RecordForm
{
    [BindProperty(Name = "grupo", SupportsGet = true)] public string? EmployerGroup { get; set; }
    [BindProperty(Name = "empregador", SupportsGet = true)] public Guid? Employer { get; set; }
    [BindProperty(Name = "pai", SupportsGet = true)] public Guid? Establishment { get; set; }
    [BindProperty(Name = "periodo", SupportsGet = true)] public string? Period { get; set; }
    [BindProperty(Name = "de", SupportsGet = true)] public DateOnly? From { get; set; }
    [BindProperty(Name = "ate", SupportsGet = true)] public DateOnly? Through { get; set; }
    public SstEmployerScopeFields ScopeFields { get; private set; } = new(null, null, null, []);
    public SstCompanyDashboardData? Data { get; private set; }
    public int Index => Math.Clamp(PageNumber ?? 1, 1, 10000);
    public string BasePath => Request.PathBase + SstCompanyDashboard.Path;
    public bool MayRegisterFap => fap.MayManage;
    public bool MayRegisterExposure => exposure.MayManage;

    public string ExposureLink(Guid? id = null) => QueryHelpers.AddQueryString(Request.PathBase + SstExposureRecords.Path
        + (id.HasValue ? $"/{id:D}" : "/novo"), new Dictionary<string, string?>
        {
            ["pai"] = id.HasValue ? null : Data?.AccidentRates.Selected?.Establishment.ToString("D"),
            ["de"] = id.HasValue ? null : SstAgendaPage.Iso(Data?.From), ["ate"] = id.HasValue ? null : SstAgendaPage.Iso(Data?.Through),
            ["voltar"] = PanelLink(Index)
        });

    public string FapLink(string suffix = "", int? year = null) => QueryHelpers.AddQueryString(Request.PathBase + SstFapRecords.Path + suffix,
        new Dictionary<string, string?>
        {
            ["pai"] = Establishment?.ToString("D"), ["ano"] = year?.ToString(CultureInfo.InvariantCulture), ["voltar"] = PanelLink(Index)
        });

    public async Task<IActionResult> OnGetAsync(CancellationToken ct)
    {
        Response.Headers.CacheControl = "no-store";
        service.Require();
        var sites = await service.SitesAsync(ct);
        ScopeFields = new(EmployerGroup, Employer, Establishment, sites);
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os filtros e as datas do painel.");
            Data = await service.ReadAsync(new(EmployerGroup, Employer, Establishment, Period, From, Through, Index), ct);
            Period = Data.Period;
            if (Period == "datas") { From = Data.From; Through = Data.Through; }
            return Page();
        }
        catch (Tonni.Application.InvalidData error) { return FormError(error.Message); }
    }

    public string PanelLink(int page = 1, bool reset = false) => QueryHelpers.AddQueryString(BasePath, new Dictionary<string, string?>
    {
        ["grupo"] = reset ? null : EmployerGroup, ["empregador"] = reset ? null : Employer?.ToString("D"),
        ["pai"] = reset ? null : Establishment?.ToString("D"), ["periodo"] = Period, ["de"] = SstAgendaPage.Iso(From),
        ["ate"] = SstAgendaPage.Iso(Through), ["p"] = page > 1 ? page.ToString(CultureInfo.InvariantCulture) : null
    });

    public string SourceLink(string route, bool today = false) => QueryHelpers.AddQueryString(Request.PathBase + route,
        new Dictionary<string, string?>
        {
            ["grupo"] = EmployerGroup, ["empregador"] = Employer?.ToString("D"), ["pai"] = Establishment?.ToString("D"),
            ["de"] = today ? null : SstAgendaPage.Iso(Data?.From), ["ate"] = today ? null : SstAgendaPage.Iso(Data?.Through),
            ["periodo"] = route == "/atestados/painel" ? "datas" : null,
            ["hoje"] = today ? "true" : null, ["situacao"] = today ? SstCertificates.Registered : null,
            ["voltar"] = route == SstInssBenefits.Path ? PanelLink(Index) : null
        });
}
