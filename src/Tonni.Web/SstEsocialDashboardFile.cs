using System.Globalization;
using System.Text;
using Tonni.Application;

namespace Tonni.Web;

internal static class SstEsocialDashboardFile
{
    public const string Name = "painel-esocial.csv";
    public const string ContentType = "text/csv; charset=utf-8";

    public static byte[] Summary(SstEsocialDashboardResult result)
    {
        var content = new StringBuilder("\uFEFF");
        content.AppendLine("Tipo;Situação;Quantidade;De;Até;Projeto;Estabelecimento");
        foreach (var row in result.Counts)
        {
            content.AppendLine(string.Join(';', Ui.CsvCell(row.Kind), Ui.CsvCell(row.Status),
                row.Count.ToString(CultureInfo.InvariantCulture), result.From.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture),
                result.Through.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture), Ui.CsvCell(result.ProjectLabel ?? ""),
                Ui.CsvCell(result.EstablishmentLabel ?? "")));
        }
        return Encoding.UTF8.GetBytes(content.ToString());
    }
}
