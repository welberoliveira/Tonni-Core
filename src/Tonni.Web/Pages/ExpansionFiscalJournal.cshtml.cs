using System.Globalization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Mvc;
using Tonni.Application;
using Tonni.Modules;

namespace Tonni.Web.Pages;

public sealed partial class ExpansionModel
{
    public FiscalBoard? FiscalBoard {get;private set;}
    public FiscalBookPreview? FiscalPreview {get;private set;}
    public FiscalPortfolio? FiscalPortfolio {get;private set;}
    public string? FiscalError {get;private set;}
    public Guid FiscalCredit {get;private set;}
    public Guid FiscalDebit {get;private set;}
    public HashSet<Guid> FiscalSelected {get;private set;}=[];
    public string JournalUrl(string key,Guid company,string month)
    {
        var day=DateOnly.ParseExact(month+"-01","yyyy-MM-dd",CultureInfo.InvariantCulture);
        var end=day.AddDays(DateTime.DaysInMonth(day.Year,day.Month)-1);
        return Request.PathBase+"/gestao/"+key+"?empresa="+company+"&inicio="+month+"-01&fim="+end.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture);
    }

    private async Task<IActionResult> LoadFiscalAsync(ExpansionDirectory directory,string key,CancellationToken ct)
    {
        var args=Request.Query;
        int.TryParse(args["pagina"],out var page);
        if(key==FiscalBooks.Import)
        {
            Guid? firm=null;
            if(!string.IsNullOrWhiteSpace(args["empresa"]))
                firm=Guid.TryParse(args["empresa"],out var id)?id:throw new MissingRecord();
            FiscalBoard=await directory.FiscalNotesAsync(firm,args["mes"],args["tipo"],args["q"],page,ct);
        }
        else FiscalPortfolio=await ExpansionAccountingViews.PortfolioAsync(directory,key,args["mes"],args["q"],args["situacao"],page,ct);
        return Page();
    }

    private static FiscalSelection FiscalChoice(string? value)
    {
        if(value?.Split('.') is not [var key,var revision] || !Guid.TryParse(key,out var id) || !int.TryParse(revision,out var version))
            throw new InvalidData("Confira a seleção de notas e recarregue a página.");
        return new(id,version);
    }

    public async Task<IActionResult> OnPostDiarioAsync(string resource,Guid company,Guid branch,Guid empresa,string mes,string modo,
        Guid debito,Guid credito,Guid operacao,string? previa,IFormFile? xml,CancellationToken ct)
    {
        if(resource!=FiscalBooks.Import || services.GetService<Product>()?.Slug!="contabilidade") return NotFound();
        var directory=services.GetRequiredService<ExpansionDirectory>();
        Resource=directory.Resolve(resource);
        Accounting=true;
        if(company!=Company || branch!=Branch) throw new ConcurrentEdit("A filial mudou. Abra novamente a lista de notas.");
        var keys=services.GetRequiredService<IDataProtectionProvider>();
        var form=await Request.ReadFormAsync(ct);
        var path=Request.PathBase+"/gestao/"+resource;
        try
        {
            if(modo=="confirmar")
            {
                var posted=await directory.PostBookEntriesAsync(previa??"",keys,ct);
                TempData["ExpansionNotice"]=posted.Count==1?"Uma nota contabilizada.":posted.Count+" notas contabilizadas.";
                return LocalRedirect(path+"?empresa="+posted.Firm+"&mes="+posted.Month);
            }
            if(empresa==Guid.Empty) throw new InvalidData("Escolha uma empresa para continuar.");
            if(modo=="xml")
            {
                if(xml==null || xml.Length is <1 or >WarehouseInvoice.Limit || form.Files.Count!=1)
                    throw new InvalidData("Selecione um único XML de NF-e com até 500 kB.");
                using var content=new MemoryStream();
                await xml.CopyToAsync(content,ct);
                var id=await directory.ImportBookXmlAsync(operacao,empresa,new("xml",xml.FileName,content.ToArray()),ct);
                var note=await directory.ReadAsync("fiscal",id,ct);
                TempData["ExpansionNotice"]="XML importado. Revise a nota e escolha as contas antes de contabilizar.";
                return LocalRedirect(path+"?empresa="+empresa+"&mes="+note.Fields["data"][..7]+"&q="+note.Fields["chaveNfe"]);
            }
            if(modo is not ("revisar" or "voltar"))throw new InvalidData("Escolha uma operação disponível.");
            var items=form["nota"].Select(FiscalChoice).ToArray();
            FiscalDebit=debito;
            FiscalCredit=credito;
            FiscalSelected=items.Select(i=>i.Id).ToHashSet();
            if(modo=="revisar")
            {
                FiscalPreview=await directory.ReviewBookEntriesAsync(empresa,mes,debito,credito,items,keys,ct);
                return Page();
            }
        }
        catch(InvalidData error){FiscalError=error.Message;}
        catch(ConcurrentEdit){FiscalError="Os dados mudaram desde a seleção. Revise as notas e as contas novamente.";}
        int.TryParse(form["pagina"],out var page);
        FiscalBoard=await directory.FiscalNotesAsync(empresa==Guid.Empty?null:empresa,mes,form["tipo"],form["q"],page,ct);
        return Page();
    }
}
