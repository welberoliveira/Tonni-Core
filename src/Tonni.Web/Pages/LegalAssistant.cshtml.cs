using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Tonni.Application;

namespace Tonni.Web.Pages;

[RequestSizeLimit(LegalAssistant.Limit+512_000)]
[RequestFormLimits(MultipartBodyLengthLimit=LegalAssistant.Limit+1,MemoryBufferThreshold=LegalAssistant.Limit+1)]
public sealed class LegalAssistantModel(IServiceProvider services,IDataProtectionProvider protection) : PageModel
{
    private Access UserAccess=>services.GetRequiredService<Access>();
    public Guid Branch=>UserAccess.BranchId;
    public QuestionOptions Choices {get;private set;}=new([],[]);
    public QuestionScope Selection {get;private set;}=new(null,null);
    public QuestionContext Preview {get;private set;}=new("","");
    public string Ticket {get;private set;}="";
    public LegalTurn[] Turns {get;private set;}=[];
    public bool Ready {get;private set;}
    public string Question {get;private set;}="";
    public string? Error {get;private set;}
    public string? Notice {get;private set;}

    private LegalAssistant? Service()
    {
        Response.Headers.CacheControl="private, no-store";
        if(services.GetService<LegalAssistant>() is not {} assistant)return null;
        if(!UserAccess.Unit.Administrator || !LegalResearch.CanRead(UserAccess.Unit))throw new AccessDenied();
        Ready=assistant.Enabled;
        return assistant;
    }

    public async Task<IActionResult> OnGetAsync(CancellationToken ct)
    {
        if(Service() is not {} assistant)return NotFound();
        Choices=await assistant.OptionsAsync(ct);
        return Page();
    }

    private QuestionScope Scope(IFormCollection posted)
    {
        if(posted["filial"]!=Branch.ToString())throw new AccessDenied();
        Guid? Key(string name)=>string.IsNullOrEmpty(posted[name])?null:
            Guid.TryParseExact(posted[name],"D",out var id)?id:throw new InvalidData("Confira o cliente e o processo.");
        return new(Key("cliente"),Key("processo"));
    }

    public async Task<IActionResult> OnPostPreviaAsync(CancellationToken ct)
    {
        if(Service() is not {} assistant)return NotFound();
        var posted=await Request.ReadFormAsync(ct);
        return new JsonResult(await assistant.ContextAsync(Scope(posted),ct));
    }

    private ITimeLimitedDataProtector History()=>protection.CreateProtector("Advocacia.Duvidas.v1",
        Branch.ToString(),UserAccess.User.Id.ToString(),Selection.Client?.ToString()??"sem-cliente",
        Selection.Process?.ToString()??"sem-processo",Preview.Proof==""?"livre":Preview.Proof).ToTimeLimitedDataProtector();

    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        if(Service() is not {} assistant)return NotFound();
        var posted=await Request.ReadFormAsync(ct);
        Choices=await assistant.OptionsAsync(ct);
        Question=posted["pergunta"].ToString().Trim();
        var confirmed=posted["autorizo"]=="sim";
        try
        {
            Selection=Scope(posted);
            Preview=await assistant.ContextAsync(Selection,ct);
            if(Preview.Proof!=posted["prova"].ToString())throw new InvalidData("O contexto mudou. Confira a prévia e envie novamente.");
            if(posted["conversa"].ToString() is {Length:>0} ticket)
            {
                Turns=JsonSerializer.Deserialize<LegalTurn[]>(History().Unprotect(ticket))??[];
                Ticket=ticket;
            }
            var action=posted["acao"].ToString();
            if(action=="perguntar")
            {
                if(posted.Files.Any(f=>f.Length!=0))throw new InvalidData("Leia o anexo e revise o texto antes de enviar a pergunta.");
                var answer=await assistant.AskAsync(Selection,Preview.Proof,Question,Turns,confirmed,ct);
                Turns=[..Turns,new(Question,answer)];
                Turns=Turns.TakeLast(3).ToArray();
                Ticket=History().Protect(JsonSerializer.Serialize(Turns),TimeSpan.FromMinutes(30));
                Question="";
            }
            else if(action is "ler" or "transcrever")
            {
                if(!confirmed)throw new InvalidData("Autorize o processamento local do material.");
                var files=posted.Files.Where(f=>f.Length>0).ToArray();
                if(files.Length!=1 || files[0].Length>LegalAssistant.Limit)
                    throw new InvalidData("Escolha apenas um arquivo de até 4 MiB.");
                var file=files[0];
                using var buffer=new MemoryStream();
                await file.CopyToAsync(buffer,ct);
                var text=await assistant.ExtractAsync(new("anexo",file.FileName,buffer.ToArray()),action=="transcrever",confirmed,ct);
                if(Question.Length+text.Length+2>8000)throw new InvalidData("Reduza a pergunta ou o material para caberem em 8.000 caracteres.");
                Question=(Question+"\n\n"+text).Trim();
                Notice=action=="transcrever"?"Transcrição local concluída. Confira o texto antes de perguntar.":
                    "Leitura local concluída. Confira o texto antes de perguntar.";
            }
            else return BadRequest();
        }
        catch(CryptographicException){ Error="Conversa expirada ou contexto alterado. Inicie uma nova conversa.";Response.StatusCode=400; }
        catch(InvalidData ex){Error=ex.Message;Response.StatusCode=400;}
        catch(ExternalUnavailable ex){Error=ex.Message;Response.StatusCode=503;}
        return Page();
    }
}
