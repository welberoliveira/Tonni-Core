using System.Globalization;
using System.Text;
using Tonni.Application;

namespace Tonni.Web;

public static class FleetCsv
{
    public static byte[] Export(FleetView view)
    {
        static string Cell(string source)
        {
            var text=source.Replace('\n',' ').Replace('\r',' ').Replace('\t',' ');
            if (text.TrimStart().FirstOrDefault() is '+' or '-' or '=' or '@') text="'"+text;
            return "\""+text.Replace("\"","\"\"")+"\"";
        }
        var sb = new StringBuilder("\uFEFFData;Veículo;Tipo;Registro;Situação;Detalhes");
        if (view.Finance) sb.Append(";Receita;Custo");
        sb.AppendLine();
        var br=CultureInfo.GetCultureInfo("pt-BR");
        foreach(var r in view.Lines)
        {
            sb.Append(string.Join(";",new[]{r.Date,r.Vehicle,r.Type,r.Name,r.Status,r.Info}.Select(Cell)));
            if (view.Finance) sb.Append(';').Append(r.Income.ToString("F2",br)).Append(';').Append(r.Cost.ToString("F2",br));
            sb.AppendLine();
        }
        return Encoding.UTF8.GetBytes(sb.ToString());
    }
}
