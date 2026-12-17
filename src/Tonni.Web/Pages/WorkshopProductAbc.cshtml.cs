using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;
using Tonni.Modules;

namespace Tonni.Web.Pages;

public sealed class WorkshopProductAbcModel(WorkshopManagementReports reports, Access access) : PageModel
{
    public WorkshopAbcReport Report { get; private set; } = null!;
    public bool CanReadStock => access.Unit.Can(Permission.Operations);
    public string Root => Request.PathBase + WorkshopManagementReports.AbcPath;
    public string PageLink(int page) => QueryHelpers.AddQueryString(Root, new Dictionary<string, string?>
    {
        ["inicio"] = WorkshopReceivablePage.Iso(Report.From), ["fim"] = WorkshopReceivablePage.Iso(Report.To),
        ["q"] = Report.Search, ["classe"] = Report.Class, ["p"] = page.ToString(CultureInfo.InvariantCulture)
    });

    public async Task<IActionResult> OnGetAsync(DateOnly? inicio, DateOnly? fim, string? q, string? classe, int? p, string? formato,
        CancellationToken ct)
    {
        if (!ModelState.IsValid) throw new InvalidData("Confira os filtros da curva ABC.");
        var export = WorkshopManagementReportFiles.Export(formato);
        Report = await reports.AbcAsync(inicio, fim, q, classe, p ?? 1, export, ct);
        if (!export) return Page();
        return File(WorkshopManagementReportFiles.Abc(Report, formato!, access.Unit),
            WorkshopManagementReportFiles.ContentType(formato!), "curva-abc." + formato);
    }
}
