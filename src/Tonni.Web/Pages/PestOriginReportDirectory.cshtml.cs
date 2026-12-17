using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class PestOriginReportDirectoryModel(PestReports reports) : PageModel
{
    public PestOriginReport Data { get; private set; } = null!;
    public string Root => Request.PathBase + PestReports.OriginPath;
    public bool Preview { get; private set; }

    public async Task<IActionResult> OnGetAsync(DateOnly? inicio, DateOnly? fim, bool todos, string? origem, string? q,
        int? p, string? formato, CancellationToken ct)
    {
        if (!ModelState.IsValid || formato is not (null or "" or "previa" or "csv" or "pdf"))
            throw new Tonni.Application.InvalidData("Confira os filtros e o formato do relatório.");
        Preview = formato == "previa";
        Data = await reports.ReadOriginsAsync(new(inicio, fim, todos, origem, q), p, formato is "csv" or "pdf", ct);
        return formato switch
        {
            "csv" => File(PestOriginReportOutput.Csv(Data), "text/csv; charset=utf-8", PestOriginReportOutput.FileName + ".csv"),
            "pdf" => File(PestOriginReportOutput.Pdf(Data), "application/pdf", PestOriginReportOutput.FileName + ".pdf"),
            _ => Page()
        };
    }

    public string Link(int? page = null, string? format = null)
    {
        var filter = Data.Filter;
        return QueryHelpers.AddQueryString(Root, new Dictionary<string, string?>
        {
            ["inicio"] = filter.All ? null : PestReportOutput.Iso(filter.From),
            ["fim"] = filter.All ? null : PestReportOutput.Iso(filter.To), ["todos"] = filter.All ? "true" : null,
            ["origem"] = string.IsNullOrEmpty(filter.Origin) ? null : filter.Origin, ["q"] = string.IsNullOrEmpty(filter.Search) ? null : filter.Search,
            ["p"] = page > 1 ? page.Value.ToString(CultureInfo.InvariantCulture) : null, ["formato"] = format
        });
    }
}
