using System.Globalization;
using System.Text;
using Tonni.Application;

namespace Tonni.Web;

public static class ChargingCsv
{
    public static byte[] Export(ChargingView view)
    {
        var output = new StringBuilder("\uFEFF");
        static string Cell(string value)
        {
            var text = value.Replace('\r',' ').Replace('\n',' ').Replace('\t',' ');
            if (text.TrimStart().FirstOrDefault() is '=' or '+' or '-' or '@') text = "'" + text;
            return "\"" + text.Replace("\"","\"\"") + "\"";
        }
        static string Number(decimal value) => value.ToString("0.00#",CultureInfo.GetCultureInfo("pt-BR"));
        var wallet = view.Resource == "movimentos-carteira";
        var paid = view.Resource is "transacoes" or "baixas-recarga" or "relatorio" && view.Finance;
        var ledger = view.Resource == "baixas-recarga";
        output.Append("Data;Referência;Motorista;Situação");
        if (wallet) output.Append(";Tipo;Movimento;Saldo");
        else
        {
            output.Append(";Estação;Conector");
            if (!ledger) output.Append(";Consumo (kWh);Bruto");
            if (paid) output.Append(";Meio;Desconto;Recebido");
        }
        output.AppendLine();
        foreach (var line in view.Lines)
        {
            var cells = new List<string> {line.Day.ToString("dd/MM/yyyy"),Cell(line.Name),Cell(line.Driver),Cell(line.State)};
            if (wallet) cells.AddRange([Cell(line.Method),Number(line.Gross),Number(line.Balance)]);
            else
            {
                cells.AddRange([Cell(line.Station),Cell(line.Connector)]);
                if (!ledger) cells.AddRange([Number(line.Energy),Number(line.Gross)]);
                if (paid) cells.AddRange([Cell(line.Method),Number(line.Discount),Number(line.Net)]);
            }
            output.AppendLine(string.Join(";",cells));
        }
        return Encoding.UTF8.GetBytes(output.ToString());
    }
}
