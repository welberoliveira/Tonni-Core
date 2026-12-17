using System.Globalization;
using System.Text;
using Tonni.Application;
using Tonni.Infrastructure;

namespace Tonni.Web;

public static class PestProductCostOutput
{
    public const string FileName = "dedetizacao-custo-produtos";
    private static readonly CultureInfo Pt = CultureInfo.GetCultureInfo("pt-BR");
    public static string Rate(decimal? amount) => amount is { } value ? value.ToString("C4", Pt) : "—";

    public static byte[] Csv(PestProductCostReport report)
    {
        var output = new StringBuilder("\uFEFFData;Produto;Lote;Fornecedor;Documento ou referência;Quantidade;Unidade;Custo unitário;Valor;Situação\r\n");
        foreach (var row in report.Rows)
        {
            string[] cells = [PestReportOutput.Day(row.Day), row.Product, row.Batch, row.Supplier, row.Reference, PestReportOutput.Quantity(row.Quantity),
                row.Unit, row.UnitCost.ToString("0.0000", Pt), row.Amount.ToString("0.00", Pt), Situation(row)];
            output.AppendJoin(';', cells.Select(Ui.CsvCell)).Append("\r\n");
        }
        return Encoding.UTF8.GetBytes(output.ToString());
    }

    public static string Situation(PestProductCostRow row) => row.Reversed ? "Estornada" : "Confirmada";

    public static byte[] Pdf(PestProductCostReport report)
    {
        var lines = new List<string>
        {
            $"{report.Company} · {report.Branch}", $"{PestReportOutput.Day(report.From)} a {PestReportOutput.Day(report.To)}",
            $"Compras confirmadas: {Ui.Money(report.Purchases)}",
            $"Área tratada: {PestReportOutput.Quantity(report.Area)} m² · Medição em {report.Measured} de {report.Visits} visitas concluídas",
            $"Custo por m²: {Rate(report.PerArea)} · Custo por visita: {(report.PerVisit.HasValue ? Ui.Money(report.PerVisit) : "—")}",
            "O custo apurado usa as compras e medições da filial no período.",
            "", "Referência por serviço"
        };
        foreach (var row in report.Services)
        {
            lines.Add($"{row.Name} · Mínimo por visita {Ui.Money(row.Minimum)}");
            lines.Add($"Referência {Rate(row.PerArea)}/m² · Apurado {Rate(row.Actual)}/m² · Diferença {Rate(row.Difference)}");
        }
        lines.Add("");
        lines.Add("Compras de produtos");
        foreach (var row in report.Rows)
        {
            lines.Add($"{PestReportOutput.Day(row.Day)} · {row.Product} · {row.Batch} · {Situation(row)}");
            lines.Add($"{row.Supplier} · {row.Reference} · {PestReportOutput.Quantity(row.Quantity)} {row.Unit} · Total {Ui.Money(row.Amount)}");
        }
        return PdfReport.Create(PestReports.ProductCostTitle, lines);
    }
}
