using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class WorkshopIncomeStatementModel(WorkshopManagementReports reports, Access access) : PageModel
{
    public WorkshopDreReport Report { get; private set; } = null!;
    public string Root => Request.PathBase + WorkshopManagementReports.DrePath;
    public bool IsMonthly => Report.Mode == WorkshopManagementReports.Monthly;

    public async Task<IActionResult> OnGetAsync(string? modo, int? ano, DateOnly? inicio, DateOnly? fim, string? formato,
        CancellationToken ct)
    {
        if (!ModelState.IsValid) throw new InvalidData("Confira os filtros do DRE.");
        var export = WorkshopManagementReportFiles.Export(formato);
        Report = await reports.DreAsync(modo, ano, inicio, fim, export, ct);
        if (!export) return Page();
        return File(WorkshopManagementReportFiles.Dre(Report, formato!, access.Unit),
            WorkshopManagementReportFiles.ContentType(formato!), "dre-extintores." + formato);
    }
}
