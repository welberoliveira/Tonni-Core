using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class SstAbsenceDashboardModel(SstCertificates service, SstAgenda agenda, SstInspections inspections)
    : SstCertificatePageModel(service, agenda, inspections)
{
    [BindProperty(Name = "periodo", SupportsGet = true)] public string? Period { get; set; }
    public SstAbsenceDashboard Data { get; private set; } = null!;
    public bool MayManageWorkDays => Service.MayManageWorkDays;
    public string WorkSchedulesLink => QueryHelpers.AddQueryString($"{BasePath}/jornadas", "voltar", Link("/painel", period: Period));
    public SstCertificateFilter DetailFilter => Filter with { Status = SstCertificates.Registered, From = Data.From, To = Data.To, Today = false };
    public SstCertificateFilter TodayFilter => DetailFilter with { From = null, To = null, Today = true };
    public string RegisterLink => QueryHelpers.AddQueryString(Link("/novo", page: 1, period: Period), "painel", "true");
    public string EmployerReset => Link("/painel", page: 1, filter: Filter with { Employer = null, Site = null, Group = null, EmployerGroup = null }, period: Period);

    public async Task OnGetAsync(CancellationToken ct)
    {
        Service.Require();
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os filtros do painel de absenteísmo.");
        Period ??= From.HasValue || To.HasValue ? "datas" : "mes";
        Data = await Service.DashboardAsync(Filter, Period, false, ct);
        if (Period == "datas") { From = Data.From; To = Data.To; }
        await LoadFiltersAsync(ct);
    }

    public async Task<IActionResult> OnGetExportarAsync(string formato, CancellationToken ct)
    {
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os filtros do painel de absenteísmo.");
        var file = await SstCertificatesApi.AbsenceExport(Service, Filter, Period, formato, ct);
        return File(file.Content, file.MediaType, file.Name);
    }
}
