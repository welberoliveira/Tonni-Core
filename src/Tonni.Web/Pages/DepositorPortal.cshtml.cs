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
public sealed class DepositorPortalModel(Product product,TonniDb db,FileVerification files) : PageModel
{
    public string Ticket {get;private set;}="";
    public PortalSelection Selection {get;private set;}=new();
    public PortalOverview? Portal {get;private set;}
    public bool Unavailable {get;private set;}
    public string? Error {get;private set;}
    public PortalOrder? Draft {get;private set;}
    public bool Submitted {get;private set;}
    public IActionResult OnGet()=>product.Slug=="logistica"?Page():NotFound();
    public IActionResult OnGetModelo()=>product.Slug=="logistica"?
        File(Encoding.UTF8.GetBytes("\uFEFFreferencia;lote;data;quantidade;destinatario\r\n"),"text/csv; charset=utf-8","pedidos-portal.csv"):NotFound();

    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        if(product.Slug!="logistica")return NotFound();
        var form=await Request.ReadFormAsync(ct);
        string Field(string key)=>form[key].ToString().Trim();
        Ticket=Field("acesso").Split('#')[^1];
        var action=Field("acao");
        var section=Field("secao");
        var fresh=action=="" && Field("pagina")=="";
        Selection=new(section,Field("q"),Field("de"),Field("ate"),Field("pendentes")=="1" || fresh && section=="pedidos",
            Field("atrasados")=="1",int.TryParse(Field("pagina"),out var p)?p:1);
        await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.ReadCommitted,ct);
        try
        {
            IReadOnlyList<PortalOrder> orders=[];
            if(action=="solicitar")
            {
                Draft=new(Field("referencia"),Field("lote"),Field("data"),Field("quantidade"),Field("destinatario"));
                orders=[Draft];
            }
            if(action=="importar")
            {
                if(!await DepositorPortal.CheckAccessAsync(db,Ticket,ct))return NotFound();
                var file=form.Files.GetFile("planilha");
                if(file==null || file.Length is 0 or >98304 || !file.FileName.EndsWith(".csv",StringComparison.OrdinalIgnoreCase))
                    throw new Tonni.Application.InvalidData("Selecione uma planilha CSV de até 96 KB.");
                using var buffer=new MemoryStream();
                await file.CopyToAsync(buffer,ct);
                var content=buffer.ToArray();
                if(!await files.CleanAsync(content,ct))throw new Tonni.Application.InvalidData("A planilha não passou pela verificação de arquivos.");
                orders=await DepositorPortal.ParseAsync(content,ct);
            }
            Portal=await DepositorPortal.VisitAsync(db,Ticket,Selection,orders,action=="csv",ct);
            Submitted=orders.Count>0;
            Draft=null;
        }
        catch(Tonni.Application.InvalidData error)
        {
            Error=error.Message;
            Selection=new(section);
            Portal=await DepositorPortal.VisitAsync(db,Ticket,Selection,[],false,ct);
            Response.StatusCode=400;
        }
        if(Portal==null)
        {
            Unavailable=true;
            Response.StatusCode=404;
            return Page();
        }
        await tx.CommitAsync(ct);
        if(action=="csv" && Error==null)return File(TableCsv.Export(Portal.Columns,Portal.Rows.Select(x=>x.Cells)),
            "text/csv; charset=utf-8",Portal.Section+".csv");
        return Page();
    }
}
