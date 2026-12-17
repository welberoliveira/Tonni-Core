using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class PestProductCostDirectoryModel(PestReports reports) : PageModel
{
    public PestProductCostReport Data { get; private set; } = null!;
    public bool Preview { get; private set; }
    public string Root => Request.PathBase + PestReports.ProductCostPath;

    public async Task<IActionResult> OnGetAsync(DateOnly? inicio, DateOnly? fim, int? p, string? formato, CancellationToken ct)
    {
        if (!ModelState.IsValid || formato is not (null or "" or "previa" or "csv" or "pdf"))
            throw new Tonni.Application.InvalidData("Confira o período e o formato do relatório.");
        Preview = formato == "previa";
        Data = await reports.ReadProductCostsAsync(inicio, fim, p, formato is "csv" or "pdf", ct);
        return formato switch
        {
            "csv" => File(PestProductCostOutput.Csv(Data), "text/csv; charset=utf-8", PestProductCostOutput.FileName + ".csv"),
            "pdf" => File(PestProductCostOutput.Pdf(Data), "application/pdf", PestProductCostOutput.FileName + ".pdf"),
            _ => Page()
        };
    }

    public string Link(int? page = null, string? format = null) => QueryHelpers.AddQueryString(Root, new Dictionary<string, string?>
    {
        ["inicio"] = PestReportOutput.Iso(Data.From), ["fim"] = PestReportOutput.Iso(Data.To),
        ["p"] = page > 1 ? page.Value.ToString(CultureInfo.InvariantCulture) : null, ["formato"] = format
    });
}
