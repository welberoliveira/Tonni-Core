using System.Globalization;
using System.Text;
using Tonni.Application;

namespace Tonni.Web;

internal static class SstPcmsoConferenceOutput
{
    public const string Name = "conferencia-exames-por-unidade.csv";

    public static byte[] Csv(IEnumerable<SstPcmsoConferenceUnit> units)
    {
        string[] header = ["Empregador", "Unidade", "Ativos", "Vencidos", "Sem registro", "Até 30 dias", "31 a 60 dias", "Sem regra", "Em dia", "Convocação automática", "Aviso ao empregador"];
        var rows = units.Select(unit => new[] { unit.Employer, unit.Site }
            .Concat(new[] { unit.Active, unit.Overdue, unit.Missing, unit.Soon, unit.Next, unit.NoRule, unit.Current }
                .Select(value => value.ToString(CultureInfo.InvariantCulture)))
            .Append(unit.Automatic ? "Ativada" : "Desativada").Append(unit.EmployerAutomatic ? "Ativado" : "Desativado"));
        return Encoding.UTF8.GetBytes("\uFEFF" + string.Join("\r\n", rows.Prepend(header).Select(row => string.Join(';', row.Select(Ui.CsvCell)))) + "\r\n");
    }
}
