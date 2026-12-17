using System.Text;
using Tonni.Application;

namespace Tonni.Web;

public static class OpticalCsv
{
    public static Dictionary<string,string> Filters(IQueryCollection query) =>
        query.ToDictionary(pair=>pair.Key,pair=>pair.Value.ToString(),StringComparer.OrdinalIgnoreCase);

    public static byte[] Export(OpticalView view) => TableCsv.Export(view.Columns,view.Rows.Select(r=>r.Cells));
}

internal static class TableCsv
{
    internal static byte[] Export(string[] columns,IEnumerable<string[]> rows)
    {
        static string Cell(string source)
        {
            var value=source.Replace('\n',' ').Replace('\r',' ').Replace('\t',' ');
            if (value.TrimStart().FirstOrDefault() is '=' or '-' or '+' or '@') value="'"+value;
            return "\""+value.Replace("\"","\"\"")+"\"";
        }
        var text=new StringBuilder("\uFEFF");
        text.AppendLine(string.Join(';',columns.Select(Cell)));
        foreach (var row in rows) text.AppendLine(string.Join(';',row.Select(Cell)));
        return Encoding.UTF8.GetBytes(text.ToString());
    }
}
