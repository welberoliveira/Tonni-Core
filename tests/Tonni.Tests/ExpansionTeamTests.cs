using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    private static string TeamToday=>DateTime.Today.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture);
    private static Task<Guid> NewWorkerAsync(ExpansionDirectory d,string code)=>AddExpanded(d,"colaboradores-frota",
        ("nome","Pessoa "+code),("codigo",code),("papel","Motorista"),("admissao","2025-01-01"),("status","Ativo"));
    private static ExpansionInput TeamRate(Guid type,string source="Avulsa",string price="10")=>ExpansionValues(
        ("nome","Regra "+Fresh()),("tipoComissao",type.ToString()),("origem",source),("inicio","2025-01-01"),
        ("percentual",price),("status","Ativo"),("papel","Motorista"));
    private static async Task<(Guid Person,Guid Type,Guid Rule)> CreateTeamAsync(ExpansionDirectory d,string source="Avulsa")
    {
        var person=await NewWorkerAsync(d,Fresh());
        var type=await AddExpanded(d,"tipos-comissao",("nome","Tipo "+Fresh()),("status","Ativo"));
        var rule=await d.SaveAsync("regras-comissao",null,TeamRate(type,source),[],ExpansionCt);
        return (person,type,rule);
    }
    private static ExpansionInput TeamCommission(Guid person,Guid rule,string reference,string amount="1000")=>
        ExpansionValues(("nome","Comissão "+Fresh()),("colaborador",person.ToString()),("regra",rule.ToString()),
            ("dataAvulsa",TeamToday),("referencia",reference),("baseAvulsa",amount));
    private static ExpansionInput TeamClosing(Guid person)=>ExpansionValues(("nome","Fechamento "+Fresh()),("colaborador",person.ToString()),
        ("inicio",TeamToday),("fim",TeamToday));
    private static async Task<Guid> TeamAdvanceAsync(ExpansionDirectory d,Guid person,string amount="40")
    {
        var advance=await AddExpanded(d,"vales-frota",("nome","Vale "+Fresh()),("colaborador",person.ToString()),
            ("data",TeamToday),("referencia",Fresh()),("valor",amount));
        await ActExpanded(d,"vales-frota",advance,"liberar-vale");
        return advance;
    }

    [Fact]
    public async Task ExpansionTeamFiltersStaffAndComparesQualityIntervals()
    {
        await using var db=FleetDb();
        await using var tx=await db.Database.BeginTransactionAsync();
        var d=await Expanded(db,"logistica");
        var code=Fresh();
        var person=(await NewWorkerAsync(d,code)).ToString();
        await Assert.ThrowsAsync<InvalidData>(()=>NewWorkerAsync(d,code.ToUpperInvariant()));
        foreach(var (days,score) in new[]{(0,"10"),(-1,"8"),(-2,"9"),(-7,"5")})
            await AddExpanded(d,"avaliacoes-equipe",("nome",Fresh()),("colaborador",person),
                ("data",DateTime.Today.AddDays(days).ToString("yyyy-MM-dd",CultureInfo.InvariantCulture)),("nota",score));
        var report=await ExpansionTeamReports.ReadAsync(d,"painel-equipe",new(Search:code,Days:"7"),ExpansionCt);
        Assert.Equal("67",report.Totals["NPS"]);
        var cells=Assert.Single(report.Sections[0].Rows).Cells;
        Assert.Equal("9,00",cells[2]);
        Assert.Equal("3",cells[3]);
        Assert.Equal("+4,00",cells[5]);
        await Assert.ThrowsAsync<InvalidData>(()=>ExpansionTeamReports.ReadAsync(d,"painel-equipe",new(Days:"5"),ExpansionCt));
    }

    [Fact]
    public async Task ExpansionTeamCommissionRepricesStaleRuleAndPreventsDuplicateOrigins()
    {
        await using var db=FleetDb();
        await using var tx=await db.Database.BeginTransactionAsync();
        var d=await Expanded(db,"logistica");
        var (person,type,rule)=await CreateTeamAsync(d);
        var reference=Fresh();
        var input=TeamCommission(person,rule,reference,"100.05");
        Assert.Equal(10.01m,FreightAmount(await d.PreviewTransportAsync("comissoes-frota",input,ExpansionCt)));
        var commission=await d.SaveAsync("comissoes-frota",null,input,[],ExpansionCt);
        await Assert.ThrowsAsync<InvalidData>(()=>d.SaveAsync("comissoes-frota",null,TeamCommission(person,rule,reference),[],ExpansionCt));
        await d.SaveAsync("regras-comissao",rule,TeamRate(type,price:"20") with {Version=1},[],ExpansionCt);
        await Assert.ThrowsAsync<InvalidData>(()=>ActExpanded(d,"comissoes-frota",commission,"aprovar-comissao"));
        await d.SaveAsync("comissoes-frota",commission,input with {Version=1,Operation=Guid.NewGuid()},[],ExpansionCt);
        await ActExpanded(d,"comissoes-frota",commission,"aprovar-comissao");
        var approved=await d.ReadAsync("comissoes-frota",commission,ExpansionCt);
        Assert.Equal(20.01m,FreightAmount(approved.Fields));
        Assert.False(d.MayManage(d.Resolve("comissoes-frota"),approved.Record));
        var fixedRate=TeamRate(type);
        fixedRate.Fields!["fixo"]="70";
        await Assert.ThrowsAsync<InvalidData>(()=>d.SaveAsync("regras-comissao",null,fixedRate,[],ExpansionCt));
        fixedRate.Fields.Remove("percentual");
        var fixedId=await d.SaveAsync("regras-comissao",null,fixedRate,[],ExpansionCt);
        Assert.Equal(70,FreightAmount(await d.PreviewTransportAsync("comissoes-frota",TeamCommission(person,fixedId,Fresh()),ExpansionCt)));
    }

    [Fact]
    public async Task ExpansionTeamInvoiceAndReceiptCannotDoublePayOrLoseTheirSource()
    {
        await using var db=FleetDb();
        await using var tx=await db.Database.BeginTransactionAsync();
        var d=await Expanded(db,"logistica");
        var (person,type,rule)=await CreateTeamAsync(d,"Emissão");
        var cash=await d.SaveAsync("regras-comissao",null,TeamRate(type,"Recebimento"),[],ExpansionCt);
        var client=await FreightClient(d);
        await ApprovedFreight(d,client);
        var bill=await BillFor(d,client);
        await ActExpanded(d,"faturas-transporte",bill,"emitir-fatura");
        var original=await AddExpanded(d,"comissoes-frota",("nome",Fresh()),("regra",rule.ToString()),
            ("colaborador",person.ToString()),("fatura",bill.ToString()));
        Assert.Equal(4,FreightAmount((await d.ReadAsync("comissoes-frota",original,ExpansionCt)).Fields));
        await Assert.ThrowsAsync<InvalidData>(()=>ActExpanded(d,"faturas-transporte",bill,"cancelar-fatura",("motivo","Teste")));
        await ActExpanded(d,"faturas-transporte",bill,"receber-fatura",("data",TeamToday),("valor","15"),("referencia","Primeira"));
        Task<Guid> Register(string code)=>AddExpanded(d,"comissoes-frota",("nome",Fresh()),("regra",cash.ToString()),
            ("colaborador",person.ToString()),("fatura",bill.ToString()),("referencia",code));
        await Assert.ThrowsAsync<InvalidData>(()=>Register("Primeira"));
        await ActExpanded(d,"comissoes-frota",original,"cancelar-comissao",("motivo","Trocar origem"));
        await Assert.ThrowsAsync<InvalidData>(()=>Register("Ausente"));
        var partial=await Register("primeira");
        Assert.Equal(1.5m,FreightAmount((await d.ReadAsync("comissoes-frota",partial,ExpansionCt)).Fields));
        await Assert.ThrowsAsync<InvalidData>(()=>ActExpanded(d,"faturas-transporte",bill,"estornar-recebimento",("motivo","Teste")));
        await ActExpanded(d,"comissoes-frota",partial,"cancelar-comissao",("motivo","Revisar pagamento"));
        await ActExpanded(d,"faturas-transporte",bill,"estornar-recebimento",("motivo","Teste"));
        await Assert.ThrowsAsync<InvalidData>(()=>Register("Primeira"));
    }

    [Fact]
    public async Task ExpansionTeamClosingRejectsStaleAndOverlappingSettlements()
    {
        await using var db=FleetDb();
        await using var tx=await db.Database.BeginTransactionAsync();
        var d=await Expanded(db,"logistica");
        var (person,_,rule)=await CreateTeamAsync(d);
        var a=await TeamAdvanceAsync(d,person);
        var draft=await d.SaveAsync("acertos-equipe",null,TeamClosing(person),[],ExpansionCt);
        var c=await d.SaveAsync("comissoes-frota",null,TeamCommission(person,rule,Fresh()),[],ExpansionCt);
        await Assert.ThrowsAsync<InvalidData>(()=>ActExpanded(d,"acertos-equipe",draft,"fechar-acerto"));
        await ActExpanded(d,"comissoes-frota",c,"aprovar-comissao");
        await Assert.ThrowsAsync<InvalidData>(()=>ActExpanded(d,"acertos-equipe",draft,"fechar-acerto"));
        var refreshed=await d.SaveAsync("acertos-equipe",draft,TeamClosing(person) with {Version=1},[],ExpansionCt);
        await ActExpanded(d,"acertos-equipe",refreshed,"fechar-acerto");
        await Assert.ThrowsAsync<InvalidData>(()=>d.SaveAsync("acertos-equipe",null,TeamClosing(person),[],ExpansionCt));
        await Assert.ThrowsAsync<InvalidData>(()=>TeamAdvanceAsync(d,person));
        await Assert.ThrowsAsync<InvalidData>(()=>ActExpanded(d,"vales-frota",a,"estornar-vale",("motivo","Bloquear")));
        await Assert.ThrowsAsync<InvalidData>(()=>ActExpanded(d,"comissoes-frota",c,"cancelar-comissao",("motivo","Bloquear")));
        await ActExpanded(d,"acertos-equipe",draft,"reabrir-acerto",("motivo","Revisar"));
        Assert.Equal("Fechamento desfeito",(await d.ReadAsync("acertos-equipe",draft,ExpansionCt)).Fields["sentido"]);
        Assert.Equal(60,FreightAmount(await d.PreviewTransportAsync("acertos-equipe",TeamClosing(person),ExpansionCt)));
        Assert.False((await d.ReadAsync("vales-frota",a,ExpansionCt)).Fields.ContainsKey("acerto"));
    }

    [Theory]
    [InlineData("40",60)]
    [InlineData("130",-30)]
    [InlineData("100",0)]
    public async Task ExpansionTeamLedgerChargesOnlyNetSettlementAndProtectsReplay(string advance,int expected)
    {
        await using var db=FleetDb();
        await using var tx=await db.Database.BeginTransactionAsync();
        var d=await Expanded(db,"logistica");
        var (person,_,rule)=await CreateTeamAsync(d);
        var c=await d.SaveAsync("comissoes-frota",null,TeamCommission(person,rule,Fresh()),[],ExpansionCt);
        await ActExpanded(d,"comissoes-frota",c,"aprovar-comissao");
        var a=await TeamAdvanceAsync(d,person,advance);
        var id=await d.SaveAsync("acertos-equipe",null,TeamClosing(person),[],ExpansionCt);
        var item=await d.ReadAsync("acertos-equipe",id,ExpansionCt);
        Assert.Equal(expected,FreightAmount(item.Fields));
        Assert.Equal(2,TeamSettlementLine.Read(item.Fields).Length);
        await ActExpanded(d,"acertos-equipe",id,"fechar-acerto");
        var payment=ExpansionValues(("pagamento",TeamToday),("comprovante",Fresh())) with {Version=2};
        await d.ActAsync("acertos-equipe",id,"pagar-acerto",payment,[],ExpansionCt);
        await d.ActAsync("acertos-equipe",id,"pagar-acerto",payment,[],ExpansionCt);
        var label=expected>0?"Pago ao colaborador":expected<0?"Devolvido pelo colaborador":"Compensação integral";
        Assert.Equal(label,(await d.ReadAsync("acertos-equipe",id,ExpansionCt)).Fields["sentido"]);
        Assert.Equal("Paga",(await d.ReadAsync("comissoes-frota",c,ExpansionCt)).Record.State);
        Assert.Equal("Acertado",(await d.ReadAsync("vales-frota",a,ExpansionCt)).Record.State);
        async Task<decimal> Net()=> (await ExpansionFleetViews.ReadAsync(d,"resultado-frota",new(),ExpansionCt)).Lines
            .Where(r=>r.Id==id || r.Id==a).Sum(r=>r.Cost);
        Assert.Equal(100,await Net());
        await ActExpanded(d,"acertos-equipe",id,"estornar-acerto",("motivo","Duplicidade"));
        Assert.Equal("Baixa estornada",(await d.ReadAsync("acertos-equipe",id,ExpansionCt)).Fields["sentido"]);
        Assert.Equal("Estornada",(await d.ReadAsync("comissoes-frota",c,ExpansionCt)).Record.State);
        Assert.Equal("Liberado",(await d.ReadAsync("vales-frota",a,ExpansionCt)).Record.State);
        await ActExpanded(d,"vales-frota",a,"estornar-vale",("motivo","Revisar"));
        Assert.Equal(0,await Net());
    }

    [Fact]
    public async Task ExpansionTeamPartnerPaymentsRejectReusedReferencesAndReconcileReversal()
    {
        await using var db=FleetDb();
        await using var tx=await db.Database.BeginTransactionAsync();
        var d=await Expanded(db,"logistica");
        var partner=await AddExpanded(d,"transportadoras",("nome",Fresh()),("documento","12345"+Random.Shared.Next(100000,999999)),
            ("logradouro","Rua do Teste"),("cidade","Belo Horizonte"),("uf","MG"));
        Task<Guid> Create(string code)=>AddExpanded(d,"pagamentos-parceiros",("nome",Fresh()),("referencia",code),
            ("transportadora",partner.ToString()),("vencimento",TeamToday),("valor","130"));
        var a=await Create("Ref 1");
        await Assert.ThrowsAsync<InvalidData>(()=>Create("REF 1"));
        var b=await Create("Ref 2");
        var proof=Fresh();
        Task<Guid> Pay(Guid id)=>ActExpanded(d,"pagamentos-parceiros",id,"pagar-parceiro",("pagamento",TeamToday),("comprovante",proof));
        await Pay(a);
        await Assert.ThrowsAsync<InvalidData>(()=>Pay(b));
        await ActExpanded(d,"pagamentos-parceiros",a,"estornar-parceiro",("motivo","Revisão"));
        await Pay(b);
        var ledger=await ExpansionFleetViews.ReadAsync(d,"resultado-frota",new(),ExpansionCt);
        Assert.Equal(130,ledger.Lines.Where(r=>r.Id==a || r.Id==b).Sum(r=>r.Cost));
    }

    [Fact]
    public async Task ExpansionTeamFiltersRespectScopeAndProtectFinance()
    {
        await using var db=FleetDb();
        await using var tx=await db.Database.BeginTransactionAsync();
        var worker=await SignIn(db,"tecnico");
        var ops=new ExpansionDirectory(db,worker,Products.Find("logistica")!,new(null,0,false));
        foreach(var page in ops.Module.Resources.Where(r=>ExpansionResource.TeamResource(r.Key)))
            Assert.Throws<AccessDenied>(()=>ops.Resolve(page.Key));
        await Assert.ThrowsAsync<AccessDenied>(()=>ExpansionTeamReports.ReadAsync(ops,"painel-comissoes",new(),ExpansionCt));
        var d=await Expanded(db,"logistica");
        var (person,type,rule)=await CreateTeamAsync(d);
        var c=await d.SaveAsync("comissoes-frota",null,TeamCommission(person,rule,Fresh()),[],ExpansionCt);
        await ActExpanded(d,"comissoes-frota",c,"aprovar-comissao");
        var filter=new TeamFilter(Person:person.ToString(),Status:"Aprovada",Role:"Motorista",Type:type.ToString(),Origin:"Avulsa",
            Start:TeamToday,End:TeamToday,Mode:"Intervalo",Group:"Pessoa");
        Task<TeamReport> View(TeamFilter f)=>ExpansionTeamReports.ReadAsync(d,"painel-comissoes",f,ExpansionCt);
        var report=await View(filter);
        Assert.Contains("100,00",report.Totals["Disponível para acerto"]);
        Assert.Single(report.Sections[0].Rows);
        Assert.Equal(12,(await View(filter with {Mode="Ano"})).Sections.Single(s=>s.Title.StartsWith("Evolução")).Rows.Length);
        Assert.Equal(6,report.Sections.Single(s=>s.Title.StartsWith("Evolução")).Rows.Length);
        Assert.Empty((await View(filter with {Origin="Emissão"})).Sections[0].Rows);
        await Assert.ThrowsAsync<InvalidData>(()=>View(filter with {Person=Guid.NewGuid().ToString()}));
        await Assert.ThrowsAsync<InvalidData>(()=>View(filter with {Start="2026-99-01"}));
    }
}
