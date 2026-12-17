using System.IO.Compression;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;
using static Tonni.Application.ExpansionDirectory;

namespace Tonni.Application;

public sealed record QuestionScope(Guid? Client,Guid? Process);
public sealed record QuestionContext(string Summary,string Proof);
public sealed record QuestionOptions(ExpansionOption[] Clients,ResearchMatter[] Processes);

public sealed class LegalAssistant(ExpansionDirectory d,ILegalReader reader,FileVerification verification)
{
    public const int Limit=4*1024*1024;
    public bool Enabled=>reader.Ready;

    private void Access()
    {
        if(d.Slug!="advocacia" || !LegalResearch.CanRead(d.Access.Unit) || !d.Access.Unit.Administrator)throw new AccessDenied();
        d.Resolve("clientes");
        d.Resolve("processos");
    }

    public async Task<QuestionOptions> OptionsAsync(CancellationToken ct)
    {
        Access();
        var clients=(await d.Scope("clientes").AsNoTracking().Where(r=>!r.Archived).OrderBy(r=>r.Name)
            .Select(r=>new{r.Id,r.Name}).ToArrayAsync(ct)).ToDictionary(c=>c.Id.ToString());
        var matters=new List<ResearchMatter>();
        foreach(var row in await d.Scope("processos").AsNoTracking().Where(r=>!r.Archived).OrderBy(r=>r.Name).ToListAsync(ct))
        {
            if(clients.TryGetValue(Read(row)["cliente"],out var owner))
                matters.Add(new(row.Id,row.Name,"",new(owner.Id,owner.Name,null)));
        }
        return new(clients.Select(x=>new ExpansionOption(x.Key,x.Value.Name)).ToArray(),matters.ToArray());
    }

