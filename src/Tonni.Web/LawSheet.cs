using Tonni.Application;
using Tonni.Infrastructure;

namespace Tonni.Web;

internal static class LawSheet
{
    public static OfficeFilter Filters(IQueryCollection query)=>new(query["q"],query["aba"],query["responsavel"],
        query["etapa"],query["situacao"],query["projeto"],query["dia"],query["monitoramento"]);

    public static byte[] Export(LawMonth month,ExpansionDetail detail)
    {
        var v=detail.Fields;
        return SpreadsheetExport.Write([
            new SpreadsheetExport.Tab("Resumo",["Empresa","Sigla","CNPJ","Contador","E-mail","Competência","Situação","Extrato","Diferença"],
                [34,14,22,30,36,17,16,18,18],[SpreadsheetExport.Row(
                    SpreadsheetExport.Text(month.Company),SpreadsheetExport.Text(month.Code),SpreadsheetExport.Text(month.Document),
                    SpreadsheetExport.Text(month.Accountant),SpreadsheetExport.Text(month.Email),SpreadsheetExport.Text(v["competencia"]),
                    SpreadsheetExport.Text(detail.Record.State),SpreadsheetExport.Number(decimal.Parse(v["extrato"],System.Globalization.CultureInfo.InvariantCulture)),
                    SpreadsheetExport.Number(decimal.Parse(v["diferenca"],System.Globalization.CultureInfo.InvariantCulture)))]),
            new SpreadsheetExport.Tab("Contas",["Conta","Saldo inicial","Entradas","Saídas","Saldo final"],[34,18,18,18,18],
                month.Accounts.Select(a=>SpreadsheetExport.Row(SpreadsheetExport.Text(a.Name),SpreadsheetExport.Number(a.Opening),
                    SpreadsheetExport.Number(a.Incoming),SpreadsheetExport.Number(a.Outgoing),SpreadsheetExport.Number(a.Balance)))),
            new SpreadsheetExport.Tab("Movimentos",["Data","Conta","Descrição","Classificação","Valor"],[16,30,46,28,18],
                month.Lines.Select(m=>SpreadsheetExport.Row(SpreadsheetExport.Text(m.Day),SpreadsheetExport.Text(m.Account),
                    SpreadsheetExport.Text(m.Name),SpreadsheetExport.Text(m.Category),SpreadsheetExport.Number(m.Amount))))
        ]);
    }
}
