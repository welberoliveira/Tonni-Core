using System.Globalization;
using System.Text;
using Tonni.Application;
using Tonni.Infrastructure;

namespace Tonni.Web;

internal static class WaterRouteSettlementExport
{
    private static readonly CultureInfo Portuguese = CultureInfo.GetCultureInfo("pt-BR");

    public static string Name(WaterSettlementDocument document, string format) =>
        $"fechamento-{document.Report.Route}-r{document.Revision.Revision}.{format}";

    public static byte[] Csv(WaterSettlementDocument document)
    {
        var report = document.Report;
        var csv = new StringBuilder("Rota;Revisão;Data de conferência;Tipo;Referência;Pedido;Meio ou situação;Recebimentos brutos;Estornos;Valor do sistema;Valor conferido;Diferença;Saldo a prazo;Data do movimento\r\n");
        void Line(string type, string reference, string order, string method, decimal? receipts = null, decimal? reversals = null,
            decimal? system = null, decimal? declared = null, decimal? difference = null, decimal? outstanding = null, DateOnly? day = null)
        {
            csv.AppendJoin(';', new[] { report.Route, document.Revision.Revision.ToString(CultureInfo.InvariantCulture),
                report.Cutoff.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), type, reference, order, method }.Select(Ui.CsvCell))
                .Append(';').AppendJoin(';', new[] { receipts, reversals, system, declared, difference, outstanding }.Select(value => value?.ToString("0.00", Portuguese) ?? ""))
                .Append(';').Append(day?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)).Append("\r\n");
        }
        Line("Total entregue", "", "", "", system: report.Delivered);
        Line("Total em recebíveis", "", "", "", system: report.Billed, outstanding: report.Outstanding);
        Line("Total recebido líquido", "", "", "", system: report.Received);
        foreach (var row in report.Methods) Line("Conferência", "", "", row.Method, row.Receipts, row.Reversals, row.Expected, row.Declared, row.Difference);
        foreach (var row in report.Orders) Line("Pedido", row.Receivable ?? "", row.Code, row.Status, system: row.Delivered, outstanding: row.Outstanding);
        foreach (var row in report.Movements)
            Line(row.Amount < 0 ? "Estorno" : "Recebimento", row.Code, row.Order, row.Method,
                receipts: row.Amount > 0 ? row.Amount : null, reversals: row.Amount < 0 ? -row.Amount : null, system: row.Amount, day: row.Day);
        if (!string.IsNullOrEmpty(report.Note)) Line("Observação", report.Note, "", "");
        return Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(csv.ToString())).ToArray();
    }

    public static byte[] Pdf(WaterSettlementDocument document, ReportBrand? brand)
    {
        var report = document.Report;
        var revision = document.Revision;
        var lines = new List<string>
        {
            report.Company + " · " + report.Branch,
            $"Rota {report.Route} · Programada para {report.RouteDay:dd/MM/yyyy} · Entregador {report.Courier}",
            $"Revisão {revision.Revision} · Data de conferência {report.Cutoff:dd/MM/yyyy}",
            $"Confirmada por {revision.Author} em {Ui.DateTimeLocal(revision.ClosedAt)}", "",
            "Total entregue · " + Ui.Money(report.Delivered), "Total em recebíveis · " + Ui.Money(report.Billed),
            "Recebido líquido · " + Ui.Money(report.Received), "Saldo a prazo · " + Ui.Money(report.Outstanding), "", "Conferência por meio"
        };
        lines.AddRange(report.Methods.Select(row =>
            $"{row.Method} · Sistema {Ui.Money(row.Expected)} · Conferido {Ui.Money(row.Declared ?? 0)} · Diferença {Ui.Money(row.Difference ?? 0)}"));
        if (!string.IsNullOrEmpty(report.Note)) lines.Add("Observação · " + report.Note);
        lines.Add("");
        lines.Add("Pedidos da rota");
        lines.AddRange(report.Orders.Select(row =>
            $"{row.Position:00} · {row.Code} · {row.Receivable} · Entregue {Ui.Money(row.Delivered)} · Saldo {Ui.Money(row.Outstanding)} · {row.Status}"));
        lines.Add("");
        lines.Add("Relação de recebimentos e estornos");
        lines.AddRange(report.Movements.Select(row =>
            $"{row.Day:dd/MM/yyyy} · {row.Code} · {row.Order} · {row.Receivable} · {row.Method} · {Ui.Money(row.Amount)}"));
        return PdfReport.Create(WaterRouteSettlements.Title, lines, brand: brand);
    }
}
