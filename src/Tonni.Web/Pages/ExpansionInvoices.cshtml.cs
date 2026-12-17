using Microsoft.AspNetCore.Mvc;
using Tonni.Application;
using Tonni.Modules;

namespace Tonni.Web.Pages;

public sealed partial class ExpansionModel
{
    public WarehouseTrace? Trace {get;private set;}
    public InvoiceList? Invoices {get;private set;}
    public InvoiceReview? Invoice {get;private set;}
    public string? InvoiceError {get;private set;}
    public ExpansionInput? InvoiceForm {get;private set;}
    public string InvoiceValue(int index,string key,string fallback="")
    {
        var rows=InvoiceForm?.Grids?.GetValueOrDefault("itens");
        return rows!=null && index<rows.Count?rows[index].GetValueOrDefault(key)??fallback:fallback;
    }

    private async Task<IActionResult> LoadInvoicesAsync(ExpansionDirectory d,Guid? id,CancellationToken ct)
    {
        Logistics=true;
        Resource=d.Resolve(WarehouseInvoice.Key);
        if(id is Guid note)
        {
            Invoice=await d.ReviewInvoiceAsync(note,ct);
            return Page();
        }
        var query=Request.Query;
        var path=Request.PathBase+"/gestao/"+WarehouseInvoice.Key;
        if(query.ContainsKey("chave"))
        {
            try { return LocalRedirect(path+"/"+await d.FindInvoiceAsync(query["chave"],ct)); }
            catch(InvalidData error) { InvoiceError=error.Message; }
        }
        Depositors=await d.OptionsAsync(d.Resolve("recebimento").Fields.Single(f=>f.Key=="depositante"),ct);
        int.TryParse(query["p"],out var number);
        int.TryParse(query["limite"],out var size);
        Invoices=await d.InvoicesAsync(query["q"],query["situacao"],number,size,ct);
        return Page();
    }

    public async Task<IActionResult> OnPostNotaAsync(string resource,Guid? id,string modo,CancellationToken ct)
    {
        if(resource!=WarehouseInvoice.Key || services.GetService<Product>()?.Slug!="logistica")return NotFound();
        var d=services.GetRequiredService<ExpansionDirectory>();
        d.Resolve(WarehouseInvoice.Key);
        var path=Request.PathBase+"/gestao/"+WarehouseInvoice.Key;
        try
        {
            var (input,uploads)=await ExpansionForms.ReadAsync(Request,services.GetRequiredService<Access>(),ct);
            InvoiceForm=input;
            if(modo=="importar" && !id.HasValue)
            {
                if(uploads.Length!=1 || input.Version!=0 || !Guid.TryParse(input.Fields?.GetValueOrDefault("depositante"),out var owner))
                    throw new InvalidData("Selecione o depositante e um único arquivo XML.");
                var note=await d.UploadInvoiceAsync(input.Operation,owner,uploads[0],ct);
                TempData["ExpansionNotice"]="Arquivo conferido. Revise os produtos antes de liberar a contagem.";
                return LocalRedirect(path+"/"+note);
            }
            if(!id.HasValue || uploads.Length!=0)throw new InvalidData("Confira a operação solicitada.");
            await d.ProcessInvoiceAsync(id.Value,modo,input,ct);
            TempData["ExpansionNotice"]=modo switch
            {
                "reprocessar"=>"XML original conferido novamente. Revise os vínculos sugeridos.",
                "descartar"=>"Importação descartada. O estoque foi preservado.",
                _=>"Entrada liberada para conferência cega. O estoque será lançado após a aprovação."
            };
            return LocalRedirect(modo=="descartar"?path:path+"/"+id.Value);
        }
        catch(InvalidData error)
        {
            InvoiceError=error.Message;
            return await LoadInvoicesAsync(d,id,ct);
        }
    }
}
