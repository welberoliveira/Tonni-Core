using Tonni.Application;
using static Tonni.Infrastructure.SpreadsheetExport;

namespace Tonni.Web;

internal static class SstExternalSpreadsheet
{
    public static byte[] Write(IEnumerable<SstStructureRow> rows) => SpreadsheetExport.Write("Ambientes externos",
        ["Código", "Ambiente", "Empregador e estabelecimento", "Tipo", "Endereço", "Situação"],
        [14, 32, 38, 22, 42, 18],
        rows.Select(row => Row(Text(row.Code), Text(row.Title), Text(row.Context), Text(row.Form.ExternalKind),
            Text(row.Form.Address), Text(row.Active ? "Ativo" : "Arquivado"))));
}
