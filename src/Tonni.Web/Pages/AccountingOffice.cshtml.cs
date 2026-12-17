using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Mvc;
using Tonni.Application;
using Tonni.Modules;

namespace Tonni.Web.Pages;

public sealed partial class ExpansionModel
{
    public string? OfficeTicket {get;private set;}
    public OfficeSearch? BooksFilter {get;private set;}
    public OfficePreferences BookPreferences {get;private set;}=OfficePreferences.Standard;
    public IReadOnlyList<ExpansionOption> OfficeCompanies {get;private set;}=[];
    public OfficeBackupReview? BackupReview {get;private set;}
    public string? BackupError {get;private set;}
    public bool CanOpenBook(string key)
    {
        var d=services.GetRequiredService<ExpansionDirectory>();
        return d.Module.Resource(key) is {} page && ExpansionDirectory.MayRead(page,"contabilidade",services.GetRequiredService<Access>().Unit);
    }

    private async Task ConfigureOfficeAsync(ExpansionDirectory d,string key,Guid? id,CancellationToken ct)
    {
        BookPreferences=await OfficePreferences.LoadAsync(d,ct);
        if(key==AccountingInvitations.Key && id.HasValue)
            OfficeTicket=await AccountingInvitations.TicketAsync(d,id.Value,ct);
        if(OfficeSearch.Supported(key))BooksFilter=ExpansionForms.OfficeFilters(Request.Query);
        if(id==null && (BooksFilter!=null || key=="central-escritorio") && CanOpenBook("empresas"))
        {
            var field=d.Module.Resource("catalogo-contabil")!.Fields.First(f=>f.Key=="empresa");
            OfficeCompanies=await d.OptionsAsync(field,ct);
        }
    }

    public async Task<IActionResult> OnPostCopiaAsync(string resource,Guid company,Guid branch,string tarefa,IFormFile? arquivo,
        string? recibo,CancellationToken ct)
    {
        if(resource!="copias-contabeis" || services.GetService<Product>()?.Slug!="contabilidade")return NotFound();
        var d=services.GetRequiredService<ExpansionDirectory>();
        Resource=d.Resolve(resource);
        Accounting=true;
        if(company!=Company || branch!=Branch)throw new ConcurrentEdit("A filial mudou. Abra novamente a página de cópias.");
        var keys=services.GetRequiredService<IDataProtectionProvider>();
        try
        {
            if(tarefa=="gerar")
            {
                var data=await d.DownloadOfficeAsync(keys,ct);
                Response.Headers.CacheControl="private, no-store";
                return File(data,"application/octet-stream","escritorio-"+DateTime.UtcNow.ToString("yyyyMMdd-HHmmss")+".tonni");
            }
            if(tarefa=="recuperar" && !string.IsNullOrEmpty(recibo))
            {
                await d.RecoverOfficeAsync(recibo,keys,ct);
                TempData["ExpansionNotice"]="Cadastro restaurado na filial. Confira o histórico da ficha.";
                return LocalRedirect(Request.PathBase+"/gestao/"+resource);
            }
            if(tarefa!="verificar" || arquivo==null || arquivo.Length is 0 or >3145728 ||
                !arquivo.FileName.EndsWith(".tonni",StringComparison.OrdinalIgnoreCase))
                throw new InvalidData("Selecione uma cópia .tonni de até 3 MB.");
            using var stream=new MemoryStream();
            await arquivo.CopyToAsync(stream,ct);
            BackupReview=await d.InspectOfficeAsync(stream.ToArray(),keys,ct);
        }
        catch(InvalidData error){BackupError=error.Message;}
        catch(ConcurrentEdit){BackupError="O cadastro mudou desde a prévia. Verifique a cópia novamente.";}
        return Page();
    }
}
