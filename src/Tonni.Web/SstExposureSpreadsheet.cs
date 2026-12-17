using Tonni.Application;
using static Tonni.Infrastructure.SpreadsheetExport;

namespace Tonni.Web;

internal static class SstExposureSpreadsheet
{
    public static byte[] Write(IEnumerable<EsocialEventRow> rows) => SpreadsheetExport.Write("S-2240",
        ["Evento", "Origem", "Empregador", "Estabelecimento", "Ambiente / GHE", "Agentes nocivos", "Início da exposição",
            "Ambiente do eSocial", "Situação", "Origem ativa"],
        [14, 30, 32, 32, 32, 48, 23, 23, 26, 17],
        rows.Select(row => Row(Text(row.Code), Text(row.Reference), Text(row.Employer), Text(row.Origin?.Establishment),
            Text(row.Origin?.Group), Text(row.Origin?.Hazards), Day(row.Origin?.Day), Text(row.Environment), Text(row.Status),
            Text(row.Origin?.Active == true ? "Sim" : "Não"))));
}
