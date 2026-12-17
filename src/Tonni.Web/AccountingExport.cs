using System.Globalization;
using System.Text;

namespace Tonni.Web;

using Tonni.Application;

public static class AccountingExport
{
    private static readonly CultureInfo Brazil = CultureInfo.GetCultureInfo("pt-BR");

    private static decimal? Amount(string column,string value) =>
        (column is "Saldo inicial" or "Saldo atual" or "Saldo anterior" or "Saldo final" or "Saldo" or "Movimento líquido"
            or "Valor" or "Débito" or "Crédito" or "Resultado" or "Receitas" or "Despesas e custos" or "Apurado" or "Deduções" or "Base")
        && decimal.TryParse(value,NumberStyles.Currency,Brazil,out var amount) ? amount : null;

    public static byte[] Excel(AccountingView view)
    {
        var tabs = new List<SpreadsheetExport.Tab>
        {
            new("Dados",view.Columns,view.Columns.Select(_ => 25).ToArray(),
                view.Lines.Select(line => SpreadsheetExport.Row(line.Cells.Select((cell,i) =>
                    Amount(view.Columns[i],cell) is decimal number ? SpreadsheetExport.Number(number) : SpreadsheetExport.Text(cell)).ToArray())))
        };
        if (view.Totals.Count > 0)
            tabs.Add(new("Totais",["Indicador","Valor (R$)"],[45,20],view.Totals.Select(t =>
                SpreadsheetExport.Row(SpreadsheetExport.Text(t.Label),SpreadsheetExport.Number(t.Value)))));
        return SpreadsheetExport.Write(tabs);
    }

    public static byte[] Csv(AccountingView view)
    {
        static string Quote(string value)
        {
            var text = value.Replace('\r',' ').Replace('\n',' ').Replace('\t',' ');
            if (text.TrimStart().FirstOrDefault() is '=' or '+' or '-' or '@') text = "'" + text;
            return "\"" + text.Replace("\"","\"\"") + "\"";
        }
        var output = new StringBuilder("\uFEFF").AppendLine(string.Join(";",view.Columns));
        foreach (var line in view.Lines)
            output.AppendLine(string.Join(";",line.Cells.Select((cell,i) =>
                Amount(view.Columns[i],cell)?.ToString("0.00",Brazil) ?? Quote(cell))));
        return Encoding.UTF8.GetBytes(output.ToString());
    }
}
