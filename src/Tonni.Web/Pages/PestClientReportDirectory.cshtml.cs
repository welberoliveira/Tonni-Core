using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class PestClientReportDirectoryModel(PestReports reports) : PageModel
{
    public PestClientReport Data { get; private set; } = null!;
    public bool Preview { get; private set; }
    public string Root => Request.PathBase + PestReports.ClientPath;

    public async Task<IActionResult> OnGetAsync(DateOnly? inicio, DateOnly? fim, bool todos, string? nome, string? tipo, string? cidade,
        string? uf, int? p, string? formato, CancellationToken ct)
    {
        if (!ModelState.IsValid || formato is not (null or "" or "previa" or "csv" or "pdf"))
            throw new Tonni.Application.InvalidData("Confira os filtros e o formato do relatório.");
        Preview = formato == "previa";
        Data = await reports.ReadClientsAsync(new(inicio, fim, todos, nome, tipo, cidade, uf), p, formato is "csv" or "pdf", ct);
        return formato switch
        {
            "csv" => File(PestClientReportOutput.Csv(Data), "text/csv; charset=utf-8", PestClientReportOutput.FileName + ".csv"),
            "pdf" => File(PestClientReportOutput.Pdf(Data), "application/pdf", PestClientReportOutput.FileName + ".pdf"),
            _ => Page()
        };
    }

    public string Link(int? page = null, string? format = null)
    {
        var filter = Data.Filter;
        return QueryHelpers.AddQueryString(Root, new Dictionary<string, string?>
        {
            ["inicio"] = filter.All ? null : PestReportOutput.Iso(filter.From),
            ["fim"] = filter.All ? null : PestReportOutput.Iso(filter.To),
            ["todos"] = filter.All ? "true" : null,
            ["nome"] = EmptyToNull(filter.Name), ["tipo"] = EmptyToNull(filter.Type), ["cidade"] = EmptyToNull(filter.City), ["uf"] = filter.State,
            ["p"] = page > 1 ? page.Value.ToString(CultureInfo.InvariantCulture) : null, ["formato"] = format
        });
    }

    private static string? EmptyToNull(string? value) => string.IsNullOrEmpty(value) ? null : value;
}
