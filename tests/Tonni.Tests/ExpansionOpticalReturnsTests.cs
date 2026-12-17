using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    private static async Task<string> RefundClient(ExpansionDirectory d,string name)
        => (await AddExpanded(d,"clientes",("nome","Cliente "+name),("tipo","Física"),("status","Ativo"))).ToString();

    private static async Task<OpticalSaleSheet> Sheet(ExpansionDirectory d,Guid id)
        => OpticalSaleSheet.Read((await d.ReadAsync("vendas",id,ExpansionCt)).Fields)!;

    private static async Task<string[]> RefundStock(ExpansionDirectory d,string stamp)
        => Assert.Single((await Optic(d,"estoque",("q",stamp))).Rows).Cells;

    [Fact]
    public async Task ExpansionOpticsRefundByLineRetainsPricesAndSettlesLastCentExactlyOnce()
    {
        await using var db=Open("oticas");
        await using var tx=await db.Database.BeginTransactionAsync();
        var d=await Expanded(db,"oticas");
        var tag=Fresh();
        var client=await RefundClient(d,tag);
        var product=await StockedFrame(d,tag);
        var staff=await AddExpanded(d,"equipe",("nome","Equipe "+tag),("cargo","Consultor"),("status","Ativo"),("comissao","10"));
        var before=await Optic(d,"painel-loja");
        var sale=await d.SaveAsync("vendas",null,ExpansionValues(("nome","Pedido "+tag),("cliente",client),("quantidade","1"),
            ("meio","Pix"),("vendedor",staff.ToString()),("desconto","0.01")) with {Grids=new(){["itensRascunho"]=[
                new(){["produto"]=product,["preco"]="10",["quantidade"]="3"},
                new(){["produto"]=product,["preco"]="20",["quantidade"]="1"}
            ]}},[],ExpansionCt);
        await ActExpanded(d,"vendas",sale,"confirmar-venda");
        var confirmed=await d.ReadAsync("vendas",sale,ExpansionCt);
        Assert.Equal("1",(await RefundStock(d,tag))[1]);
        Dictionary<string,string> Line(string number,string qty)=>new(){
            ["linha"]=number,["produto"]=product,["quantidade"]=qty,["selecionado"]="true"};
        var request=ExpansionValues(("motivo","Ajuste")) with {
            Version=confirmed.Record.Version,Grids=new(){["devolucoes"]=[Line("2","1"),Line("1","1")]}};
        foreach(var rows in new[]{
            new[]{Line("2","1"),Line("1","4")},new[]{Line("2","1"),Line("2","1")},new[]{Line("1","1.5")},new[]{Line("3","1")}
        })
            await Assert.ThrowsAsync<InvalidData>(()=>d.ActAsync("vendas",sale,"devolver",request with {
                Grids=new(){["devolucoes"]=rows.ToList()}},[],ExpansionCt));
        await Assert.ThrowsAsync<InvalidData>(()=>ActExpanded(d,"vendas",sale,"devolver",("motivo","teste"),("produto",product),("quantidade","1")));
        Assert.Equal("1",(await RefundStock(d,tag))[1]);
        await d.ActAsync("vendas",sale,"devolver",request,[],ExpansionCt);
        await d.ActAsync("vendas",sale,"devolver",request,[],ExpansionCt);
        await Assert.ThrowsAsync<ConcurrentEdit>(()=>d.ActAsync("vendas",sale,"devolver",request with {Operation=Guid.NewGuid()},[],ExpansionCt));
        var snapshot=await Sheet(d,sale);
        Assert.Equal(30m,Assert.Single(snapshot.History).Cash);
        Assert.Equal(19.99m,snapshot.Current);
        Assert.Equal("3",(await RefundStock(d,tag))[1]);
        Assert.Equal(before.Periods[0].Sales+19.99m,(await Optic(d,"painel-loja")).Periods[0].Sales);
        var sold=Assert.Single((await Optic(d,"produtos-vendidos",("produto",product))).Rows);
        Assert.Equal("2",sold.Cells[1]);
        Assert.Contains("20,00",sold.Cells[2]);
        Assert.Contains("2,00",Assert.Single((await Optic(d,"relatorio-comissoes",("q",tag))).Rows).Cells[^1]);
        Assert.Contains("19,99",(await Optic(d,"relatorio-vendas",("q",tag))).Rows[^1].Cells[^3]);
        await ActExpanded(d,"vendas",sale,"devolver",("motivo","Nova devolução"),("produto",product),("quantidade","1"));
        Assert.Equal(9.99m,(await Sheet(d,sale)).History[^1].Cash);
        await ActExpanded(d,"vendas",sale,"devolver",("motivo","Última unidade"),("produto",product),("quantidade","1"));
        var done=await Sheet(d,sale);
        Assert.Equal(49.99m,done.History.Sum(i=>i.Cash));
        Assert.Equal(0m,done.Current);
        Assert.Equal("Devolvida",(await d.ReadAsync("vendas",sale,ExpansionCt)).Record.State);
        Assert.Equal("5",(await RefundStock(d,tag))[1]);
        Assert.Equal(before.Periods[0],(await Optic(d,"painel-loja")).Periods[0]);
        Assert.Empty((await Optic(d,"produtos-vendidos",("produto",product))).Rows);
        Assert.Contains("0,00",Assert.Single((await Optic(d,"relatorio-caixas",("q",tag),("modelo","Consolidado por forma de pagamento"))).Rows).Cells[^1]);
        await Assert.ThrowsAsync<InvalidData>(()=>ActExpanded(d,"vendas",sale,"cancelar-venda",("motivo","Duplicada")));
    }

    [Fact]
    public async Task ExpansionOpticsCancellationRestoresOriginalCreditsAndOnlyReversesCollectedCash()
    {
        await using var db=Open("oticas");
        await using var tx=await db.Database.BeginTransactionAsync();
        var d=await Expanded(db,"oticas");
        var tag=Fresh();
        var client=await RefundClient(d,tag);
        var product=await StockedFrame(d,tag);
        var source=await AddExpanded(d,"cashback",("nome","Saldo "+tag),("cliente",client),("valor","40"),
            ("validade",OpticalDay(9)),("tipo","Crédito"),("status","Disponível"));
        var sale=await AddExpanded(d,"vendas",("nome","Venda "+tag),("cliente",client),("produto",product),("quantidade","1"),
            ("meio","Pix"),("credito","25"),("novoCashback","8"));
        await ActExpanded(d,"vendas",sale,"confirmar-venda");
        var token=await db.ExpansionRecords.SingleAsync(r=>r.Kind=="cashback" && r.Name.Contains(tag) && r.Name.StartsWith("Cashback"));
        await Assert.ThrowsAsync<InvalidData>(()=>ActExpanded(d,"vendas",sale,"devolver",("produto",product),("quantidade","1"),("motivo","Teste")));
        await ActExpanded(d,"vendas",sale,"cancelar-venda",("motivo","Pedido duplicado"));
        Assert.Equal("40",(await d.ReadAsync("cashback",source,ExpansionCt)).Fields["saldo"]);
        Assert.Equal("Cancelado",(await d.ReadAsync("cashback",token.Id,ExpansionCt)).Record.State);
        var reversal=Assert.Single((await Sheet(d,sale)).History);
        Assert.Equal(75m,reversal.Cash);
        Assert.Equal(25m,reversal.Credit);
        Assert.Equal(8m,reversal.Bonus);
        Assert.Equal("5",(await RefundStock(d,tag))[1]);
        await ActExpanded(d,"vendas",sale,"duplicar-venda");
        var duplicate=Guid.Parse((await d.ReadAsync("vendas",sale,ExpansionCt)).Fields["ultimaCopia"]);
        var draft=await d.ReadAsync("vendas",duplicate,ExpansionCt);
        Assert.Equal("Rascunho",draft.Record.State);
        Assert.False(draft.Fields.ContainsKey("credito") || draft.Fields.ContainsKey("itensConfirmados") || draft.Fields.ContainsKey("os"));
        Assert.Contains(product,draft.Fields["itensRascunho"]);
        Assert.Equal("5",(await RefundStock(d,tag))[1]);
    }

    [Fact]
    public async Task ExpansionOpticsCancellationProtectsSettledOrRefinancedInstallments()
    {
        await using var db=Open("oticas");
        await using var tx=await db.Database.BeginTransactionAsync();
        var d=await Expanded(db,"oticas");
        var tag=Fresh();
        var client=await RefundClient(d,tag);
        var product=await StockedFrame(d,tag);
        foreach(var mode in new[]{"aberto","pago","renegociado"})
        {
            var sale=await AddExpanded(d,"vendas",("nome",mode+tag),("cliente",client),("produto",product),("quantidade","1"),
                ("meio","Crediário"),("parcelas","3"));
            await ActExpanded(d,"vendas",sale,"confirmar-venda");
            var ids=await db.ExpansionRecords.Where(r=>r.Kind=="receber" && r.Data.Contains(sale.ToString())).Select(r=>r.Id).ToListAsync();
            Assert.Equal(3,ids.Count);
            if(mode=="aberto")
            {
                await ActExpanded(d,"vendas",sale,"cancelar-venda",("motivo","Cliente desistiu"));
                foreach(var id in ids) Assert.Equal("Cancelado",(await d.ReadAsync("receber",id,ExpansionCt)).Record.State);
                Assert.Equal(100m,Assert.Single((await Sheet(d,sale)).History).Installments);
                Assert.Equal("5",(await RefundStock(d,tag))[1]);
                continue;
            }
            if(mode=="pago") await ActExpanded(d,"receber",ids[0],"liquidar",("valor","1"),("data",OpticalDay()),("meio","Pix"));
            else await ActExpanded(d,"receber",ids[0],"renegociar-titulo",("prazo",OpticalDay(10)),("parcelas","2"),("motivo","Prazo adicional"));
            await Assert.ThrowsAsync<InvalidData>(()=>ActExpanded(d,"vendas",sale,"cancelar-venda",("motivo","Teste")));
            Assert.Empty((await Sheet(d,sale)).History);
            Assert.Equal("Confirmada",(await d.ReadAsync("vendas",sale,ExpansionCt)).Record.State);
        }
        Assert.Equal("3",(await RefundStock(d,tag))[1]);
    }

    [Fact]
    public async Task ExpansionOpticsExchangeTracksConsumptionAndDoesNotRefundCash()
    {
        await using var db=Open("oticas");
        await using var tx=await db.Database.BeginTransactionAsync();
        var d=await Expanded(db,"oticas");
        var tag=Fresh();
        var client=await RefundClient(d,tag);
        var product=await StockedFrame(d,tag);
        var sale=await AddExpanded(d,"vendas",("nome","Inicial "+tag),("cliente",client),("produto",product),("quantidade","2"),("meio","Pix"));
        await ActExpanded(d,"vendas",sale,"confirmar-venda");
        var exchange=await AddExpanded(d,"trocas",("nome","Troca "+tag),("venda",sale.ToString()),("produto",product),
            ("quantidade","1"),("data",OpticalDay()),("obs","Ajuste de modelo"),("prazo",OpticalDay(14)));
        await ActExpanded(d,"trocas",exchange,"confirmar-troca");
        var exchangeData=await d.ReadAsync("trocas",exchange,ExpansionCt);
        Assert.Equal(client,exchangeData.Fields["cliente"]);
        var credit=Guid.Parse(exchangeData.Fields["credito"]);
        Assert.Equal("100",exchangeData.Fields["saldo"]);
        Assert.Equal(0m,Assert.Single((await Sheet(d,sale)).History).Cash);
        Assert.False(d.MayManage(d.Resolve("cashback"),(await d.ReadAsync("cashback",credit,ExpansionCt)).Record));
        Assert.Equal("4",(await RefundStock(d,tag))[1]);
        var other=await AddExpanded(d,"vendas",("nome","Outro "+tag),("cliente",client),("produto",product),("quantidade","1"),
            ("credito","20"),("meio","Dinheiro"));
        await ActExpanded(d,"vendas",other,"confirmar-venda");
        Assert.Equal("80",(await d.ReadAsync("trocas",exchange,ExpansionCt)).Fields["saldo"]);
        var byUse=new OpticalExchangeFilter("utilizado","uso",OpticalDay(),OpticalDay());
        var used=Assert.Single((await d.ListAsync("trocas",tag,1,ExpansionCt,byUse)).Items);
        Assert.Equal(exchange,used.Id);
        Assert.Equal("Parcialmente utilizado",used.State);
        Assert.DoesNotContain(d.Actions(d.Resolve("trocas"),used),a=>a.Key=="inutilizar-credito");
        Assert.Empty((await d.ListAsync("trocas",tag,1,ExpansionCt,byUse with { End=OpticalDay(-1),Start=null })).Items);
        await Assert.ThrowsAsync<InvalidData>(()=>ActExpanded(d,"trocas",exchange,"inutilizar-credito",("motivo","Já usado")));
        await ActExpanded(d,"vendas",other,"cancelar-venda",("motivo","Teste"));
        Assert.Equal("100",(await d.ReadAsync("trocas",exchange,ExpansionCt)).Fields["saldo"]);
        var uses=OpticalExchangeUse.Read((await d.ReadAsync("trocas",exchange,ExpansionCt)).Fields);
        Assert.Equal(new[]{20m,-20m},uses.Select(use=>use.Amount));
        Assert.All(uses,use=>Assert.Equal(other,use.Sale));
        Assert.Empty((await d.ListAsync("trocas",tag,1,ExpansionCt,byUse)).Items);
        Assert.Single((await d.ListAsync("trocas",tag,1,ExpansionCt,byUse with { Status="disponivel" })).Items);
        await ActExpanded(d,"trocas",exchange,"inutilizar-credito",("motivo","Acordo"));
        Assert.Equal("Inutilizado",(await d.ReadAsync("cashback",credit,ExpansionCt)).Record.State);
        Assert.Equal("4",(await RefundStock(d,tag))[1]);
        await ActExpanded(d,"vendas",sale,"devolver",("motivo","Segunda troca"),("destino","Crédito de troca"),("produto",product),("quantidade","1"));
        Assert.Equal("Devolvida",(await d.ReadAsync("vendas",sale,ExpansionCt)).Record.State);
        Assert.Equal("5",(await RefundStock(d,tag))[1]);
        Assert.Equal(2,(await Sheet(d,sale)).History.SelectMany(e=>e.Exchanges).Distinct().Count());
        Assert.Single((await Optic(d,"extrato-financeiro",("q","Inicial "+tag))).Rows);
        var last=(await Sheet(d,sale)).History.Last().Exchanges.Single();
        var record=await db.ExpansionRecords.SingleAsync(r=>r.Id==last);
        var details=(await d.ReadAsync("trocas",last,ExpansionCt)).Fields;
        details["prazo"]=OpticalDay(-1);
        record.Data=System.Text.Json.JsonSerializer.Serialize(details);
        await db.SaveChangesAsync();
        var expired=Assert.Single((await d.ListAsync("trocas",tag,1,ExpansionCt,new("vencido"))).Items);
        Assert.Equal(last,expired.Id);
        Assert.Equal("Vencido",expired.State);
        Assert.Equal("Vencido",(await d.ReadAsync("trocas",last,ExpansionCt)).Record.State);
        Assert.Empty((await d.ListAsync("trocas",tag,1,ExpansionCt,new("disponivel"))).Items);
        Assert.Empty(d.Actions(d.Resolve("trocas"),expired));
    }

    [Fact]
    public async Task ExpansionOpticsCancellationRebuildsServiceOrderReservationAndPermitsAnotherSale()
    {
        await using var db=Open("oticas");
        await using var tx=await db.Database.BeginTransactionAsync();
        var d=await Expanded(db,"oticas");
        var tag=Fresh();
        var client=await RefundClient(d,tag);
        var product=await StockedFrame(d,tag);
        var lab=await AddExpanded(d,"laboratorios",("nome","Laboratório "+tag),("status","Ativo"));
        const string page="ordens-servico";
        var order=await AddExpanded(d,page,("nome","OS "+tag),("cliente",client),("produto",product),("quantidade","2"),
            ("tipo","Óculos de grau"),("origem","Da loja"),("prazo",OpticalDay(3)));
        await ActExpanded(d,page,order,"laboratorio",("laboratorio",lab.ToString()),("previsao",OpticalDay(2)),("resultado","Sucesso"));
        await ActExpanded(d,page,order,"receber-lab");
        await ActExpanded(d,page,order,"conferir-par",("resultado","Aprovado"));
        var reserved=await RefundStock(d,tag);
        foreach(var round in new[]{"Uma","Duas"})
        {
            var sale=await AddExpanded(d,"vendas",("nome",round+tag),("cliente",client),("os",order.ToString()),("quantidade","1"),("meio","Pix"));
            await ActExpanded(d,"vendas",sale,"confirmar-venda");
            Assert.Equal("Entregue",(await d.ReadAsync(page,order,ExpansionCt)).Record.State);
            Assert.Equal("3",(await RefundStock(d,tag))[1]);
            if(round=="Duas") break;
            await ActExpanded(d,"vendas",sale,"cancelar-venda",("motivo","Revisar pedido"));
            var reset=await d.ReadAsync(page,order,ExpansionCt);
            Assert.Equal("Pronta",reset.Record.State);
            Assert.False(reset.Fields.ContainsKey("venda"));
            Assert.Equal(reserved,await RefundStock(d,tag));
        }
    }

    [Fact]
    public async Task ExpansionOpticsReturnDoesNotCreateStockForServicesOrReverseSpentRewards()
    {
        await using var db=Open("oticas");
        await using var tx=await db.Database.BeginTransactionAsync();
        var d=await Expanded(db,"oticas");
        var tag=Fresh();
        var client=await RefundClient(d,tag);
        var service=(await AddExpanded(d,"produtos",("nome","Serviço "+tag),("tipo","Armação"),("valor","40"),
            ("semEstoque","true"),("status","Ativo"))).ToString();
        var sale=await AddExpanded(d,"vendas",("nome","Primeira "+tag),("cliente",client),("produto",service),("meio","Pix"),
            ("quantidade","2"),("novoCashback","10"));
        await ActExpanded(d,"vendas",sale,"confirmar-venda");
        await ActExpanded(d,"vendas",sale,"devolver",("produto",service),("quantidade","1"),("motivo","Devolução parcial"));
        Assert.Equal(5m,Assert.Single((await Sheet(d,sale)).History).Bonus);
        var second=await AddExpanded(d,"vendas",("nome","Segunda "+tag),("cliente",client),("produto",service),("meio","Pix"),
            ("quantidade","1"),("credito","5"));
        await ActExpanded(d,"vendas",second,"confirmar-venda");
        await Assert.ThrowsAsync<InvalidData>(()=>ActExpanded(d,"vendas",sale,"devolver",("produto",service),("quantidade","1"),("motivo","Devolução")));
        Assert.Single((await Sheet(d,sale)).History);
        Assert.False(await db.ExpansionRecords.AnyAsync(r=>r.Kind=="estoque" && r.Data.Contains(service)));
        await ActExpanded(d,"vendas",second,"cancelar-venda",("motivo","Desfazer uso"));
        await ActExpanded(d,"vendas",sale,"devolver",("produto",service),("quantidade","1"),("motivo","Devolução"));
        Assert.Equal(0m,(await Sheet(d,sale)).Current);
    }

    [Fact]
    public async Task ExpansionOpticsExchangeListSeparatesArchivedDraftsAndPaymentDates()
    {
        await using var db=Open("oticas");
        await using var tx=await db.Database.BeginTransactionAsync();
        var d=await Expanded(db,"oticas");
        var tag=Fresh();
        var trade=await AddExpanded(d,"trocas",("nome","Troca "+tag),("data",OpticalDay(-2)));
        var filter=new OpticalExchangeFilter("rascunho","troca",OpticalDay(-2),OpticalDay(-2));
        Assert.Equal(trade,Assert.Single((await d.ListAsync("trocas",tag,1,ExpansionCt,filter)).Items).Id);
        Assert.Empty((await d.ListAsync("trocas",tag,1,ExpansionCt,filter with { Period="uso" })).Items);
        await Assert.ThrowsAsync<InvalidData>(()=>d.ListAsync("trocas",tag,1,ExpansionCt,filter with { Start=OpticalDay() }));
        await Assert.ThrowsAsync<InvalidData>(()=>d.ListAsync("trocas",tag,1,ExpansionCt,filter with { End="2026-02-30" }));
        await Assert.ThrowsAsync<InvalidData>(()=>d.ListAsync("trocas",tag,1,ExpansionCt,filter with { Status="x" }));
        await ActExpanded(d,"trocas",trade,"arquivar");
        Assert.Empty((await d.ListAsync("trocas",tag,1,ExpansionCt)).Items);
        var archived=Assert.Single((await d.ListAsync("trocas",tag,1,ExpansionCt,filter with {Status="apagado"})).Items);
        Assert.True(archived.Archived);
        Assert.False(d.MayManage(d.Resolve("trocas"),archived));
        Assert.Empty(d.Actions(d.Resolve("trocas"),archived));
    }

    [Fact]
    public async Task ExpansionOpticsCancellationChecksLinkedFiscalDocumentBeforeStockChanges()
    {
        await using var db=Open("oticas");
        await using var tx=await db.Database.BeginTransactionAsync();
        var d=await Expanded(db,"oticas");
        var tag=Fresh();
        var client=await RefundClient(d,tag);
        var product=await StockedFrame(d,tag);
        var sale=await AddExpanded(d,"vendas",("nome","Venda "+tag),("cliente",client),("produto",product),("quantidade","1"),("meio","Pix"));
        await ActExpanded(d,"vendas",sale,"confirmar-venda");
        var invoice=await AddExpanded(d,"fiscal",("nome","Nota "+tag),("tipo","NF-e"),("ambiente","Homologação demonstrativa"),
            ("data",OpticalDay()),("venda",sale.ToString()));
        var error=await Assert.ThrowsAsync<InvalidData>(()=>ActExpanded(d,"vendas",sale,"cancelar-venda",("motivo","Duplicada")));
        Assert.Contains("15 caracteres",error.Message);
        Assert.Equal("4",(await RefundStock(d,tag))[1]);
        await ActExpanded(d,"vendas",sale,"cancelar-venda",("motivo","Solicitação duplicada do vendedor"));
        Assert.Equal("5",(await RefundStock(d,tag))[1]);
        Assert.Equal("Rascunho",(await d.ReadAsync("fiscal",invoice,ExpansionCt)).Record.State);
    }
}
