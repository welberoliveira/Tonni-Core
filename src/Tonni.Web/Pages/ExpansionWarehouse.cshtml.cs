using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Mvc;
using Tonni.Application;
using Tonni.Modules;

namespace Tonni.Web.Pages;

public sealed partial class ExpansionModel
{
    public WarehouseMap? StockMap {get;private set;}
    public WarehousePreview? ImportPreview {get;private set;}
    public string ImportKind {get;private set;}="";
    public WarehouseColumn[] ImportColumns {get;private set;}=[];
    public ExpansionResource[] ImportTargets {get;private set;}=[];
    public IReadOnlyList<ExpansionOption> Depositors {get;private set;}=[];
    public string? ImportError {get;private set;}
    public bool MayImport(string kind)
    {
        var d=services.GetRequiredService<ExpansionDirectory>();
        var unit=services.GetRequiredService<Access>().Unit;
        return d.Module.Resource(kind) is { } target && ExpansionDirectory.MayRead(target,"logistica",unit)
            && unit.Can(Permission.Operations) && (kind!="pedidos" || unit.Can(Permission.Clients));
    }

    private async Task LoadWarehouseImportAsync(ExpansionDirectory d,string kind,CancellationToken ct)
    {
        Logistics=true;
        Resource=d.Resolve("importar-planilha");
        ImportColumns=d.WarehouseColumns(kind);
        ImportKind=kind;
        ImportTargets=ExpansionDirectory.WarehouseTargets.Where(MayImport).Select(d.Resolve).ToArray();
        if(kind=="pedidos") Depositors=await d.OptionsAsync(d.Resolve("recebimento").Fields.Single(f=>f.Key=="depositante"),ct);
    }

    public async Task<IActionResult> OnPostPlanilhaAsync(string resource,string tipo,Guid company,Guid branch,
        Guid? depositante,IFormFile? arquivo,string? ticket,CancellationToken ct)
    {
        if (resource!="importar-planilha" || services.GetService<Product>()?.Slug!="logistica") return NotFound();
        var d=services.GetRequiredService<ExpansionDirectory>();
        if(company!=Company || branch!=Branch) throw new ConcurrentEdit("A filial mudou. Abra a página de importação novamente.");
        var keys=services.GetRequiredService<IDataProtectionProvider>();
        await LoadWarehouseImportAsync(d,tipo,ct);
        try
        {
            if (!string.IsNullOrEmpty(ticket))
            {
                var done=await d.ConfirmWarehouseAsync(ticket,keys,ct);
                TempData["ExpansionNotice"]=$"Importação concluída. Registros criados: {done.Count}.";
                return LocalRedirect(Request.PathBase+"/gestao/"+done.Kind);
            }
            if(arquivo is null) throw new InvalidData("Selecione um arquivo para conferir.");
            await using var stream=arquivo.OpenReadStream();
            ImportPreview=await d.PreviewWarehouseAsync(tipo,depositante,new(arquivo.FileName,stream,arquivo.Length),keys,ct);
        }
        catch(InvalidData error) { ImportError=error.Message; }
        catch(ConcurrentEdit error) { ImportError=error.Message; }
        return Page();
    }

    private static byte[] WarehouseCsv(WarehouseMap map)
    {
        string[] columns=["Armazém","Endereço","Zona","Situação","Capacidade (paletes)","SKU","Produto","Lote","Validade","Físico","Reservado","Livre"];
        var rows=new List<string[]>();
        foreach(var slot in map.Addresses)
        {
            foreach (var lot in slot.Lots.DefaultIfEmpty())
                rows.Add([slot.Depot,slot.Code,slot.Zone,slot.State,slot.Capacity.ToString(),lot?.Sku??"",lot?.Product??"",
                    lot?.Lot??"",lot?.Validity??"",lot?.Physical.ToString()??"",lot?.Reserved.ToString()??"",lot?.Available.ToString()??""]);
        }
        return TableCsv.Export(columns,rows);
    }
}
