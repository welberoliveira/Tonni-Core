using System.Globalization;
using Tonni.Application;
using Tonni.Infrastructure;

namespace Tonni.Web;

internal static class TeamExport
{
    public static TeamFilter Filters(IQueryCollection f)=>new(f["mes"].ToString(),f["pessoa"].ToString(),f["situacao"].ToString(),
        f["papel"].ToString(),f["tipo"].ToString(),f["origem"].ToString(),f["inicio"].ToString(),f["fim"].ToString(),
        f["periodo"].ToString(),f["agrupar"].ToString(),f["q"].ToString(),f["dias"].ToString());

    public static byte[] Excel(TeamReport report)
    {
        var br=CultureInfo.GetCultureInfo("pt-BR");
        var tabs=report.Sections.Select((table,i)=>new SpreadsheetExport.Tab((i+1)+" "+table.Title[..Math.Min(table.Title.Length,27)],
            table.Columns,table.Columns.Select(_=>25).ToArray(),table.Rows.Select(row=>SpreadsheetExport.Row(row.Cells.Select((cell,column)=>
                table.Columns[column] is "Valor" or "Total" or "Base" or "Saldo" or "Média" or "Comissões" or "Vales" or "Quantidade" or "Nota" or "NPS"
                    && decimal.TryParse(cell,NumberStyles.Currency,br,out var number)?SpreadsheetExport.Number(number):
                    SpreadsheetExport.Text(cell)).ToArray())))).ToArray();
        return SpreadsheetExport.Write(tabs);
    }
}
