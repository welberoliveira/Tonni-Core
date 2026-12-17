using System.Text;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Infrastructure;
using Tonni.Modules;
using Xunit;
using static Tonni.Application.AccountingInvitations;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    private static async Task<Guid> CreateInvitation(ExpansionDirectory d,string company,bool grant=false)
    {
        var invite=await AddExpanded(d,AccountingInvitations.Key,("empresa",company),("nome",Fresh()),("validade","2099-01-01"),
            ("email","convidado@tonni.test"),("destino","Contador"),("consulta",grant?"true":"false"));
        await ActExpanded(d,AccountingInvitations.Key,invite,"emitir-convite");
        return invite;
    }

    [Fact]
    public async Task ExpansionOfficeInvitationRequiresConsentAndKeepsCompaniesSeparate()
    {
        await using var db=AccountingDb();
        await using var tx=await db.Database.BeginTransactionAsync();
        var actor=await SignIn(db,"admin");
        var product=Products.Find("contabilidade")!;
        var d=new ExpansionDirectory(db,actor,product,new(null,0,false));
        var firm=await FirmAsync(d);
        var other=await FirmAsync(d);
        foreach(var company in new[]{firm,other})
            await AddExpanded(d,"fiscal",("empresa",company),("documento",Fresh()),("tipo","Entrada"),("nome",company),
                ("data","2026-12-04"),("valor","25"));
        var invite=await CreateInvitation(d,firm,true);
        var key=await TicketAsync(d,invite,ExpansionCt);
        Assert.NotNull(key);
        Assert.DoesNotContain("chavePortal",(await d.ReadAsync(AccountingInvitations.Key,invite,ExpansionCt)).Fields.Keys);
        Task<OfficePortal?> Visit(OfficeInviteInput input)=>VisitAsync(db,key,input,ExpansionCt);
        Assert.Empty((await Visit(new()))!.Report);
        Assert.Null(await VisitAsync(db,key+"0",new(),ExpansionCt));
        var entered=await Visit(new("aceitar","Representante"));
        Assert.Equal(firm,Assert.Single(entered!.Report).Name);
        Assert.DoesNotContain("nfe",entered.Topics.Keys);
        await Assert.ThrowsAsync<InvalidData>(()=>Visit(new("enviar",Subject:"Nota",Text:"1",Category:"nfe",Operation:Guid.NewGuid())));
        await Assert.ThrowsAsync<InvalidData>(()=>d.SaveAsync("empresas",Guid.Parse(firm),ExpansionValues(("nome","Alterar"),
            ("regime","Simples Nacional"),("cnpj","99999999000111")) with {Version=1},[],ExpansionCt));
        var otherInvite=await CreateInvitation(d,other);
        var denied=await TicketAsync(d,otherInvite,ExpansionCt);
        Assert.Empty((await VisitAsync(db,denied,new("aceitar","Cliente"),ExpansionCt))!.Report);
        await ActExpanded(d,AccountingInvitations.Key,invite,"renovar-convite",("validade","2099-02-02"));
        Assert.Null(await Visit(new()));
        key=await TicketAsync(d,invite,ExpansionCt);
        Assert.Empty((await Visit(new()))!.Report);
        await ActExpanded(d,AccountingInvitations.Key,invite,"revogar-convite",("motivo","Fim da autorização"));
        Assert.Null(await Visit(new()));
        var branch=actor.Units.First(x=>x.CompanyId==actor.CompanyId && x.BranchId!=actor.BranchId);
        var second=await SignIn(db,"admin",actor.CompanyId,branch.BranchId);
        Assert.Null(await TicketAsync(new ExpansionDirectory(db,second,product,new(null,0,false)),otherInvite,ExpansionCt));
    }

    [Fact]
    public async Task ExpansionOfficeMessagesRespectOriginReplayAndRevocation()
    {
        await using var db=AccountingDb();
        await using var tx=await db.Database.BeginTransactionAsync();
        var d=await Expanded(db,"contabilidade");
        var company=await FirmAsync(d);
        var invite=await CreateInvitation(d,company);
        var ticket=await TicketAsync(d,invite,ExpansionCt);
        Task<OfficePortal?> Visit(OfficeInviteInput input)=>VisitAsync(db,ticket,input,ExpansionCt);
        await Visit(new("aceitar","Contato autorizado"));
        var sent=new OfficeInviteInput("enviar",Subject:Fresh(),Text:"Receber documentos",Operation:Guid.NewGuid());
        var question=Assert.Single((await Visit(sent))!.Messages);
        Assert.Equal(question.Id,Assert.Single((await Visit(sent))!.Messages).Id);
        await Assert.ThrowsAsync<InvalidData>(()=>Visit(sent with {Text="Outra mensagem"}));
        await Assert.ThrowsAsync<InvalidData>(()=>Visit(new("responder",Message:question.Id,Text:"Própria")));
        await ActExpanded(d,Inbox,question.Id,"ler-mensagem");
        await ActExpanded(d,Inbox,question.Id,"responder-mensagem",("resposta","Amanhã"));
        Assert.Equal("Amanhã",Assert.Single((await Visit(new()))!.Messages).Reply);
        var subject=Fresh();
        var msg=await AddExpanded(d,Inbox,("nome",subject),("empresa",company),("convite",invite.ToString()),("texto","Confirme o recebimento"));
        Assert.Single((await Visit(new()))!.Messages);
        await ActExpanded(d,Inbox,msg,"publicar-mensagem");
        await Visit(new("ler",Message:msg));
        await Assert.ThrowsAsync<InvalidData>(()=>ActExpanded(d,Inbox,msg,"responder-mensagem",("resposta","Própria")));
        var another=await CreateInvitation(d,company);
        var t=await TicketAsync(d,another,ExpansionCt);
        Assert.Empty((await VisitAsync(db,t,new("aceitar","Outra pessoa"),ExpansionCt))!.Messages);
        await Assert.ThrowsAsync<InvalidData>(()=>VisitAsync(db,t,new("responder",Message:msg,Text:"Indevida"),ExpansionCt));
        await Visit(new("responder",Message:msg,Text:"Recebido"));
        Assert.Equal("Recebido",(await d.ReadAsync(Inbox,msg,ExpansionCt)).Fields["resposta"]);
        Assert.Single((await d.ListAsync(Inbox,subject,1,ExpansionCt,office:new(company,"Respondida"))).Items);
        await ActExpanded(d,AccountingInvitations.Key,invite,"revogar-convite",("motivo","Fim"));
        Assert.Null(await Visit(sent));
    }

    [Fact]
    public async Task ExpansionOfficePortfolioIsValidatedAgainAndCommittedOnlyOnce()
    {
        await using var db=AccountingDb();
        await using var tx=await db.Database.BeginTransactionAsync();
        var d=await Expanded(db,"contabilidade");
        var tag=Fresh();
        var doc=Random.Shared.NextInt64(10000000000000L,99999999999999L);
        var line=tag+";"+doc+";empresa@tonni.test;Lucro Real\n";
        var file="nome;cnpj;email;regime\n"+line;
        Task<Guid> Load(string csv)=>d.SaveAsync(Import,null,ExpansionValues(("nome",tag),("validade","2099-01-01")),
            [new("arquivo","clientes.csv",Encoding.UTF8.GetBytes(csv))],ExpansionCt);
        await Assert.ThrowsAsync<InvalidData>(()=>Load(file+line));
        await Assert.ThrowsAsync<InvalidData>(()=>Load(file.Replace("@"," ")));
        var item=await Load(file+line.Replace(doc.ToString(),(doc+1).ToString()));
        Assert.Empty((await d.ListAsync("empresas",tag,1,ExpansionCt)).Items);
        var conflict=await AddExpanded(d,"empresas",("nome",tag),("cnpj",(doc+1).ToString()),("regime","Lucro Real"));
        await Assert.ThrowsAsync<InvalidData>(()=>ActExpanded(d,Import,item,"gerar-convites"));
        Assert.Empty((await d.ListAsync(AccountingInvitations.Key,tag,1,ExpansionCt)).Items);
        await ActExpanded(d,"empresas",conflict,"arquivar");
        var once=ExpansionValues() with {Version=1};
        for(var i=0;i<2;i++)await d.ActAsync(Import,item,"gerar-convites",once,[],ExpansionCt);
        Assert.Equal(2,(await d.ListAsync("empresas",tag,1,ExpansionCt)).Total);
        var invitations=(await d.ListAsync(AccountingInvitations.Key,tag,1,ExpansionCt)).Items;
        Assert.Equal(2,invitations.Count);
        Assert.All(invitations,x=>Assert.Equal("Aguardando aceite",x.State));
        await Assert.ThrowsAsync<InvalidData>(()=>Load(file));
    }

    [Fact]
    public async Task ExpansionOfficeSettlementReconcilesOnlyTheRemainderAndReversesTheJournal()
    {
        await using var db=AccountingDb();
        await using var tx=await db.Database.BeginTransactionAsync();
        var d=await Expanded(db,"contabilidade");
        var firm=await FirmAsync(d);
        var other=await FirmAsync(d);
        Task<Guid> Title(string company,string kind,string amount)=>AddExpanded(d,"financeiro",("nome",Fresh()),("empresa",company),
            ("tipo",kind),("valor",amount),("data","2027-01-03"));
        var credit=await Title(firm,"A receber","150");
        var bill=await Title(firm,"A pagar","100");
        var foreign=await Title(other,"A pagar","100");
        var debit=await AddExpanded(d,"contas",("nome",Fresh()),("codigo",Fresh()),("natureza","Passivo"));
        var receivables=await AddExpanded(d,"contas",("nome",Fresh()),("codigo",Fresh()),("natureza","Ativo"));
        Task<Guid> Match(Guid obligation,string value)=>d.SaveAsync("encontros",null,
            ExpansionValues(("nome",Fresh()),("empresa",firm),("data","2026-12-10"),
                ("debito",debit.ToString()),("credito",receivables.ToString())) with {Grids=new(){
                ["titulos"]=[new(){{"titulo",credit.ToString()},{"valor","100"}},new(){{"titulo",obligation.ToString()},{"valor",value}}]
            }},[],ExpansionCt);
        await Assert.ThrowsAsync<InvalidData>(()=>Match(bill,"99"));
        await Assert.ThrowsAsync<InvalidData>(()=>Match(foreign,"100"));
        await Assert.ThrowsAsync<InvalidData>(()=>Match(credit,"100"));
        var first=await Match(bill,"100");
        var stale=await Match(bill,"100");
        var confirm=ExpansionValues() with {Version=1};
        for(var i=0;i<2;i++)await d.ActAsync("encontros",first,"compensar",confirm,[],ExpansionCt);
        await Assert.ThrowsAsync<InvalidData>(()=>ActExpanded(d,"encontros",stale,"compensar"));
        var paid=await d.ReadAsync("financeiro",bill,ExpansionCt);
        Assert.Equal("Compensado",paid.Record.State);
        Assert.Equal("0",paid.Fields["saldo"]);
        Assert.Equal("50",(await d.ReadAsync("financeiro",credit,ExpansionCt)).Fields["saldo"]);
        var journal=Guid.Parse((await d.ReadAsync("encontros",first,ExpansionCt)).Fields["lancamento"]);
        await Assert.ThrowsAsync<InvalidData>(()=>ActExpanded(d,"lancamentos",journal,"estornar",("data","2026-12-11"),("motivo","Direto")));
        await ActExpanded(d,"financeiro",credit,"liquidar-titulo",("liquidacao","2026-12-11"));
        var bank=await BankAsync(d,firm);
        Task<Guid> Movement(string amount)=>AddExpanded(d,"conciliacao",("nome",Fresh()),("empresa",firm),
            ("tipo","Crédito"),("valor",amount),("contaBancaria",bank),("data","2026-12-11"));
        var total=await Movement("150");
        var actual=await Movement("50");
        await Assert.ThrowsAsync<InvalidData>(()=>ActExpanded(d,"conciliacao",total,"conciliar-titulo",("titulo",credit.ToString())));
        await ActExpanded(d,"conciliacao",actual,"conciliar-titulo",("titulo",credit.ToString()));
        await Assert.ThrowsAsync<InvalidData>(()=>ActExpanded(d,"encontros",first,"desfazer-encontro",("data","2026-12-12"),("motivo","Já pago")));
        await ActExpanded(d,"conciliacao",actual,"desconciliar",("motivo","Revisão"));
        await ActExpanded(d,"financeiro",credit,"reabrir-titulo",("motivo","Revisão"));
        var close=await AddExpanded(d,"fechamentos",("nome",Fresh()),("empresa",firm),("competencia","2026-12"));
        await ActExpanded(d,"fechamentos",close,"fechar");
        await Assert.ThrowsAsync<InvalidData>(()=>ActExpanded(d,"encontros",first,"desfazer-encontro",("data","2026-12-13"),("motivo","Fechado")));
        await ActExpanded(d,"encontros",first,"desfazer-encontro",("data","2027-01-05"),("motivo","Novo período"));
        Assert.Equal("Estornado",(await d.ReadAsync("lancamentos",journal,ExpansionCt)).Record.State);
        Assert.Equal("150",(await d.ReadAsync("financeiro",credit,ExpansionCt)).Fields["saldo"]);
        Assert.Equal("100",(await d.ReadAsync("financeiro",bill,ExpansionCt)).Fields["saldo"]);
    }

    [Fact]
    public async Task ExpansionOfficeCatalogCopiesForReviewAndPostsOnceAtTheAgreedPrice()
    {
        await using var db=AccountingDb();
        await using var tx=await db.Database.BeginTransactionAsync();
        var d=await Expanded(db,"contabilidade");
        var firm=await FirmAsync(d);
        var other=await FirmAsync(d);
        var debit=await AddExpanded(d,"contas",("nome",Fresh()),("codigo",Fresh()),("natureza","Ativo"));
        var credit=await AddExpanded(d,"contas",("nome",Fresh()),("codigo",Fresh()),("natureza","Receita"));
        var name=Fresh();
        var item=await AddExpanded(d,"catalogo-contabil",("empresa",firm),("nome",name),("codigo",Fresh()),("tipo","Serviço"),("categoria","Consultoria"),
            ("perfil","Prestação de serviços"),("servico","14.01"),("preco","30.50"),("debito",debit.ToString()),("credito",credit.ToString()),("status","Validado"));
        await ActExpanded(d,"catalogo-contabil",item,"copiar-item",("empresa",other));
        Assert.Equal("Validado",(await d.ReadAsync("catalogo-contabil",item,ExpansionCt)).Record.State);
        Assert.Equal("Aguardando revisão",Assert.Single((await d.ListAsync("catalogo-contabil",name,1,ExpansionCt,office:new(other))).Items).State);
        await Assert.ThrowsAsync<InvalidData>(()=>ActExpanded(d,"catalogo-contabil",item,"copiar-item",("empresa",other)));
        var fields=ExpansionValues(("data","2026-12-10"),("documento",Fresh()),("quantidade","2.5")) with {Version=2};
        for(var i=0;i<2;i++)await d.ActAsync("catalogo-contabil",item,"lancar-item",fields,[],ExpansionCt);
        var entry=Assert.Single((await d.ListAsync("lancamentos",name,1,ExpansionCt)).Items);
        Assert.Equal(76.25m,decimal.Parse((await d.ReadAsync("lancamentos",entry.Id,ExpansionCt)).Fields["totalPartidas"],
            System.Globalization.CultureInfo.InvariantCulture));
        await Assert.ThrowsAsync<InvalidData>(()=>d.ActAsync("catalogo-contabil",item,"lancar-item",
            fields with {Operation=Guid.NewGuid(),Version=3},[],ExpansionCt));
    }

    [Fact]
    public async Task ExpansionOfficePreferencesAndBackupKeepBranchAndHistory()
    {
        await using var db=AccountingDb();
        await using var tx=await db.Database.BeginTransactionAsync();
        var actor=await SignIn(db,"admin");
        var product=Products.Find("contabilidade")!;
        var d=new ExpansionDirectory(db,actor,product,new(null,0,false));
        var keys=new Microsoft.AspNetCore.DataProtection.EphemeralDataProtectionProvider();
        Task<Guid> NewPreference()=>AddExpanded(d,"preferencias-contabeis",("nome",Fresh()),("status","Ativo"),
            ("dataPadrao","AAAA-MM-DD"),("casas","3"),("regime","Lucro Presumido"),("itens","10"));
        var preference=await NewPreference();
        await Assert.ThrowsAsync<InvalidData>(NewPreference);
        var config=await OfficePreferences.LoadAsync(d,ExpansionCt);
        Assert.Equal("2026-12-12",config.Date(new(2026,12,12)));
        Assert.Contains("12,340",config.Currency(12.34m));
        Assert.Equal(10,(await d.ListAsync("empresas",null,1,ExpansionCt)).PageSize);
        var id=await AddExpanded(d,"empresas",("nome",Fresh()),("regime","Lucro Real"),
            ("cnpj",Random.Shared.NextInt64(10000000000000L,99999999999999L).ToString()));
        var backup=await d.DownloadOfficeAsync(keys,ExpansionCt);
        var changed=(byte[])backup.Clone();
        changed[^1]^=1;
        await Assert.ThrowsAsync<InvalidData>(()=>d.InspectOfficeAsync(changed,keys,ExpansionCt));
        await ActExpanded(d,"empresas",id,"arquivar");
        var info=await d.InspectOfficeAsync(backup,keys,ExpansionCt);
        var selected=Assert.Single(info.Candidates,x=>x.Id==id);
        Assert.Equal(id,await d.RecoverOfficeAsync(selected.Receipt,keys,ExpansionCt));
        Assert.False((await d.ReadAsync("empresas",id,ExpansionCt)).Record.Archived);
        await Assert.ThrowsAsync<ConcurrentEdit>(()=>d.RecoverOfficeAsync(selected.Receipt,keys,ExpansionCt));
        await ActExpanded(d,"preferencias-contabeis",preference,"arquivar");
        var second=actor.Units.First(x=>x.CompanyId==actor.CompanyId && x.BranchId!=actor.BranchId);
        var other=await SignIn(db,"admin",actor.CompanyId,second.BranchId);
        var outside=new ExpansionDirectory(db,other,product,new(null,0,false));
        await Assert.ThrowsAsync<InvalidData>(()=>outside.InspectOfficeAsync(backup,keys,ExpansionCt));
    }
}
