using System.Text;
using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web;

internal static class PestCommissionExport
{
    public static FileContentResult File(PestCommissionDashboard data)
    {
        var month = data.Month.ToString("yyyy-MM", System.Globalization.CultureInfo.InvariantCulture);
        var csv = new StringBuilder("Seção;Competência;Pessoa;Protocolo;Serviços;Execução;Diárias;Venda;Sem classificação;Pago;Fechado a pagar;Ainda não fechado;Aguardando;Total;Situação\r\n");
        string Money(decimal amount) => amount.ToString("0.00", PestCommissionClosings.Portuguese);
        void Row(params string[] values) => csv.AppendJoin(';', values.Select(Ui.CsvCell)).Append("\r\n");
        foreach (var person in data.People)
            Row("Pessoa", month, person.Person.Name, "", "", Money(person.Execution), Money(person.Daily), Money(person.Sales), Money(person.Other),
                Money(person.Amounts.Paid), Money(person.Amounts.Closed), Money(person.Amounts.Open), Money(person.Amounts.Waiting), Money(person.Amounts.Total), "");
        foreach (var close in data.Closings)
            Row("Fechamento", month, close.Header.Payee, close.Header.Code, close.Services.ToString(System.Globalization.CultureInfo.InvariantCulture),
                Money(close.Execution), Money(close.Daily), Money(close.Sales), Money(close.Other), Money(close.Paid),
                Money(close.ReadyBalance), "", Money(close.WaitingBalance), Money(close.Amount), close.Status);
        foreach (var row in data.Waiting)
            Row("Aguardando cliente", month, row.Person, row.Code, "", "", "", "", "", Money(row.Paid), "", "", Money(row.Balance), Money(row.Amount), PestExpenses.Waiting);
        return new(Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(csv.ToString())).ToArray(), "text/csv; charset=utf-8")
        { FileDownloadName = $"comissoes-{month}.csv" };
    }
}
