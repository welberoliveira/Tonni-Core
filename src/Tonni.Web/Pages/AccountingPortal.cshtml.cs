using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Web.Pages;

[AllowAnonymous]
[ResponseCache(NoStore=true,Location=ResponseCacheLocation.None)]
[Microsoft.AspNetCore.RateLimiting.EnableRateLimiting("publico-expansao")]
[RequestSizeLimit(128*1024)]
public sealed class AccountingPortalModel(Product product,TonniDb db) : PageModel
{
    public string Ticket {get;private set;}="";
    public OfficePortal? Portal {get;private set;}
    public bool Unavailable {get;private set;}
    public string? Error {get;private set;}
    public string? Notice {get;private set;}
    public IActionResult OnGet()=>product.Slug=="contabilidade"?Page():NotFound();

    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        if(product.Slug!="contabilidade")return NotFound();
        var form=await Request.ReadFormAsync(ct);
        string Field(string key)=>form[key].ToString().Trim();
        Ticket=Field("acesso").Split('#')[^1];
        var action=Field("acao");
        var input=new OfficeInviteInput(action,Field("nome"),Field("assunto"),Field("texto"),
            Guid.TryParse(Field("mensagem"),out var message)?message:null,
            Guid.TryParse(Field("operacao"),out var operation)?operation:null,Field("tipo"),Field("email"),Field("mes"));
        await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.ReadCommitted,ct);
        try
        {
            Portal=await AccountingInvitations.VisitAsync(db,Ticket,input,ct);
            Notice=action switch{
                "aceitar"=>"Convite aceito.", "enviar"=>"Mensagem disponível para o escritório.",
                "ler"=>"Mensagem lida.", "responder"=>"Resposta registrada.",_=>null
            };
        }
        catch(Tonni.Application.InvalidData error)
        {
            Error=error.Message;
            Response.StatusCode=400;
            Portal=await AccountingInvitations.VisitAsync(db,Ticket,new(),ct);
        }
        if(Portal==null)
        {
            Unavailable=true;
            Response.StatusCode=404;
            return Page();
        }
        await tx.CommitAsync(ct);
        if (action=="baixar-xml" && Portal.XmlArchive is {} archive)
            return File(archive,"application/zip","notas-"+input.Month+".zip");
        if(action=="csv" && Portal.ReadReport)return File(TableCsv.Export(["Tipo","Descrição","Data","Situação","Valor"],
            Portal.Report.Select(x=>new[]{x.Type,x.Name,x.Date,x.Status,x.Amount})),"text/csv; charset=utf-8","itens-compartilhados.csv");
        return Page();
    }
}
