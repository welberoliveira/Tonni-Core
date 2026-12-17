using System.Globalization;
using System.Text;
using Tonni.Application;
using Tonni.Infrastructure;

namespace Tonni.Web;

internal static class WorkshopCashExport
{
    private static readonly CultureInfo Culture = CultureInfo.GetCultureInfo("pt-BR");

    public static byte[] Csv(WorkshopCashReport report, bool rental = false)
    {
        var csv = new StringBuilder("Data;Tipo;Protocolo;Descrição;Referência;Forma;Responsável;Parcela;Movimento;Saldo");
        if (rental) csv.Append(";Categoria;Fornecedor;Conta de caixa");
        csv.Append("\r\n");
        foreach (var line in report.Lines)
        {
            csv.AppendJoin(';', new[] { line.Day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), line.Kind, line.Code, line.Description,
                line.Reference, line.Method, line.Author, line.Part?.ToString(CultureInfo.InvariantCulture) ?? "" }.Select(Ui.CsvCell))
                .Append(';').Append(line.Amount.ToString("0.00", Culture)).Append(';').Append(line.Balance.ToString("0.00", Culture));
            if (rental) csv.Append(';').Append(Ui.CsvCell(line.Category ?? "")).Append(';').Append(Ui.CsvCell(line.Supplier ?? ""))
                .Append(';').Append(Ui.CsvCell(line.CashAccount ?? ""));
            csv.Append("\r\n");
        }
        return Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(csv.ToString())).ToArray();
    }

    public static byte[] Pdf(WorkshopCashReport report, string title, string context, RentalCashOverview? rental = null,
        ReportBrand? brand = null)
    {
        var scope = report.CategoryScope is not null ? "da categoria" : report.CashAccount is null ? "da filial" : "da conta";
        string[] summary = [context, .. (report.CashAccount is null ? Array.Empty<string>() : new[] { "Conta de caixa: " + report.CashAccount }),
            .. (report.CategoryScope is null ? Array.Empty<string>() : new[] { "Categoria: " + report.CategoryScope }),
            $"{report.From:dd/MM/yyyy} a {report.To:dd/MM/yyyy}",
            $"Saldo inicial {scope}: " + Ui.Money(report.Opening), "Entradas do recorte: " + Ui.Money(report.Incoming),
            "Saídas do recorte: " + Ui.Money(report.Outgoing),
            $"Saldo final {scope}: " + Ui.Money(report.Closing), ""];
        if (rental is not null)
            summary = [.. summary, "Resultado por competência", "Receita: " + Ui.Money(rental.Revenue), "Despesas: " + Ui.Money(rental.Expenses),
                "Resultado: " + Ui.Money(rental.Result), ""];
        if (rental?.Day is { } day)
            summary = [.. summary, "Fechamento do dia", $"Locações confirmadas: {day.Rentals} · {Ui.Money(day.Agreed)}",
                $"Devoluções totais: {day.CompleteReturns} · Parciais: {day.PartialReturns}", $"Cancelamentos: {day.Cancellations}", ""];
        var movements = report.Lines.Select(line =>
            $"{line.Day:dd/MM/yyyy} | {line.Code} | {line.Kind} | {Ui.Money(line.Amount)} | Saldo: {Ui.Money(line.Balance)}\n"
            + string.Join(" · ", new[] { line.Description, line.Reference, line.Method, line.Author, line.Category, line.Supplier, line.CashAccount,
                line.Part.HasValue ? $"Parcela {line.Part}" : "" }.Where(value => !string.IsNullOrEmpty(value))));
        return PdfReport.Create(title, summary.Concat(movements), brand: brand);
    }
}
