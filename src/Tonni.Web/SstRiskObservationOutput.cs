using System.Globalization;
using System.Text;
using Tonni.Application;

namespace Tonni.Web;

internal static class SstRiskObservationOutput
{
    public const string FileName = "informes-de-condicao-de-risco.csv";
    public const string ContentType = "text/csv; charset=utf-8";

    public static byte[] Csv(IEnumerable<SstRiskObservationView> reports)
    {
        var culture = CultureInfo.GetCultureInfo("pt-BR");
        var output = new StringBuilder();
        void Line(params string[] cells) => output.AppendJoin(';', cells.Select(Ui.CsvCell)).Append("\r\n");
        Line("Protocolo", "Data", "Tipo", "Empregador", "Estabelecimento", "Trabalhador", "Risco", "Título", "Condição observada",
            "Medida imediata", "Autor", "Situação");
        foreach (var row in reports)
        {
            var record = row.Record;
            Line(row.Code, record.Day.ToString("dd/MM/yyyy", culture), record.Type, row.Employer, row.Site, row.Worker ?? "",
                row.RiskLabel ?? "", record.Title, record.Description, record.Measure, row.Author, record.Active ? "Ativo" : "Arquivado");
        }
        return Encoding.UTF8.GetBytes("\uFEFF" + output);
    }
}
