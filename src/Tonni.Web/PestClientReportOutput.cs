using System.Text;
using Tonni.Application;
using Tonni.Infrastructure;

namespace Tonni.Web;

public static class PestClientReportOutput
{
    public const string FileName = "dedetizacao-clientes";
    public static IReadOnlyList<string> Columns { get; } = ["Data de vínculo", "Cliente", "Tipo", "Cidade/UF", "Contato", "Situação"];

    public static string Locations(PestClientReportRow row) => string.Join(", ", row.Locations.Select(location => location.Label));
    public static string Situation(PestClientReportRow row) => row.Active ? "Ativo" : "Arquivado";

    public static byte[] Csv(PestClientReport report)
    {
        var output = new StringBuilder("\uFEFF");
        output.AppendJoin(';', Columns.Select(Ui.CsvCell)).Append("\r\n");
        foreach (var row in report.Rows)
        {
            string[] cells = [PestReportOutput.Day(row.RegisteredOn), row.Name, row.Type, Locations(row), row.Contact, Situation(row)];
            output.AppendJoin(';', cells.Select(Ui.CsvCell)).Append("\r\n");
        }
        return Encoding.UTF8.GetBytes(output.ToString());
    }

    public static byte[] Pdf(PestClientReport report)
    {
        var filter = report.Filter;
        var period = filter.All ? "Todos os períodos"
            : $"Período de {PestReportOutput.Day(filter.From)} a {PestReportOutput.Day(filter.To)}";
        var lines = new List<string> { report.Company + " · " + report.Branch, period };
        foreach (var (label, value) in new[] { ("Nome", filter.Name), ("Tipo", filter.Type), ("Cidade", filter.City), ("UF", filter.State) })
            if (!string.IsNullOrEmpty(value)) lines.Add($"{label}: {value}");
        lines.AddRange(report.Metrics.Select(metric => $"{metric.Label}: {PestReportOutput.Metric(metric)}"));
        lines.Add("");
        lines.Add("Clientes por cidade");
        lines.AddRange(report.Cities.Select(group => $"{group.Name} · {group.Count}"));
        lines.Add("");
        lines.Add("Resumo por tipo");
        lines.AddRange(report.Types.Select(group => $"{group.Name} · {group.Count}"));
        lines.Add("");
        lines.Add("Clientes do recorte");
        foreach (var row in report.Rows)
        {
            var date = row.RegisteredOn.HasValue ? PestReportOutput.Day(row.RegisteredOn) : "Sem data de vínculo";
            lines.Add($"{date} · {row.Name} · {row.Type} · {Situation(row)}");
            var location = Locations(row);
            if (location.Length > 0) lines.Add(location);
            if (row.Contact.Length > 0) lines.Add(row.Contact);
        }
        return PdfReport.Create(PestReports.ClientTitle, lines);
    }
}
