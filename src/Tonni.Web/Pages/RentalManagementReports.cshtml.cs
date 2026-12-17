using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class RentalManagementReportsModel(RentalManagementReports reports, Access access) : PageModel
{
    public RentalManagementReport Data { get; private set; } = null!;
    public IReadOnlyList<RentalReportTab> Tabs { get; private set; } = [];
    public IReadOnlyList<string> Favorites { get; private set; } = [];
    public IReadOnlyList<RentalOption> Equipment { get; private set; } = [];
    public RentalReportFilterOptions FilterOptions { get; private set; } = new([], [], []);
    public string Root => Request.PathBase + RentalManagementReports.Path;
    public Guid Company => access.CompanyId;
    public Guid Branch => access.BranchId;
    public bool MaySchedule => RentalManagementReports.UsesPeriod(Data.Filter.View)
        && access.RentalModuleEnabled(RentalModules.ReportSchedules) && RentalReportSchedules.MayManage(access.Unit);
    public string ScheduleLink => ScheduleAddress(Request, Data.Filter.View, Data.Filter.Equipment, Data.Filter.Status, Data.Filter.Selection);

    public static string ScheduleAddress(HttpRequest request, string view, Guid? equipment = null, string? bookingStatus = null,
        RentalReportSelection? filters = null) => QueryHelpers.AddQueryString($"{request.PathBase}{RentalReportSchedules.Path}/novo", new Dictionary<string, string?>
    {
        ["visao"] = view, ["equipamento"] = equipment?.ToString("D"), ["situacao"] = bookingStatus ?? filters?.TitleStatus,
        ["qRelatorio"] = filters?.Search, ["tipo"] = filters?.Movement, ["categoria"] = filters?.Category,
        ["conta"] = filters?.CashAccount?.ToString("D"), ["cliente"] = filters?.Client?.ToString("D"), ["classe"] = filters?.CustomerClass
    });

    public async Task<IActionResult> OnGetAsync(string? visao, DateOnly? inicio, DateOnly? fim, Guid? equipamento, string? situacao,
        int? pagina, string? formato, string? q, string? tipo, string? categoria, Guid? conta, Guid? cliente, int? horizonte, string? classe,
        CancellationToken ct)
    {
        if (!ModelState.IsValid || formato is not (null or "" or "csv" or "pdf"))
            throw new InvalidData("Confira os filtros e o formato do relatório.");
        Data = await reports.ReadAsync(visao, inicio, fim, equipamento, situacao, pagina, formato is "csv" or "pdf", ct,
            selection: new(q, tipo, categoria, conta, cliente, situacao, horizonte, classe));
        if (formato == "csv") return File(RentalManagementReportOutput.Csv(Data), "text/csv; charset=utf-8", $"locacao-{Data.Filter.View}.csv");
        if (formato == "pdf") return File(RentalManagementReportOutput.Pdf(Data), "application/pdf", $"locacao-{Data.Filter.View}.pdf");
        Tabs = reports.Tabs();
        Favorites = await reports.FavoritesAsync(ct);
        if (Data.Filter.View == RentalManagementReports.Equipment) Equipment = await reports.EquipmentAsync(ct);
        if (Data.Filter.View is RentalManagementReports.CashJournal or RentalManagementReports.Receivables or RentalManagementReports.DetailedRevenue)
            FilterOptions = await reports.FilterOptionsAsync(ct);
        return Page();
    }

    public string Link(string? view = null, int? page = null, DateOnly? from = null, DateOnly? to = null)
    {
        var filter = Data.Filter;
        var key = view ?? filter.View;
        var filters = key == filter.View ? filter.Selection : null;
        var carryDates = RentalManagementReports.UsesPeriod(key) && RentalManagementReports.UsesPeriod(filter.View)
            && (key != RentalManagementReports.WeeklyReport || key == filter.View);
        return QueryHelpers.AddQueryString(Root, new Dictionary<string, string?>
        {
            ["visao"] = key,
            ["inicio"] = carryDates ? Iso(from ?? filter.From) : null,
            ["fim"] = carryDates ? Iso(to ?? filter.To) : null,
            ["equipamento"] = key == RentalManagementReports.Equipment ? filter.Equipment?.ToString("D") : null,
            ["situacao"] = key == RentalManagementReports.Booked ? filter.Status : filters?.TitleStatus,
            ["q"] = filters?.Search, ["tipo"] = filters?.Movement, ["categoria"] = filters?.Category,
            ["conta"] = filters?.CashAccount?.ToString("D"), ["cliente"] = filters?.Client?.ToString("D"),
            ["horizonte"] = filters?.ForecastDays?.ToString(CultureInfo.InvariantCulture),
            ["classe"] = filters?.CustomerClass,
            ["pagina"] = page?.ToString(CultureInfo.InvariantCulture)
        });
    }

    public string? PeriodLink(int delta)
    {
        if (!RentalManagementReports.UsesPeriod(Data.Filter.View)) return null;
        var day = Data.Filter.From;
        if (Data.Filter.View == RentalManagementReports.WeeklyReport)
        {
            var monday = RentalManagementReports.WeekStart(day).AddDays(delta * 7);
            return monday.Year is < 1000 or > 9998 ? null : Link(from: monday, to: monday.AddDays(6));
        }
        var month = new DateOnly(day.Year, day.Month, 1).AddMonths(delta);
        return month.Year is < 1000 or > 9998 ? null : Link(from: month, to: month.AddMonths(1).AddDays(-1));
    }

    public static string Iso(DateOnly date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
}
