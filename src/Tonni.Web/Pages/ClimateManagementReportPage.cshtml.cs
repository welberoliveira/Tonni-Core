using System.Globalization;
using System.Text;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;
using Tonni.Infrastructure;

namespace Tonni.Web.Pages;

public sealed class ClimateManagementReportPageModel(ClimateManagementReports service, TonniDb db, Access access) : PageModel
{
    private static readonly CultureInfo Pt = CultureInfo.GetCultureInfo("pt-BR");
    public ClimateManagementResult Result { get; private set; } = null!;
    public string Address => $"{Request.PathBase}{ClimateManagementReports.Path}/{Result.Report.Key}";
    public string Hub => $"{Request.PathBase}/relatorios";
    public bool HasPeriods => Result.Report.Mode == ClimateManagementReports.Period;
    public bool IsInventory => Result.Report.Key == ClimateManagementReports.Inventory;
    public IReadOnlyList<int> Windows => Result.Report.Mode == ClimateManagementReports.Recency
        ? ClimateManagementReports.RecencyWindows : ClimateManagementReports.Windows;

    public async Task<IActionResult> OnGetAsync([FromRoute] string tipo, DateOnly? inicio, DateOnly? fim, int? dias, string? q,
        Guid? cliente, string? situacao, string? equipamento, string? refrigerante, int? capacidadeMinima, int? capacidadeMaxima,
        int? pagina, string? formato, CancellationToken ct)
    {
        if (!ModelState.IsValid || formato is not (null or "" or "csv" or "pdf"))
            throw new InvalidData("Confira os filtros e o formato do relatório.");
        Result = await service.ReadAsync(tipo, new(inicio, fim, dias, q, cliente, situacao, equipamento, refrigerante,
            capacidadeMinima, capacidadeMaxima, pagina ?? 1), formato is "csv" or "pdf", ct);
        if (formato == "csv") return File(Csv(), "text/csv; charset=utf-8", $"{tipo}.csv");
        if (formato != "pdf") return Page();

        var identity = await ClimateCompanyIdentity.ForDocumentAsync(db, access.CompanyId, ct);
        var lines = new List<string> { $"{access.Unit.Company} · {access.Unit.Branch}", ScopeText, "" };
        lines.AddRange(Result.Metrics.Select(metric => $"{metric.Label} · {Metric(metric)}"));
        lines.Add("");
        lines.Add(Result.Report.Rule);
        foreach (var row in Result.Rows)
        {
            lines.Add("");
            lines.AddRange(Result.Columns.Zip(row.Cells, (column, cell) => $"{column.Label} · {Value(cell, column.Kind)}"));
        }
        return File(PdfReport.Create(Result.Report.Title, lines, brand: identity.Brand), "application/pdf", $"{tipo}.pdf");
    }

    public string ScopeText => HasPeriods ? $"De {Result.Filter.From:dd/MM/yyyy} a {Result.Filter.To:dd/MM/yyyy}"
        : Result.Filter.Days.HasValue ? $"Referência {Result.Today:dd/MM/yyyy} · {Result.Filter.Days} dias"
        : $"Referência {Result.Today:dd/MM/yyyy}";

    public string Link(int? page = null, DateOnly? from = null, DateOnly? to = null) =>
        QueryHelpers.AddQueryString(Address, new Dictionary<string, string?>
        {
            ["inicio"] = (from ?? Result.Filter.From)?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            ["fim"] = (to ?? Result.Filter.To)?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            ["dias"] = Result.Filter.Days?.ToString(CultureInfo.InvariantCulture), ["q"] = Result.Filter.Search,
            ["cliente"] = Result.Filter.Client?.ToString("D"), ["situacao"] = Result.Filter.Status,
            ["equipamento"] = Result.Filter.EquipmentType, ["refrigerante"] = Result.Filter.Refrigerant,
            ["capacidadeMinima"] = Result.Filter.MinimumCapacity?.ToString(CultureInfo.InvariantCulture),
            ["capacidadeMaxima"] = Result.Filter.MaximumCapacity?.ToString(CultureInfo.InvariantCulture),
            ["pagina"] = page?.ToString(CultureInfo.InvariantCulture)
        });

    public string Value(ClimateManagementCell cell, string kind) => Format(cell, kind, export: false);
    public string Metric(ClimateManagementMetric metric) => Value(new(Number: metric.Value), metric.Kind);

    private static string Format(ClimateManagementCell cell, string kind, bool export)
    {
        if (cell.Text is { Length: > 0 } text) return export ? Ui.CsvCell(text) : text;
        if (cell.Date.HasValue) return cell.Date.Value.ToString("dd/MM/yyyy", Pt);
        if (cell.Number is not decimal number) return export ? "" : "—";
        return kind switch
        {
            ClimateManagementReports.Money => number.ToString(export ? "0.00" : "C2", Pt),
            ClimateManagementReports.Percentage => number.ToString("0.#", Pt) + "%",
            _ => number.ToString(export ? "0.##" : "N0", Pt)
        };
    }

    private byte[] Csv()
    {
        var csv = new StringBuilder().AppendJoin(';', Result.Columns.Select(column => Ui.CsvCell(column.Label))).Append("\r\n");
        foreach (var row in Result.Rows)
            csv.AppendJoin(';', Result.Columns.Zip(row.Cells, (column, cell) => Format(cell, column.Kind, export: true))).Append("\r\n");
        return [.. Encoding.UTF8.GetPreamble(), .. Encoding.UTF8.GetBytes(csv.ToString())];
    }
}
