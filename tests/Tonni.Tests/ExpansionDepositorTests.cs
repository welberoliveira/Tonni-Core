using System.Text;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Infrastructure;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    private static ExpansionInput PortalValues(Guid owner,string label,bool money=false)=>ExpansionValues(
        ("nome",label),("depositante",owner.ToString()),("validade",StockDay(40)),("status","Ativo"),("financeiro",money?"true":"false"));
    private static Task<PortalOverview?> VisitOwner(TonniDb db,string? token,string key="estoque",params PortalOrder[] rows)=>
        DepositorPortal.VisitAsync(db,token,new(key),rows,false,ExpansionCt);

    [Fact]
    public async Task ExpansionDepositorScopesEverySectionAndRejectsRevokedLinks()
    {
        await using var db=Open("logistica");
        await using var tx=await db.Database.BeginTransactionAsync();
        var actor=await SignIn(db,"admin");
        var product=Products.Find("logistica")!;
        var d=new ExpansionDirectory(db,actor,product,new(null,0,false));
        var tag=Fresh();
        var first=await AddExpanded(d,"depositantes",("nome",tag));
        var other=await AddExpanded(d,"depositantes",("nome","Outro "+tag));
        var sku=await StockProduct(d,tag);
        var a=await StockLot(d,first,sku,"A"+tag,7,60);
        var b=await StockLot(d,other,sku,"B"+tag,43,60);
        var hidden="Interno "+tag;
        await AddExpanded(d,"pedidos",("nome",hidden),("lote",b.ToString()),("quantidade","3"),("data",StockDay()));
        await AddExpanded(d,"pedidos",("nome",tag),("lote",a.ToString()),("quantidade","2"),("data",StockDay(-1)));
        var viewInput=PortalValues(first,tag);
        var link=await d.SaveAsync(DepositorPortal.Key,null,viewInput,[],ExpansionCt);
        var ticket=Assert.IsType<string>(await DepositorPortal.TicketAsync(d,link,ExpansionCt));
        Assert.False((await d.ReadAsync(DepositorPortal.Key,link,ExpansionCt)).Fields.ContainsKey("chavePortal"));
        Assert.Null(await VisitOwner(db,ticket[..^1]+(ticket[^1]=='0'?"1":"0")));
        var stock=Assert.IsType<PortalOverview>(await VisitOwner(db,ticket));
        Assert.Equal(7m,stock.Physical);
        Assert.Equal(1,stock.OpenOrders);
        Assert.Equal("A"+tag,Assert.Single(stock.Rows).Cells[2]);
        Assert.Null(await VisitOwner(db,ticket,"faturamento"));
        Assert.Null(await VisitOwner(db,ticket,"faturas"));
        Assert.Null(await VisitOwner(db,ticket,"auditoria-logistica"));
        var filtered=await DepositorPortal.VisitAsync(db,ticket,new("pedidos",tag,Late:true),[],true,ExpansionCt);
        Assert.Equal(tag,Assert.Single(filtered!.Rows).Cells[0]);
        await Assert.ThrowsAsync<InvalidData>(()=>d.SaveAsync(DepositorPortal.Key,link,PortalValues(other,tag) with {Version=1},[],ExpansionCt));
        await d.SaveAsync(DepositorPortal.Key,link,PortalValues(first,tag,true) with {Version=1},[],ExpansionCt);
        var billing=Assert.IsType<string>(await DepositorPortal.TicketAsync(d,link,ExpansionCt));
        Assert.Null(await VisitOwner(db,ticket));
        var panel=Assert.IsType<PortalOverview>(await VisitOwner(db,billing,"faturas"));
        foreach(var key in panel.Sections.Keys)
        {
            var section=Assert.IsType<PortalOverview>(await VisitOwner(db,billing,key));
            var cells=section.Rows.SelectMany(r=>r.Cells);
            Assert.DoesNotContain(hidden,cells);
            Assert.DoesNotContain("B"+tag,cells);
        }
        await ActExpanded(d,DepositorPortal.Key,link,"renovar-portal");
        Assert.Null(await VisitOwner(db,billing));
        var renewed=Assert.IsType<string>(await DepositorPortal.TicketAsync(d,link,ExpansionCt));
        await ActExpanded(d,DepositorPortal.Key,link,"revogar-portal",("motivo","Encerrado"));
        Assert.Null(await VisitOwner(db,renewed));
        Assert.Null(await DepositorPortal.TicketAsync(d,link,ExpansionCt));
        await Assert.ThrowsAsync<InvalidData>(()=>AddExpanded(d,DepositorPortal.Key,("nome",tag),("depositante",first.ToString()),
            ("validade",StockDay(-1)),("status","Ativo")));
        var another=await SignIn(db,"admin",actor.CompanyId,actor.Units.First(u=>u.CompanyId==actor.CompanyId && u.BranchId!=actor.BranchId).BranchId);
        var outside=new ExpansionDirectory(db,another,product,new(null,0,false));
        Assert.Null(await DepositorPortal.TicketAsync(outside,link,ExpansionCt));
        Assert.Empty((await outside.OfficeLogisticsAsync("auditoria-logistica",tag,null,null,null,1,true,ExpansionCt)).Events);
    }

    [Fact]
    public async Task ExpansionDepositorSpreadsheetIsAtomicAndNeedsApproval()
    {
        await using var db=Open("logistica");
        await using var tx=await db.Database.BeginTransactionAsync();
        var d=await Expanded(db,"logistica");
        var tag=Fresh();
        var a=await AddExpanded(d,"depositantes",("nome",tag));
        var b=await AddExpanded(d,"depositantes",("nome","B "+tag));
        var product=await StockProduct(d,tag);
        var lot=await StockLot(d,a,product,tag,6,40);
        var foreign=await StockLot(d,b,product,"Outro "+tag,42,40);
        var link=await d.SaveAsync(DepositorPortal.Key,null,PortalValues(a,tag),[],ExpansionCt);
        var token=await DepositorPortal.TicketAsync(d,link,ExpansionCt);
        var csv="referencia;lote;data;quantidade;destinatario\n"+tag+";"+tag+";"+StockDay(3)+";4;Loja Norte\n";
        var parsed=Assert.Single(await DepositorPortal.ParseAsync(Encoding.UTF8.GetBytes(csv),ExpansionCt));
        await Assert.ThrowsAsync<InvalidData>(()=>DepositorPortal.ParseAsync(Encoding.UTF8.GetBytes(csv.Replace("data;","senha;")),ExpansionCt));
        await Assert.ThrowsAsync<InvalidData>(()=>VisitOwner(db,token,"solicitacoes",parsed,parsed with {Reference="Outra",Lot=foreign.ToString()}));
        await Assert.ThrowsAsync<InvalidData>(()=>VisitOwner(db,token,"solicitacoes",parsed,parsed with {Reference="Outra"}));
        Assert.Empty((await VisitOwner(db,token,"solicitacoes"))!.Rows);
        Assert.Equal(1,(await VisitOwner(db,token,"solicitacoes",parsed))!.Accepted);
        Assert.Equal(0,(await VisitOwner(db,token,"solicitacoes",parsed))!.Accepted);
        await Assert.ThrowsAsync<InvalidData>(()=>VisitOwner(db,token,"solicitacoes",parsed with {Quantity="3"}));
        var submitted=Assert.Single((await d.ListAsync(DepositorPortal.Requests,tag,1,ExpansionCt)).Items);
        Assert.Equal("Pendente",submitted.State);
        Assert.Empty((await VisitOwner(db,token,"pedidos"))!.Rows);
        var once=ExpansionValues() with {Version=1};
        for(var i=0;i<2;i++)await d.ActAsync(DepositorPortal.Requests,submitted.Id,"aprovar-solicitacao",once,[],ExpansionCt);
        Assert.Single((await VisitOwner(db,token,"pedidos"))!.Rows);
        var next=parsed with {Reference="Outra "+tag};
        await VisitOwner(db,token,"solicitacoes",next);
        var id=Assert.Single((await d.ListAsync(DepositorPortal.Requests,next.Reference,1,ExpansionCt)).Items).Id;
        var pedido=Guid.Parse((await d.ReadAsync(DepositorPortal.Requests,submitted.Id,ExpansionCt)).Fields["pedido"]);
        var moveOrder=ExpansionValues(("nome",tag),("lote",foreign.ToString()),("quantidade","4"),("data",StockDay(3))) with {Version=1};
        await Assert.ThrowsAsync<InvalidData>(()=>d.SaveAsync("pedidos",pedido,moveOrder,[],ExpansionCt));
        var moveStock=ExpansionValues(("produto",product.ToString()),("depositante",b.ToString()),("lote",tag),
            ("data",StockDay()),("quantidade","6"),("local","A-01"),("validade",StockDay(40))) with {Version=1};
        await Assert.ThrowsAsync<InvalidData>(()=>d.SaveAsync("recebimento",lot,moveStock,[],ExpansionCt));
        await ActExpanded(d,"pedidos",pedido,"separar");
        Assert.Equal("2",(await d.ReadAsync("estoque",lot,ExpansionCt)).Fields["saldo"]);
        await Assert.ThrowsAsync<InvalidData>(()=>ActExpanded(d,DepositorPortal.Requests,id,"aprovar-solicitacao"));
        await ActExpanded(d,DepositorPortal.Requests,id,"recusar-solicitacao",("motivo","Saldo insuficiente"));
        Assert.Contains((await VisitOwner(db,token,"solicitacoes"))!.Rows,r=>r.Cells.Last()=="Recusada");
        Assert.Equal(4m,(await VisitOwner(db,token))!.Reserved);
    }

    [Fact]
    public async Task ExpansionDepositorAuditKeepsDiffAndMasksPrivateContact()
    {
        await using var db=Open("logistica");
        await using var tx=await db.Database.BeginTransactionAsync();
        var d=await Expanded(db,"logistica");
        string tag=Fresh();
        var entry=await AddExpanded(d,"depositantes",("nome","Antigo "+tag),("email","primeiro@tonni.test"));
        var edit=ExpansionValues(("nome","Novo "+tag),("email","segundo@tonni.test")) with {Version=1};
        for(int i=0;i<2;i++)await d.SaveAsync("depositantes",entry,edit,[],ExpansionCt);
        await ActExpanded(d,"depositantes",entry,"arquivar");
        var audit=await d.OfficeLogisticsAsync("auditoria-logistica",tag,"depositantes",null,null,1,false,ExpansionCt);
        Assert.Equal(3,audit.Count);
        var diff=Assert.Single(audit.Events,e=>e.Action=="Editar");
        Assert.Contains(diff.Changes!,x=>x.Before=="Antigo "+tag && x.After=="Novo "+tag);
        Assert.Contains(diff.Changes!,x=>x.Before=="Protegido" && x.After=="Protegido");
        Assert.DoesNotContain(audit.Export("Matriz").SelectMany(x=>x),s=>s.Contains("@tonni.test"));
        var restricted=new ExpansionDirectory(db,await SignIn(db,"tecnico"),Products.Find("logistica")!,new(null,0,false));
        foreach(var key in new[]{"arquivos-logistica","cadastro-fiscal","preferencias-frota","auditoria-logistica",DepositorPortal.Key})
            Assert.Throws<AccessDenied>(()=>restricted.Resolve(key));
    }

    [Fact]
    public async Task ExpansionDepositorFleetUnitsAndReminderPolicyApplyPerBranch()
    {
        await using var db=Open("logistica");
        await using var tx=await db.Database.BeginTransactionAsync();
        var d=await Expanded(db,"logistica");
        string tag=Fresh();
        Task<Guid> Settings(string unit,string mode)=>AddExpanded(d,"preferencias-frota",("nome",tag),("status","Ativo"),
            ("unidade",unit),("media",mode),("dias","12"),("distancia","500"));
        var pref=await Settings("Galão americano","km por unidade");
        await Assert.ThrowsAsync<InvalidData>(()=>Settings("Litro (L)","km por unidade"));
        var car=await AddExpanded(d,"frota",("nome",tag),("placa",tag[..7]),("km","100"),("tanque","100"),("revisao","500"),("status","Disponível"));
        var alert=await ExpansionFleetViews.ReadAsync(d,"vencimentos-frota",new(car.ToString(),Alerts:true),ExpansionCt);
        Assert.Equal("KM próximo",Assert.Single(alert.Lines).Status);
        var station=await AddExpanded(d,"postos",("nome",Fresh()),("convenio","true"),("percentual","10"));
        var fuel=await AddExpanded(d,"combustiveis",("nome",Fresh()));
        foreach(var (hour,km) in new[]{("08:00","100"),("10:00","200")})
        {
            var fill=await AddExpanded(d,"abastecimentos",("nome",Fresh()),("veiculo",car.ToString()),("data",FleetDay),
                ("hora",hour),("posto",station.ToString()),("combustivel",fuel.ToString()),("km",km),("litros","10"),("preco","4"),("cheio","true"));
            await ActExpanded(d,"abastecimentos",fill,"abastecer");
        }
        var report=await FleetQueryAsync(d,"consumo-frota",car.ToString());
        Assert.Equal("37,85 km/gal US",report.Totals["Média dos ciclos"]);
        await ActExpanded(d,"preferencias-frota",pref,"arquivar");
        await Settings("Galão imperial","Unidades por 100 km");
        report=await FleetQueryAsync(d,"consumo-frota",car.ToString());
        Assert.Equal("2,20 gal imp/100 km",report.Totals["Média dos ciclos"]);
        Assert.Equal("4,40 gal imp",report.Totals["Abastecido"]);
        await Assert.ThrowsAsync<InvalidData>(()=>AddExpanded(d,"cadastro-fiscal",("nome",tag),("cnpj","inválido"),
            ("razao",tag),("regime","Lucro Real"),("status","Ativo")));
    }
}
