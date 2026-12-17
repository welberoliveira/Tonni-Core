using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class PestFinanceAnalysisPageModel(PestReports reports, Access access) : PageModel
{
    public PestFinanceAnalysis Data { get; private set; } = null!;
    public string Branch => access.Unit.Branch;
    public string Address => Request.PathBase + PestReports.FinanceAnalysisPath;
    public string Link(string? format = null, string? month = null)
    {
        var filter = Data.Filter;
        return QueryHelpers.AddQueryString(Address, new Dictionary<string, string?>
        {
            ["mes"] = month ?? filter.Month, ["servico"] = filter.Service, ["regiao"] = filter.Region,
            ["frequencia"] = filter.Frequency, ["tipoLocal"] = filter.SiteType, ["pagamento"] = filter.Method, ["formato"] = format
        });
    }

    public async Task<IActionResult> OnGetAsync(string? mes, string? servico, string? regiao, string? frequencia,
        string? tipoLocal, string? pagamento, string? formato, CancellationToken ct)
    {
        if (formato is not (null or "" or "csv")) throw new InvalidData("Selecione um formato de relatório válido.");
        Data = await reports.ReadFinanceAnalysisAsync(new(mes, servico, regiao, frequencia, tipoLocal, pagamento), formato == "csv", ct);
        return formato == "csv" ? File(PestFinanceAnalysisOutput.Csv(Data), PestFinanceAnalysisOutput.CsvType, PestFinanceAnalysisOutput.CsvName) : Page();
    }
}
