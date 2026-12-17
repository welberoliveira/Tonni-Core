using System.Globalization;
using System.Text;
using Tonni.Infrastructure;

namespace Tonni.Application;

public static class RentalManagementReportOutput
{
    private static readonly CultureInfo Culture = CultureInfo.GetCultureInfo("pt-BR");

    public static string Format(object? cell) => cell switch
    {
        DateOnly date => date.ToString("dd/MM/yyyy", Culture),
        decimal money => money.ToString("C", Culture),
        int count => count.ToString("N0", Culture),
        null => "",
        _ => cell.ToString() ?? ""
    };

    public static byte[] Csv(RentalManagementReport report)
    {
        var csv = new StringBuilder();
        Row(report.Title, report.Company, report.Branch);
        Row(Format(report.Filter.From), Format(report.Filter.To), report.Equipment ?? "");
        Row(report.Criterion);
        foreach (var section in report.Sections)
        {
            csv.AppendLine();
            Row(section.Title);
            Row(section.Columns.ToArray());
            foreach (var row in section.Rows)
                csv.AppendJoin(';', row.Cells.Select(cell => cell switch
                {
                    decimal number => number.ToString("0.00", Culture),
                    int count => count.ToString(Culture),
                    _ => CsvCell(Format(cell))
                })).AppendLine();
        }
        return Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(csv.ToString())).ToArray();

        void Row(params string[] fields) => csv.AppendJoin(';', fields.Select(CsvCell)).AppendLine();
    }

    public static string CsvCell(string value)
    {
        var trimmed = value.TrimStart();
        if (trimmed.Length > 0 && "=+-@".Contains(trimmed[0])) value = "'" + value;
        return "\"" + value.Replace("\"", "\"\"") + "\"";
    }

    public static byte[] Pdf(RentalManagementReport report)
    {
        var context = new List<string> { $"{report.Company} · {report.Branch}", $"{Format(report.Filter.From)} a {Format(report.Filter.To)}",
            report.Criterion };
        if (!string.IsNullOrEmpty(report.Equipment)) context.Add(report.Equipment);
        foreach (var section in report.Sections)
        {
            context.Add("");
            context.Add(section.Title);
            context.Add(string.Join(" | ", section.Columns));
            if (section.Rows.Count == 0) context.Add("Nenhum registro no período.");
            context.AddRange(section.Rows.Select(row => string.Join(" | ", row.Cells.Select(Format))));
        }
        return PdfReport.Create(report.Title, context);
    }
}
