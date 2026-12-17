using Tonni.Application;
using static Tonni.Infrastructure.SpreadsheetExport;

namespace Tonni.Web;

internal static class PestExpenseSpreadsheet
{
    public static byte[] Write(IEnumerable<PestExpenseRow> rows) => SpreadsheetExport.Write("Despesas",
        ["Protocolo", "Tipo", "Favorecido", "Descrição", "Referência", "Emissão", "Vencimento", "Valor", "Pago", "Saldo", "Situação", "Parcela", "Categoria"],
        [14, 25, 32, 45, 24, 15, 15, 15, 15, 15, 27, 12, 28],
        rows.Select(row => Row(Text(row.Code), Text(row.Kind), Text(row.Payee), Text(row.Description), Text(row.Reference),
            Day(row.IssuedOn), Day(row.DueOn), Number(row.Amount), Number(row.Paid), Number(row.Balance), Text(row.Status), Text($"{row.PartNumber}/{row.PartCount}"),
            Text(row.CategoryName ?? ""))));
}
