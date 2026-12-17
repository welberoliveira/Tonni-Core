using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class WaterOperationalReportModel(WaterOperationalReports reports) : PageModel
{
    public WaterReportDefinition ReportType { get; private set; } = null!;
    public WaterReportResult? Report { get; private set; }
    public WaterReportFilter Filter { get; private set; } = new(null, null, null);
    public bool Print { get; private set; }
    public string? Error { get; private set; }

    public string Address(string? format = null, int? page = null) =>
        QueryHelpers.AddQueryString($"{Request.PathBase}{WaterOperationalReports.Path}/{ReportType.Key}", new Dictionary<string, string?>
        {
            ["inicio"] = Filter.Start?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            ["fim"] = Filter.End?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            ["q"] = string.IsNullOrEmpty(Filter.Search) ? null : Filter.Search,
            ["p"] = page?.ToString(CultureInfo.InvariantCulture),
            ["formato"] = format
        });

    public async Task<IActionResult> OnGetAsync([FromRoute] string tipo, DateOnly? inicio, DateOnly? fim,
        string? q, int? p, string? formato, CancellationToken ct)
    {
        ReportType = reports.Require(tipo);
        Filter = new(inicio, fim, q, p ?? 1);
        Response.Headers.CacheControl = "private, no-store";
        try
        {
            if (!ModelState.IsValid || formato is not (null or "pdf" or "imprimir")) throw new InvalidData("Confira os filtros e o formato deste relatório.");
            Report = await reports.ReadAsync(tipo, Filter, formato is not null, ct);
            Filter = Report.Filter;
            if (formato == "pdf")
                return File(await reports.PdfAsync(Report, ct), "application/pdf", $"agua-e-gas-{tipo}.pdf");
            Print = formato == "imprimir";
        }
        catch (InvalidData error)
        {
            Error = error.Message;
            Response.StatusCode = StatusCodes.Status400BadRequest;
        }
        return Page();
    }
}
