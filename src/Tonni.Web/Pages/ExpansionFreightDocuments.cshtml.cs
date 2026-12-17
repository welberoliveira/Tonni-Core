using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed partial class ExpansionModel
{
    public FreightBoard? FreightPanel {get;private set;}

    private async Task<IActionResult> LoadFreightBoardAsync(ExpansionDirectory directory,string key,CancellationToken ct)
    {
        string F(string name)=>Request.Query[name].ToString().Trim();
        var board=FreightPanel=await directory.FreightBoardAsync(key,F("mes"),F("q"),F("situacao"),F("ambiente"),
            F("perfil"),F("modo"),F("pausa")=="1",ct);
        if(F("saida")=="csv")
            return File(TableCsv.Export(FreightLine.Headers,board.Results.Select(row=>row.Cells)),
                "text/csv; charset=utf-8",board.Kind+".csv");
        return Page();
    }
}
