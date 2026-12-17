using System.Globalization;
using System.Text;
using Tonni.Application;
using Tonni.Infrastructure;

namespace Tonni.Web;

public static class PestReportOutput
{
    private static readonly CultureInfo Portuguese = CultureInfo.GetCultureInfo("pt-BR");
    public const string Title = "Relatórios de atendimento e custos";

    public static string Day(DateOnly? value) => value?.ToString("dd/MM/yyyy", Portuguese) ?? "";
    public static string Iso(DateOnly? value) => value?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? "";
    public static string Quantity(decimal? value) => value?.ToString("0.###", Portuguese) ?? "";
    public static string Metric(PestReportMetric metric) => metric.Format switch
    {
        "moeda" => Ui.Money(metric.Value),
        "percentual" => metric.Value is decimal value ? value.ToString("0.##", Portuguese) + "%" : "Sem registros no recorte",
        _ => Quantity(metric.Value)
    };

    public static bool IncludeAmounts(string? view, bool finance) => finance && view != PestReports.Operations;

    public static string[] Columns(string? view, bool finance)
    {
        var person = view == PestReports.Stock ? "Responsável ou fornecedor" : "Responsável";
        string[] baseColumns = ["Data", "Registro", "Protocolo", "Ordem", "Cliente", "Origem", "Serviço", "Local", person, "Situação", "Detalhe"];
        if (PestReports.ListsPlaces(view)) baseColumns = [.. baseColumns, "Cidade", "UF", "Tipo de local"];
        if (PestReports.ListsSellers(view)) baseColumns = [.. baseColumns, "Vendedor"];
        if (view == PestReports.Stock) baseColumns = [.. baseColumns, "Lote", "Quantidade", "Unidade"];
        if (view == PestReports.Commercial && finance) return [.. baseColumns, "Valor proposto"];
        return IncludeAmounts(view, finance) ? [.. baseColumns, "Descrição", "Valor", "Recebido ou pago", "Saldo"] : baseColumns;
    }

    public static string[] Cells(PestReportRow row, string? view, bool finance, bool forCsv = false)
    {
        string[] cells = [Day(row.Day), row.Kind, row.Code, row.OrderCode ?? "", row.Client, row.Origin, row.Service, row.Site,
            row.Person, row.Status, row.Item ?? ""];
        if (PestReports.ListsPlaces(view)) cells = [.. cells, row.City ?? "", row.State ?? "", row.SiteType ?? ""];
        if (PestReports.ListsSellers(view)) cells = [.. cells, row.SellerName ?? PestReports.UnknownSeller];
        if (view == PestReports.Stock) cells = [.. cells, row.Batch ?? "", Quantity(row.Quantity), row.Unit ?? ""];
        if (!IncludeAmounts(view, finance)) return cells;
        string Money(decimal? amount) => !amount.HasValue ? "" : forCsv ? amount.Value.ToString("0.00", Portuguese) : Ui.Money(amount);
        return view == PestReports.Commercial ? [.. cells, Money(row.Amount)]
            : [.. cells, row.Description ?? "", Money(row.Amount), Money(row.Paid), Money(row.Balance)];
    }

    public static byte[] Csv(PestReport report, bool finance)
    {
        var output = new StringBuilder("\uFEFF");
        output.AppendJoin(';', Columns(report.Filter.View, finance).Select(Ui.CsvCell)).Append("\r\n");
        foreach (var row in report.Rows)
            output.AppendJoin(';', Cells(row, report.Filter.View, finance, forCsv: true).Select(Ui.CsvCell)).Append("\r\n");
        return Encoding.UTF8.GetBytes(output.ToString());
    }

    public static byte[] Pdf(PestReport report, bool finance)
    {
        var filter = report.Filter;
        var lines = new List<string> { report.Company + " · " + report.Branch,
            $"Período de {Day(filter.From)} a {Day(filter.To)} · {report.Count} registros" };
        if (!string.IsNullOrEmpty(filter.Client)) lines.Add($"Cliente: {filter.Client}");
        if (!string.IsNullOrEmpty(filter.Origin)) lines.Add($"Origem: {filter.Origin}");
        if (!string.IsNullOrEmpty(filter.Service)) lines.Add($"Serviço: {filter.Service}");
        if (!string.IsNullOrEmpty(filter.Person)) lines.Add($"Responsável: {filter.Person}");
        foreach (var (label, value) in new[] { ("Cidade", filter.City), ("UF", filter.State), ("Tipo de local", filter.SiteType),
            ("Local", filter.Site), ("Situação", filter.Status) })
            if (!string.IsNullOrEmpty(value)) lines.Add($"{label}: {value}");
        if (filter.DateBasis is { } basis) lines.Add(basis == PestReports.CompletedDate ? "Data de realização" : "Data da agenda");
        if (filter.SellerId is Guid seller)
            lines.Add("Vendedor: " + (seller == Guid.Empty ? PestReports.UnknownSeller
                : report.Sellers.FirstOrDefault(row => row.Id == seller)?.Name ?? "Sem registros no recorte"));
        lines.AddRange(report.Metrics.Select(metric => $"{metric.Label}: {Metric(metric)}"));
        lines.Add("");
        foreach (var section in report.Groups.GroupBy(row => row.Group))
        {
            lines.Add(section.Key);
            lines.AddRange(section.Select(row => $"{row.Name} · {row.Count} registros"
                + (row.Quantity.HasValue ? $" · {Quantity(row.Quantity)} {row.Unit}" : "")
                + (row.Amount.HasValue ? $" · {Ui.Money(row.Amount)}" : "")));
        }
        lines.Add("");
        lines.Add("Registros do recorte");
        var columns = Columns(filter.View, finance);
        foreach (var row in report.Rows)
        {
            var cells = Cells(row, filter.View, finance);
            lines.Add(string.Join(" · ", cells[..3]));
            lines.Add(string.Join(" · ", columns.Zip(cells).Skip(3).Where(pair => pair.Second.Length > 0)
                .Select(pair => $"{pair.First}: {pair.Second}")));
        }
        return PdfReport.Create(Title, lines);
    }
}