    public async Task<QuestionContext> ContextAsync(QuestionScope selection,CancellationToken ct)
    {
        Access();
        if(selection.Client==null)
        {
            if(selection.Process!=null)throw new InvalidData("Selecione o cliente do processo.");
            return new("","");
        }
        var client=await d.GetAsync("clientes",selection.Client.Value,ct);
        var lines=new List<string>{"Cliente · "+client.Name};
        if(selection.Process is Guid id)
        {
            var process=await d.GetAsync("processos",id,ct);
            var data=Read(process);
            if(data["cliente"]!=client.Id.ToString())throw new InvalidData("O processo selecionado pertence a outro cliente.");
            lines.Add("Processo · "+process.Name);
            foreach(var (field,label) in new[]{("classe","Classe"),("fase","Fase"),("tribunal","Tribunal")})
                if(data.TryGetValue(field,out var value))lines.Add(label+" · "+value);
            foreach(var key in new[]{"publicacoes","agenda"})
            {
                d.Resolve(key);
                var related=await d.Scope(key).AsNoTracking().Where(r=>!r.Archived && r.Data.Contains(id.ToString())).ToArrayAsync(ct);
                foreach(var item in related.Select(r=>(Row:r,Data:Read(r))).Where(v=>v.Data.GetValueOrDefault("processo")==id.ToString())
                    .OrderByDescending(v=>v.Data.GetValueOrDefault("data")).ThenBy(v=>v.Row.Id).Take(3))
                    lines.Add((key=="agenda"?"Agenda":"Publicação")+" · "+item.Data.GetValueOrDefault("data")+" · "+item.Row.Name+" · "+item.Row.State);
            }
        }
        var summary=string.Join("\n",lines);
        var proof=string.Join("|",d.Access.BranchId,d.Access.User.Id,selection.Client,selection.Process,summary);
        return new(summary,Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(proof))));
    }

    private void RequireConsent(bool confirmed)
    {
        Access();
        if(!Enabled)throw new InvalidData("O assistente não está habilitado para a filial.");
        if(!confirmed)throw new InvalidData("Confira o conteúdo e autorize o processamento local.");
    }

    public async Task<string> AskAsync(QuestionScope scope,string proof,string question,LegalTurn[] previous,
        bool confirmed,CancellationToken ct)
    {
        RequireConsent(confirmed);
        var prompt=question.Trim();
        if(prompt.Length is 0 or >8000 || previous.Length>3)throw new InvalidData("Digite a dúvida com até 8.000 caracteres.");
        var selected=await ContextAsync(scope,ct);
        if(selected.Proof!=proof)throw new InvalidData("O contexto mudou. Confira a nova prévia antes de enviar.");
        return await reader.AnswerAsync(prompt,selected.Summary,previous,ct);
    }

    public async Task<string> ExtractAsync(ExpansionUpload file,bool audio,bool confirmed,CancellationToken ct)
    {
        RequireConsent(confirmed);
        return await reader.ReadAsync(await ValidateAsync(file,audio,ct),audio,ct);
    }

    private async Task<LegalFile> ValidateAsync(ExpansionUpload file,bool audio,CancellationToken ct)
    {
        var bytes=file.Content;
        if(bytes.Length is 0 or >Limit)throw new InvalidData("O anexo precisa ter conteúdo e até 4 MiB.");
        var extension=Path.GetExtension(file.Name).ToLowerInvariant();
        var type=audio?AudioType(extension,bytes):DocumentType(extension,bytes);
        if(type==null)throw new InvalidData("Confira o formato e o conteúdo do arquivo para a ação escolhida.");
        try
        {
            if(!await verification.CleanAsync(bytes,ct))throw new InvalidData("Não foi possível liberar o anexo para análise.");
        }
        catch(Exception ex) when(ex is IOException or SocketException || ex is OperationCanceledException && !ct.IsCancellationRequested)
        {throw new ExternalUnavailable("A verificação do anexo está indisponível. Tente novamente.");}
        return new(extension,type,bytes);
    }

    private static string? DocumentType(string ext,byte[] bytes)
    {
        if(ext is ".pdf" or ".txt" or ".jpg" or ".jpeg" or ".png" or ".webp")return FileVerification.MediaType("arquivo"+ext,bytes);
        if(ext==".gif" && (bytes.AsSpan().StartsWith("GIF89a"u8)||bytes.AsSpan().StartsWith("GIF87a"u8)))return "image/gif";
        if(ext==".docx" && bytes.AsSpan().StartsWith("PK"u8))
        {
            try
            {
                using var zip=new ZipArchive(new MemoryStream(bytes),ZipArchiveMode.Read);
                if(zip.Entries.Count<=512 && zip.GetEntry("word/document.xml")!=null && zip.GetEntry("[Content_Types].xml")!=null
                    && !zip.Entries.Any(e=>e.Length is <0 or >16_777_216 || e.Name.EndsWith(".bin",StringComparison.OrdinalIgnoreCase))
                    && zip.Entries.Sum(e=>e.Length)<32_000_000)
                    return "application/vnd.openxmlformats-officedocument.wordprocessingml.document";
            }
            catch(InvalidDataException){return null;}
        }
        return null;
    }

    private static string? AudioType(string ext,ReadOnlySpan<byte> bytes)=>ext switch
    {
        ".mp3" or ".mpeg" when bytes.StartsWith("ID3"u8) || bytes.Length>2 && bytes[0]==255 && (bytes[1]&0xe6)==0xe2=>"audio/mpeg",
        ".aac" when bytes.Length>2 && bytes[0]==255 && (bytes[1]&0xf6)==0xf0=>"audio/aac",
        ".m4a" when bytes.Length>=12 && bytes[4..].StartsWith("ftyp"u8)=>"audio/mp4",
        ".wav" when bytes.Length>=12 && bytes.StartsWith("RIFF"u8) && bytes[8..].StartsWith("WAVE"u8)=>"audio/wav",
        ".ogg" when bytes.StartsWith("OggS"u8)=>"audio/ogg",
        ".flac" when bytes.StartsWith("fLaC"u8)=>"audio/flac",
        ".webm" when bytes.StartsWith(new byte[]{26,69,223,163})=>"audio/webm",
        _=>null
    };
}
