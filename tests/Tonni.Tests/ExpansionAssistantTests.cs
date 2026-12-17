using Tonni.Application;
using Tonni.Infrastructure;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    private sealed class LegalLocalStub:ILegalReader
    {
        public bool Ready {get;init;}=true;
        internal int Calls;
        public string? Context {get;private set;}
        public Task<string> ReadAsync(LegalFile file,bool audio,CancellationToken ct)
        {
            Calls++;
            return Task.FromResult(audio?"Transcrição":"Leitura");
        }
        public Task<string> AnswerAsync(string question,string context,LegalTurn[] previous,CancellationToken ct)
        {
            Calls++;
            Context=context;
            return Task.FromResult("Rascunho local");
        }
    }

    private static LegalAssistant Assistant(ExpansionDirectory d,ILegalReader reader,bool requireScanner=false)=>
        new(d,reader,new FileVerification(null,0,requireScanner));

    [Fact]
    public async Task ExpansionAssistantChecksConsentContextAndScope()
    {
        await using var db=Open("advocacia");
        await using var tx=await db.Database.BeginTransactionAsync();
        var d=await Expanded(db,"advocacia");
        var tag=Fresh();
        var (client,process)=await VehicleCaseAsync(d,"Cliente "+tag);
        var (second,_)=await LawCase(d,Fresh());
        var mock=new LegalLocalStub();
        var assistant=Assistant(d,mock);
        var selected=new QuestionScope(client,process);
        Assert.Equal("",(await assistant.ContextAsync(new(null,null),ExpansionCt)).Summary);
        Assert.DoesNotContain("Tribunal",(await assistant.ContextAsync(new(client,null),ExpansionCt)).Summary);
        await Assert.ThrowsAsync<InvalidData>(()=>assistant.ContextAsync(new(null,process),ExpansionCt));
        await Assert.ThrowsAsync<InvalidData>(()=>assistant.ContextAsync(new(second,process),ExpansionCt));
        var preview=await assistant.ContextAsync(selected,ExpansionCt);
        Assert.Contains(tag,preview.Summary);
        Assert.DoesNotContain(TestDocument,preview.Summary);
        Assert.DoesNotContain(client.ToString(),preview.Summary);
        await Assert.ThrowsAsync<InvalidData>(()=>assistant.AskAsync(selected,preview.Proof,"Pergunta",[],false,ExpansionCt));
        await Assert.ThrowsAsync<InvalidData>(()=>assistant.AskAsync(selected,"","Pergunta",[],true,ExpansionCt));
        Assert.Equal(0,mock.Calls);
        await assistant.AskAsync(selected,preview.Proof,"Pergunta",[],true,ExpansionCt);
        Assert.Equal(preview.Summary,mock.Context);
    }

    [Fact]
    public async Task ExpansionAssistantWithdrawsStalePreviewAndOmitsPrivateNarratives()
    {
        await using var db=Open("advocacia");
        await using var tx=await db.Database.BeginTransactionAsync();
        var d=await Expanded(db,"advocacia");
        var (client,process)=await LawCase(d,Fresh());
        var mock=new LegalLocalStub();
        var assistant=Assistant(d,mock);
        var scope=new QuestionScope(client,process);
        var before=await assistant.ContextAsync(scope,ExpansionCt);
        await AddExpanded(d,"publicacoes",("nome","Publicação posterior"),("processo",process.ToString()),
            ("data","2026-01-02"),("texto","Não incluir relato na prévia"));
        var current=await assistant.ContextAsync(scope,ExpansionCt);
        Assert.NotEqual(before.Proof,current.Proof);
        Assert.Contains("Publicação posterior",current.Summary);
        Assert.DoesNotContain("Não incluir relato",current.Summary);
        await Assert.ThrowsAsync<InvalidData>(()=>assistant.AskAsync(scope,before.Proof,"Pergunta",[],true,ExpansionCt));
        Assert.Equal(0,mock.Calls);
    }

    [Fact]
    public async Task ExpansionAssistantDeclinesOtherOfficeAndStaff()
    {
        await using var db=Open("advocacia");
        await using var tx=await db.Database.BeginTransactionAsync();
        var owner=await SignIn(db,"admin");
        var other=owner.Units.First(u=>u.CompanyId==owner.CompanyId && u.BranchId!=owner.BranchId);
        ExpansionDirectory Unit(Access a)=>new(db,a,Products.Find("advocacia")!,new(null,0,false));
        var (client,process)=await LawCase(Unit(owner),Fresh());
        var mock=new LegalLocalStub();
        var branch=Assistant(Unit(await SignIn(db,"admin",other.CompanyId,other.BranchId)),mock);
        await Assert.ThrowsAsync<MissingRecord>(()=>branch.ContextAsync(new(client,process),ExpansionCt));
        Assert.DoesNotContain((await branch.OptionsAsync(ExpansionCt)).Clients,x=>x.Value==client.ToString());
        var staff=Assistant(Unit(await SignIn(db,"tecnico")),mock);
        await Assert.ThrowsAsync<AccessDenied>(()=>staff.OptionsAsync(ExpansionCt));
        await Assert.ThrowsAsync<AccessDenied>(()=>staff.AskAsync(new(null,null),"","Pergunta",[],true,ExpansionCt));
        Assert.Equal(0,mock.Calls);
    }

    [Fact]
    public async Task ExpansionAssistantSeparatesTranscriptionChecksAndReadOnlyQuestions()
    {
        await using var db=Open("advocacia");
        var d=await Expanded(db,"advocacia");
        var mock=new LegalLocalStub();
        var assistant=Assistant(d,mock);
        var file=new ExpansionUpload("file","exemplo.txt","Texto para revisar."u8.ToArray());
        Assert.Equal("Leitura",await assistant.ExtractAsync(file,false,true,ExpansionCt));
        Assert.Null(mock.Context);
        var wave=new ExpansionUpload("audio","exemplo.wav","RIFF1234WAVE"u8.ToArray());
        Assert.Equal("Transcrição",await assistant.ExtractAsync(wave,true,true,ExpansionCt));
        Assert.Null(mock.Context);
        await Assert.ThrowsAsync<InvalidData>(()=>assistant.ExtractAsync(wave,false,true,ExpansionCt));
        await Assert.ThrowsAsync<InvalidData>(()=>assistant.ExtractAsync(file,true,true,ExpansionCt));
        Assert.Equal(2,mock.Calls);
    }

    [Fact]
    public async Task ExpansionAssistantChecksFilesAndScannerBeforeReading()
    {
        await using var db=Open("advocacia");
        var d=await Expanded(db,"advocacia");
        var mock=new LegalLocalStub();
        var assistant=Assistant(d,mock);
        var file=new ExpansionUpload("file","exemplo.txt","Texto de teste."u8.ToArray());
        foreach(var bad in new[]{file with{Name="falso.pdf"},file with{Name="falso.png"},file with{Name="falso.docx"},
            file with{Name="programa.exe"},file with{Content=[]},file with{Content=new byte[LegalAssistant.Limit+1]}})
            await Assert.ThrowsAsync<InvalidData>(()=>assistant.ExtractAsync(bad,false,true,ExpansionCt));
        await Assert.ThrowsAsync<InvalidData>(()=>assistant.ExtractAsync(file,false,false,ExpansionCt));
        await Assert.ThrowsAsync<InvalidData>(()=>Assistant(d,mock,true).ExtractAsync(file,false,true,ExpansionCt));
        Assert.Equal(0,mock.Calls);
    }

    [Fact]
    public async Task ExpansionAssistantNoFakeAnswerWithoutLocalModels()
    {
        await using var db=Open("advocacia");
        var d=await Expanded(db,"advocacia");
        var assistant=Assistant(d,new LocalLegalReader(null));
        Assert.False(assistant.Enabled);
        await Assert.ThrowsAsync<InvalidData>(()=>assistant.AskAsync(new(null,null),"","Alguma dúvida",[],true,ExpansionCt));
        await Assert.ThrowsAsync<InvalidData>(()=>assistant.ExtractAsync(new("file","teste.txt",[65]),false,true,ExpansionCt));
    }
}
