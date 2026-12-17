using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class LegalResearchModel(IServiceProvider services) : PageModel
{
    public LegalResearch Office {get;private set;}=null!;
    public Guid Branch=>services.GetRequiredService<Access>().BranchId;
    public bool Vehicles {get;private set;}
    public ResearchMatter[] Matters {get;private set;}=[];
    public ResearchHit[]? Hits {get;private set;}
    public ResearchReply? External {get;private set;}
    public VehicleReturn[] History {get;private set;}=[];
    public Guid? Client {get;private set;}
    public Guid? Process {get;private set;}
    public string? Error {get;private set;}
    public string? Notice {get;private set;}
    public string Value(string key)=>Request.HasFormContentType ? Request.Form[key].ToString() : "";

    private async Task<bool> OpenAsync(string tela,CancellationToken ct)
    {
        Response.Headers.CacheControl="private, no-store";
        if(tela is not ("terceiros" or "veiculos") || services.GetService<LegalResearch>() is not {} office)return false;
        Office=office;
        Vehicles=tela=="veiculos";
        if(Vehicles)
        {
            if(!Office.CanRegister)throw new AccessDenied();
            Matters=await Office.MattersAsync(ct);
        }
        else if(!LegalResearch.CanRead(services.GetRequiredService<Access>().Unit))throw new AccessDenied();
        return true;
    }

    public async Task<IActionResult> OnGetAsync([FromRoute]string tela,CancellationToken ct)
    {
        if(!await OpenAsync(tela,ct))return NotFound();
        if(Vehicles)History=await Office.HistoryAsync(Matters,null,null,ct);
        return Page();
    }

    public async Task<IActionResult> OnPostAsync([FromRoute]string tela,CancellationToken ct)
    {
        if(!await OpenAsync(tela,ct))return NotFound();
        await Request.ReadFormAsync(ct);
        string Get(string name)=>Value(name).Trim();
        Guid Required(string key)=>Guid.TryParseExact(Get(key),"D",out var result) && result!=Guid.Empty ? result :
            throw new InvalidData("Confira os dados da seleção e tente novamente.");
        if(Required("filial")!=Branch)throw new AccessDenied();
        Guid? matterFilter=null;
        var action=Get("acao");
        try
        {
            if(!Vehicles)
            {
                if(action=="local")Hits=await Office.SearchAsync(Get("tipo"),Get("termo"),Get("uf"),ct);
                else if(action=="fonte")External=await Office.ExternalAsync(Required("operacao"),Get("tipo"),Get("termo"),
                    Get("uf"),Get("confirmar")=="sim",ct);
                else return BadRequest();
            }
            else if(action=="retirar")
            {
                if(Get("retirada")!="sim")throw new InvalidData("Confirme a retirada do histórico.");
                await Office.WithdrawAsync(Required("registro"),ct);
                Notice="Retorno retirado do histórico. A operação foi registrada.";
            }
            else if(action=="filtrar")
            {
                if(Get("cliente")!="")
                {
                    Client=Required("cliente");
                    if(!Matters.Any(m=>m.Client.Id==Client))throw new MissingRecord();
                }
            }
            else if(action=="consultar")
            {
                Process=Required("processo");
                var mode=Get("modo");
                var result=await Office.ConsultAsync(new(Required("operacao"),Process.Value,Get("documento"),mode,
                    Get("confirmar")=="sim",Get("origem"),Get("protocolo"),Get("data"),Get("veiculos"),Get("vazio")=="sim"),ct);
                Client=Matters.Single(m=>m.Id==Process).Client.Id;
                matterFilter=Process;
                Notice=result!=null ? "Retorno registrado no histórico deste processo." : "Histórico do processo selecionado.";
            }
            else return BadRequest();
        }
        catch(InvalidData ex){ Error=ex.Message; Response.StatusCode=400; }
        catch(ExternalUnavailable ex){ Error=ex.Message; Response.StatusCode=503; }
        if(Vehicles)History=await Office.HistoryAsync(Matters,Client,matterFilter,ct);
        return Page();
    }
}
