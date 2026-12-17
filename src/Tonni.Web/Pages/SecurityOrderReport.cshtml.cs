using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class SecurityOrderReportModel(SecurityOrderReports reports, SecurityAnalytics analytics, Access access) : PageModel
{
    private const int PageSize = 25;
    public SecurityOrderFilter Filter { get; private set; } = null!;
    public SecurityOrderReport Report { get; private set; } = null!;
    public IReadOnlyList<AllowedUnit> Branches { get; private set; } = [];
    public IReadOnlyList<SecurityOption> Technicians { get; private set; } = [];
    public int CurrentPage { get; private set; }
    public int PageCount => Math.Max(1, (Report.Rows.Count + PageSize - 1) / PageSize);
    public IEnumerable<SecurityOrderReportRow> Rows => Report.Rows.Skip((CurrentPage - 1) * PageSize).Take(PageSize);
    public bool IsCurrentBranch => Filter.Branch == access.BranchId;
    public bool CanOpenOrders => IsCurrentBranch && access.Unit.Can(Tonni.Modules.Permission.Operations);

    public string PageAddress(int page) => QueryHelpers.AddQueryString($"{Request.PathBase}/relatorios/ordens", new Dictionary<string, string?>
    {
        ["filial"] = Filter.Branch.ToString("D"), ["inicio"] = Filter.From.ToString("yyyy-MM-dd"), ["fim"] = Filter.To.ToString("yyyy-MM-dd"),
        ["data"] = Filter.DateBasis, ["situacao"] = Filter.Status, ["tipo"] = Filter.Kind, ["tecnico"] = Filter.Technician?.ToString("D"),
        ["p"] = page.ToString(System.Globalization.CultureInfo.InvariantCulture)
    });

    public async Task<IActionResult> OnGetAsync(Guid? filial, DateOnly? inicio, DateOnly? fim, string? data, string? situacao,
        string? tipo, Guid? tecnico, string? formato, int? p, CancellationToken ct)
    {
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os filtros do relatório.");
        Branches = analytics.ReportBranches();
        Filter = reports.Filters(filial, inicio, fim, data, situacao, tipo, tecnico);
        var format = SecurityOrderReportOutput.Format(formato);
        Report = await reports.ReadAsync(Filter, format is not null, ct);
        if (format is not null)
        {
            var file = SecurityOrderReportOutput.File(Report, Filter, format);
            return File(file.Content, file.Type, file.Name);
        }
        CurrentPage = Math.Clamp(p ?? 1, 1, PageCount);
        Technicians = await reports.TechniciansAsync(Filter.Branch, ct);
        return Page();
    }
}
