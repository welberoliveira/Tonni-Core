using System.Globalization;
using System.IO.Compression;
using System.Text;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Infrastructure;
using Tonni.Modules;
using Xunit;
using static Tonni.Application.AccountingInvitations;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    private static Task<Guid> BookNote(ExpansionDirectory d,string firm,string amount="28.15",string day="2026-11-03") =>
        AddExpanded(d,"fiscal",("nome","Compra "+Fresh()),("documento",Fresh()),("empresa",firm),("data",day),
            ("tipo","Entrada"),("valor",amount));

    private static Task<Guid> BookAccount(ExpansionDirectory d,string nature) =>
        AddExpanded(d,"contas",("nome",nature+" "+Fresh()),("codigo",Fresh()),("natureza",nature));

    private static Task<Guid> FiscalFirm(ExpansionDirectory d,string cnpj) =>
        AddExpanded(d,"empresas",("nome","Fiscal "+Fresh()),("regime","Lucro Real"),("cnpj",cnpj));

    [Fact]
    public async Task ExpansionFiscalJournalPostsOnceReconcilesReversalAndReopensOnlyItsOwnNote()
    {
        await using var db=AccountingDb();
        await using var tx=await db.Database.BeginTransactionAsync();
        var d=await Expanded(db,"contabilidade");
        var keys=new EphemeralDataProtectionProvider();
        var firm=await FirmAsync(d);
        var id=Guid.Parse(firm);
        var a=await BookNote(d,firm);
        var b=await BookNote(d,firm,"14.85");
        var debit=await BookAccount(d,"Despesa");
        var credit=await BookAccount(d,"Passivo");
        Task<AccountingView> ReadBook()=>BookAsync(d,"diario",new(firm,"2026-11-01","2026-11-30"));
        Task<FiscalBoard> Notes()=>d.FiscalNotesAsync(id,"2026-11","Entrada",null,1,ExpansionCt);
        var batch=(await Notes()).Notes.Select(n=>new FiscalSelection(n.Id,n.Version)).ToArray();
        var preview=await d.ReviewBookEntriesAsync(id,"2026-11",debit,credit,batch,keys,ExpansionCt);
        Assert.Equal(43m,preview.Notes.Sum(n=>n.Amount));
        Assert.Empty((await ReadBook()).Lines);
        var result=await d.PostBookEntriesAsync(preview.Ticket,keys,ExpansionCt);
        Assert.Equal(2,result.Count);
        Assert.Equal(result,await d.PostBookEntriesAsync(preview.Ticket,keys,ExpansionCt));
        Assert.Equal(2,(await ReadBook()).Lines.Count);
        var notes=await Notes();
        var journal=notes.Notes.Single(n=>n.Id==a).Journal!.Value;
        Assert.Equal(a.ToString(),(await d.ReadAsync("lancamentos",journal,ExpansionCt)).Fields["notaFiscal"]);
        await Assert.ThrowsAsync<ConcurrentEdit>(()=>d.ReviewBookEntriesAsync(id,"2026-11",debit,credit,batch,keys,ExpansionCt));
        await Assert.ThrowsAsync<InvalidData>(()=>d.SaveAsync("fiscal",a,new(Guid.NewGuid(),2,new()),[],ExpansionCt));
        await ActExpanded(d,"lancamentos",journal,"estornar",("motivo","Reclassificação"),("data","2026-11-06"));
        var after=await Notes();
        Assert.Null(after.Notes.Single(n=>n.Id==a).Journal);
        Assert.Equal(notes.Notes.Single(n=>n.Id==b).Journal,after.Notes.Single(n=>n.Id==b).Journal);
        Assert.Equal(3,(await ReadBook()).Lines.Count);
        Assert.Equal(result,await d.PostBookEntriesAsync(preview.Ticket,keys,ExpansionCt));
        Assert.Null((await Notes()).Notes.Single(n=>n.Id==a).Journal);
        var fresh=await d.ReviewBookEntriesAsync(id,"2026-11",debit,credit,[new(a,3)],keys,ExpansionCt);
        await d.PostBookEntriesAsync(fresh.Ticket,keys,ExpansionCt);
        Assert.Equal(4,(await ReadBook()).Lines.Count);
    }

    [Fact]
    public async Task ExpansionFiscalJournalRejectsCrossFirmDuplicatesMixedMonthsAndBadAccounts()
    {
        await using var db=AccountingDb();
        await using var tx=await db.Database.BeginTransactionAsync();
        var d=await Expanded(db,"contabilidade");
        var keys=new EphemeralDataProtectionProvider();
        var firm=await FirmAsync(d);
        var id=Guid.Parse(firm);
        var a=await BookNote(d,firm);
        var b=await BookNote(d,await FirmAsync(d));
        var c=await BookNote(d,firm,"12","2026-10-31");
        var debit=await BookAccount(d,"Despesa");
        var credit=await BookAccount(d,"Ativo");
        var group=await AddExpanded(d,"contas",("nome","Sintética "+Fresh()),("codigo",Fresh()),("natureza","Ativo"),("tipoConta","Sintética"));
        Task<FiscalBookPreview> Review(Guid dr,params FiscalSelection[] lines)=>
            d.ReviewBookEntriesAsync(id,"2026-11",dr,credit,lines,keys,ExpansionCt);
        await Assert.ThrowsAsync<InvalidData>(()=>Review(debit));
        await Assert.ThrowsAsync<InvalidData>(()=>Review(debit,new(a,1),new(a,1)));
        await Assert.ThrowsAsync<InvalidData>(()=>Review(debit,new(a,1),new(b,1)));
        await Assert.ThrowsAsync<InvalidData>(()=>Review(debit,new(a,1),new(c,1)));
        await Assert.ThrowsAsync<InvalidData>(()=>Review(credit,new FiscalSelection(a,1)));
        await Assert.ThrowsAsync<InvalidData>(()=>Review(group,new FiscalSelection(a,1)));
        Assert.Single((await d.FiscalNotesAsync(id,"2026-11",null,null,1,ExpansionCt)).Notes);
        Assert.Empty((await BookAsync(d,"diario",new(firm))).Lines);
    }

    [Fact]
    public async Task ExpansionFiscalJournalRevalidatesEntireBatchAndClosedPeriodBeforeWriting()
    {
        await using var db=AccountingDb();
        await using var tx=await db.Database.BeginTransactionAsync();
        var d=await Expanded(db,"contabilidade");
        var keys=new EphemeralDataProtectionProvider();
        var firm=await FirmAsync(d);
        var id=Guid.Parse(firm);
        var a=await BookNote(d,firm);
        var b=await BookNote(d,firm);
        var debit=await BookAccount(d,"Despesa");
        var credit=await BookAccount(d,"Ativo");
        var ticket=(await d.ReviewBookEntriesAsync(id,"2026-11",debit,credit,[new(a,1),new(b,1)],keys,ExpansionCt)).Ticket;
        Task Post()=>d.PostBookEntriesAsync(ticket,keys,ExpansionCt);
        var period=await AddExpanded(d,"fechamentos",("nome",Fresh()),("empresa",firm),("competencia","2026-11"));
        await ActExpanded(d,"fechamentos",period,"fechar");
        await Assert.ThrowsAsync<InvalidData>(Post);
        await ActExpanded(d,"fechamentos",period,"reabrir",("motivo","Ajuste de lançamento"));
        var fields=(await d.ReadAsync("fiscal",b,ExpansionCt)).Fields;
        fields["valor"]="72.30";
        await d.SaveAsync("fiscal",b,new(Guid.NewGuid(),1,fields),[],ExpansionCt);
        await Assert.ThrowsAsync<ConcurrentEdit>(Post);
        Assert.Empty((await BookAsync(d,"diario",new(firm))).Lines);
        Assert.DoesNotContain("lancamentoFiscal",(await d.ReadAsync("fiscal",a,ExpansionCt)).Fields.Keys);
    }

    [Fact]
    public async Task ExpansionFiscalJournalChecksBranchSealedPreviewAndAccountChanges()
    {
        await using var db=AccountingDb();
        await using var tx=await db.Database.BeginTransactionAsync();
        var admin=await SignIn(db,"admin");
        var branch=admin.Units.First(u=>u.CompanyId==admin.CompanyId && u.BranchId!=admin.BranchId);
        var app=Products.Find("contabilidade")!;
        var d=new ExpansionDirectory(db,admin,app,new(null,0,false));
        var keys=new EphemeralDataProtectionProvider();
        var firm=await FirmAsync(d);
        var item=await BookNote(d,firm);
        var debit=await BookAccount(d,"Despesa");
        var credit=await BookAccount(d,"Ativo");
        var preview=await d.ReviewBookEntriesAsync(Guid.Parse(firm),"2026-11",debit,credit,[new(item,1)],keys,ExpansionCt);
        await Assert.ThrowsAsync<InvalidData>(()=>d.PostBookEntriesAsync("abc"+preview.Ticket,keys,ExpansionCt));
        var values=(await d.ReadAsync("contas",debit,ExpansionCt)).Fields;
        values["nome"]="Alterada "+Fresh();
        await d.SaveAsync("contas",debit,new(Guid.NewGuid(),1,values),[],ExpansionCt);
        await Assert.ThrowsAsync<ConcurrentEdit>(()=>d.PostBookEntriesAsync(preview.Ticket,keys,ExpansionCt));
        var elsewhere=new ExpansionDirectory(db,await SignIn(db,"admin",admin.CompanyId,branch.BranchId),app,new(null,0,false));
        await Assert.ThrowsAsync<InvalidData>(()=>elsewhere.PostBookEntriesAsync(preview.Ticket,keys,ExpansionCt));
        await Assert.ThrowsAsync<MissingRecord>(()=>elsewhere.FiscalNotesAsync(Guid.Parse(firm),"2026-11",null,null,1,ExpansionCt));
        var restricted=new ExpansionDirectory(db,await SignIn(db,"tecnico"),app,new(null,0,false));
        await Assert.ThrowsAsync<AccessDenied>(()=>restricted.FiscalNotesAsync(null,null,null,null,1,ExpansionCt));
    }

    [Fact]
    public async Task ExpansionFiscalJournalScopesSignedXmlAndRejectsDuplicatesAndTestFiles()
    {
        await using var db=AccountingDb();
        await using var tx=await db.Database.BeginTransactionAsync();
        var d=await Expanded(db,"contabilidade");
        var recipient=await FiscalFirm(d,NfeRecipientTaxId);
        var sender=await FiscalFirm(d,NfeIssuerTaxId);
        var other=await FiscalFirm(d,"11111111000111");
        var (key,file)=InboundExample(Fresh());
        var operation=Guid.NewGuid();
        Task<Guid> Save(Guid firm,ExpansionUpload input)=>d.ImportBookXmlAsync(Guid.NewGuid(),firm,input,ExpansionCt);
        await Assert.ThrowsAsync<InvalidData>(()=>Save(other,file));
        await Assert.ThrowsAsync<InvalidData>(()=>Save(recipient,InboundExample(Fresh(),"2").Upload));
        await Assert.ThrowsAsync<InvalidData>(()=>Save(recipient,file with {Content="<xml/>"u8.ToArray()}));
        var changed=Encoding.UTF8.GetString(file.Content).Replace("Produto ficticio","Produto trocado");
        await Assert.ThrowsAsync<InvalidData>(()=>Save(recipient,file with {Content=Encoding.UTF8.GetBytes(changed)}));
        var original=await d.ImportBookXmlAsync(operation,recipient,file,ExpansionCt);
        Assert.Equal(original,await d.ImportBookXmlAsync(operation,recipient,file,ExpansionCt));
        await Assert.ThrowsAsync<InvalidData>(()=>Save(recipient,file));
        var note=await d.ReadAsync("fiscal",original,ExpansionCt);
        Assert.Equal("Entrada",note.Fields["tipo"]);
        Assert.Equal(key,note.Fields["chaveNfe"]);
        Assert.Equal(file.Content,(await d.DownloadAsync("fiscal",original,Assert.Single(note.Attachments).Id,ExpansionCt)).Data);
        await Assert.ThrowsAsync<InvalidData>(()=>AddExpanded(d,"fiscal",("empresa",recipient.ToString()),("nome","Manual"),
            ("documento",key),("tipo","Entrada"),("data","2026-11-01"),("valor","40")));
        var outgoing=await Save(sender,file);
        Assert.Equal("Saída",(await d.ReadAsync("fiscal",outgoing,ExpansionCt)).Fields["tipo"]);
        await Assert.ThrowsAsync<InvalidData>(()=>d.SaveAsync("empresas",recipient,new(Guid.NewGuid(),1,new(){
            ["nome"]="Troca",["cnpj"]=NfeIssuerTaxId,["regime"]="Lucro Real"}),[],ExpansionCt));
        if(Environment.GetEnvironmentVariable("TONNI_TEST_INVOICE_FIXTURES")=="1" &&
            Environment.GetEnvironmentVariable("TONNI_TEST_WORK") is {Length:>0} home)
            await File.WriteAllBytesAsync(Path.Combine(home,"diario-nfe.xml"),file.Content,ExpansionCt);
    }

    [Fact]
    public async Task ExpansionFiscalJournalSharesOnlyAuthorizedOriginalsForMonthUntilRevocation()
    {
        await using var db=AccountingDb();
        await using var tx=await db.Database.BeginTransactionAsync();
        var d=await Expanded(db,"contabilidade");
        var firm=await FiscalFirm(d,NfeRecipientTaxId);
        var other=await FiscalFirm(d,NfeIssuerTaxId);
        var (key,file)=InboundExample(Fresh());
        await d.ImportBookXmlAsync(Guid.NewGuid(),firm,file,ExpansionCt);
        await d.ImportBookXmlAsync(Guid.NewGuid(),other,InboundExample(Fresh()).Upload,ExpansionCt);
        var email="livros@tonni.test";
        Task<Guid> Invite(string target,string grant)=>AddExpanded(d,AccountingInvitations.Key,("empresa",firm.ToString()),
            ("nome",Fresh()),("email",email),("destino",target),("validade","2099-01-01"),("consulta",grant),("xmls","true"));
        await Assert.ThrowsAsync<InvalidData>(()=>Invite("Empresa cliente","true"));
        await Assert.ThrowsAsync<InvalidData>(()=>Invite("Contador","false"));
        var invite=await Invite("Contador","true");
        await ActExpanded(d,AccountingInvitations.Key,invite,"emitir-convite");
        var token=await TicketAsync(d,invite,ExpansionCt);
        var download=new OfficeInviteInput("baixar-xml",Email:email,Month:DateTime.Today.ToString("yyyy-MM",CultureInfo.InvariantCulture));
        Task<OfficePortal?> Visit(OfficeInviteInput input)=>VisitAsync(db,token,input,ExpansionCt);
        Assert.Null((await Visit(download))!.XmlArchive);
        Assert.True((await Visit(new("aceitar","Contador autorizado")))!.AllowXml);
        await Assert.ThrowsAsync<InvalidData>(()=>Visit(download with {Email="outro@tonni.test"}));
        await Assert.ThrowsAsync<InvalidData>(()=>Visit(download with {Month="2001-07"}));
        var bytes=(await Visit(download))!.XmlArchive;
        Assert.NotNull(bytes);
        using var zip=new ZipArchive(new MemoryStream(bytes));
        var entry=Assert.Single(zip.Entries);
        Assert.Equal(key+".xml",entry.Name);
        await using var stream=entry.Open();
        using var copy=new MemoryStream();
        await stream.CopyToAsync(copy,ExpansionCt);
        Assert.Equal(file.Content,copy.ToArray());
        await ActExpanded(d,AccountingInvitations.Key,invite,"revogar-convite",("motivo","Fim do acesso"));
        Assert.Null(await Visit(download));
    }

    [Fact]
    public async Task ExpansionFiscalJournalCalculatesReadinessAndMonthlyPrioritiesByCompany()
    {
        await using var db=AccountingDb();
        await using var tx=await db.Database.BeginTransactionAsync();
        var d=await Expanded(db,"contabilidade");
        var name="Indústria "+Fresh();
        var firm=await AddExpanded(d,"empresas",("nome",name),("regime","Lucro Real"),("cnpj",NfeRecipientTaxId),
            ("municipal","230"),("cep","13000-001"),("logradouro","Rua comercial"),("numero","1"),("bairro","Centro"),
            ("cidade","Campinas"),("uf","SP"),("certificadoA1","Ativo"),("validadeA1","2099-01-31"));
        var company=firm.ToString();
        async Task<FiscalCompany> Check(string view)=>Assert.Single((await ExpansionAccountingViews.PortfolioAsync(
            d,view,"2024-04",name,null,1,ExpansionCt)).Companies);
        Assert.Empty((await Check(FiscalBooks.Setup)).Missing);
        var line=await BookNote(d,company,"55","2024-04-01");
        await BookNote(d,company,"7","2024-05-01");
        var initial=await Check(FiscalBooks.Health);
        Assert.Equal(1,initial.Pending);
        Assert.Equal("Atenção",initial.Situation);
        var keys=new EphemeralDataProtectionProvider();
        var preview=await d.ReviewBookEntriesAsync(firm,"2024-04",await BookAccount(d,"Despesa"),await BookAccount(d,"Ativo"),
            [new(line,1)],keys,ExpansionCt);
        await d.PostBookEntriesAsync(preview.Ticket,keys,ExpansionCt);
        var posted=await Check(FiscalBooks.Health);
        Assert.Equal(-55m,posted.Result);
        Assert.Equal("Em dia",posted.Situation);
        Assert.Equal(0,posted.Pending);
        await AddExpanded(d,"obrigacoes",("nome",Fresh()),("empresa",company),("competencia","2024-04"),("data","2024-04-10"));
        var late=await Check(FiscalBooks.Health);
        Assert.Equal("Crítico",late.Situation);
        Assert.Equal(80,late.Score);
        var fields=(await d.ReadAsync("empresas",firm,ExpansionCt)).Fields;
        fields["validadeA1"]="2024-03-31";
        await d.SaveAsync("empresas",firm,new(Guid.NewGuid(),1,fields),[],ExpansionCt);
        Assert.Contains("A1 ativo com validade vigente",(await Check(FiscalBooks.Setup)).Missing);
    }
}
