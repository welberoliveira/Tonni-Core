using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    private const string ShopOrders="ordens-oficina",HaulOrders="ordens-transporte",ServiceList="servicos-oficina";
    private static ExpansionInput ServiceTerms(string key,string area="Ambas",string price="75")=>
        ExpansionValues(("nome","Manutenção "+key),("codigo",key),("area",area),("preco",price),("custo","30"),("unidade","Hora"),("status","Ativo"));
    private static Task<Guid> WorkServiceAsync(ExpansionDirectory d,string? key=null)=>
        d.SaveAsync(ServiceList,null,ServiceTerms(key??Fresh()),[],ExpansionCt);
    private static ExpansionInput WorkInput(string client,Guid service,string payment="Fatura mensal")=>
        ExpansionValues(("nome","Ordem "+Fresh()),("entrada","2025-12-03T08:00"),("depositante",client),("pagamento",payment),
            ("tipo","Particular"),("prioridade","Normal"),("operacao","Serviço"),("previsao","2025-12-03T12:00"),
            ("terceiros","5"),("desconto","7"),("acrescimo","2"),("taxaComissao","10"),("valor","9999")) with
        {Grids=new(){
            ["servicosOS"]=[new(){["servico"]=service.ToString(),["quantidade"]="1.5",["desconto"]="2.50",["preco"]="1"}],
            ["produtosOS"]=[new(){["tipo"]="Peça",["item"]="Filtro de cabine",["quantidade"]="2",["preco"]="10",["custo"]="3"}]
        }};
    private static async Task AuthorizeWorkAsync(ExpansionDirectory d,string kind,Guid order)
    {
        await ActExpanded(d,kind,order,"enviar-os");
        await ActExpanded(d,kind,order,"autorizar-os",("autorizacao","Aprovado pelo cliente"));
    }
    private static async Task DeliverWorkAsync(ExpansionDirectory d,Guid order)
    {
        await AuthorizeWorkAsync(d,ShopOrders,order);
        await ActExpanded(d,ShopOrders,order,"iniciar-os");
        await ActExpanded(d,ShopOrders,order,"finalizar-os",("executado","Revisão concluída"));
        await ActExpanded(d,ShopOrders,order,"entregar-os",("entrega","2025-12-03T12:30"),("recebidoPor","Cliente"));
    }

    [Fact]
    public async Task ExpansionTransportOrderPricesAreServerSideAndApprovalLocksCatalogSnapshot()
    {
        await using var db=FleetDb();
        await using var tx=await db.Database.BeginTransactionAsync();
        var d=await Expanded(db,"logistica");
        var key=Fresh();
        var service=await WorkServiceAsync(d,key);
        var input=WorkInput(await FreightClient(d),service);
        var preview=await d.PreviewTransportAsync(ShopOrders,input,ExpansionCt);
        Assert.Equal(125m,FreightAmount(preview));
        Assert.Equal(56m,FreightAmount(preview,"custo"));
        Assert.Equal(12.5m,FreightAmount(preview,"comissao"));
        Assert.Equal(56.5m,FreightAmount(preview,"margem"));
        var order=await d.SaveAsync(ShopOrders,null,input,[],ExpansionCt);
        Assert.Equal(order,await d.SaveAsync(ShopOrders,null,input,[],ExpansionCt));
        var detail=await d.ReadAsync(ShopOrders,order,ExpansionCt);
        Assert.Equal(preview["itensOS"],detail.Fields["itensOS"]);
        Assert.Equal(2,LogisticsOrders.Lines(detail.Fields).Count);
        await ActExpanded(d,ShopOrders,order,"enviar-os");
        var offer=ServiceTerms(key) with {Version=1};
        offer.Fields!["promocao"]="65";
        offer.Fields["ate"]=DateTime.Today.ToString("yyyy-MM-dd");
        await d.SaveAsync(ServiceList,service,offer,[],ExpansionCt);
        await Assert.ThrowsAsync<InvalidData>(()=>ActExpanded(d,ShopOrders,order,"autorizar-os",("autorizacao","Antiga")));
        await ActExpanded(d,ShopOrders,order,"revisar-os",("motivo","Atualizar preço"));
        await d.SaveAsync(ShopOrders,order,input with {Version=3,Operation=Guid.NewGuid()},[],ExpansionCt);
        await AuthorizeWorkAsync(d,ShopOrders,order);
        await d.SaveAsync(ServiceList,service,ServiceTerms(key,price:"90") with {Version=2},[],ExpansionCt);
        Assert.Equal(110m,FreightAmount((await d.ReadAsync(ShopOrders,order,ExpansionCt)).Fields));
        await Assert.ThrowsAsync<InvalidData>(()=>ActExpanded(d,ShopOrders,order,"arquivar"));
    }

    [Fact]
    public async Task ExpansionTransportOrderBlocksVehicleAndBoxUntilCompletionOrCancellation()
    {
        await using var db=FleetDb();
        await using var tx=await db.Database.BeginTransactionAsync();
        var d=await Expanded(db,"logistica");
        var car=await VehicleAsync(d);
        var vehicle=Guid.Parse(car);
        var input=WorkInput(await FreightClient(d),await WorkServiceAsync(d));
        input.Fields!["veiculo"]=car;
        input.Fields["box"]="Box 1";
        input.Fields["kmEntrada"]="5000";
        var order=await d.SaveAsync(ShopOrders,null,input,[],ExpansionCt);
        await AuthorizeWorkAsync(d,ShopOrders,order);
        await ActExpanded(d,ShopOrders,order,"iniciar-os");
        var busy=await d.ReadAsync("frota",vehicle,ExpansionCt);
        Assert.Equal("Na oficina",busy.Record.State);
        Assert.False(d.MayManage(d.Resolve("frota"),busy.Record));
        var other=WorkInput(await FreightClient(d),await WorkServiceAsync(d));
        other.Fields!["box"]="Box 1";
        var second=await d.SaveAsync(ShopOrders,null,other,[],ExpansionCt);
        await AuthorizeWorkAsync(d,ShopOrders,second);
        await ActExpanded(d,ShopOrders,order,"aguardar-os",("motivo","Aguardando entrega da peça"));
        await Assert.ThrowsAsync<InvalidData>(()=>ActExpanded(d,ShopOrders,second,"iniciar-os"));
        await ActExpanded(d,ShopOrders,order,"retomar-os");
        await Assert.ThrowsAsync<InvalidData>(()=>ActExpanded(d,ShopOrders,order,"finalizar-os",("executado","OK"),("kmSaida","10")));
        await ActExpanded(d,ShopOrders,order,"cancelar-os",("motivo","Cliente desistiu"));
        Assert.Equal("Disponível",(await d.ReadAsync("frota",vehicle,ExpansionCt)).Record.State);
        await ActExpanded(d,ShopOrders,second,"iniciar-os");
        await ActExpanded(d,ShopOrders,second,"finalizar-os",("executado","Ajuste"));
        Assert.Equal("Terminada",(await d.ReadAsync(ShopOrders,second,ExpansionCt)).Record.State);
        await Assert.ThrowsAsync<InvalidData>(()=>ActExpanded(d,ShopOrders,second,"entregar-os",("entrega","2025-11-01T10:00"),("recebidoPor","Teste")));
    }

    [Fact]
    public async Task ExpansionTransportOrderBillingIgnoresCashAndFreeOrdersAndRestoresAfterReversal()
    {
        await using var db=FleetDb();
        await using var tx=await db.Database.BeginTransactionAsync();
        var d=await Expanded(db,"logistica");
        var client=await FreightClient(d);
        var item=await WorkServiceAsync(d);
        var monthly=await d.SaveAsync(ShopOrders,null,WorkInput(client,item),[],ExpansionCt);
        Task<Guid> Bill()=>AddExpanded(d,"faturas-transporte",("nome","Fatura "+Fresh()),("depositante",client),
            ("competencia","2025-12"),("vencimento","2026-01-05"));
        foreach(var condition in new[]{"Sem cobrança","À vista"})
        {
            var other=await d.SaveAsync(ShopOrders,null,WorkInput(client,item,condition),[],ExpansionCt);
            await DeliverWorkAsync(d,other);
        }
        await Assert.ThrowsAsync<InvalidData>(Bill);
        await DeliverWorkAsync(d,monthly);
        var orderCode=(await d.ReadAsync(ShopOrders,monthly,ExpansionCt)).Fields["comanda"];
        async Task<string> Pending()=>(await LogisticsOrderBoard.ReadAsync(d,new(orderCode),ExpansionCt)).Indicators["A faturar"];
        Assert.Contains("125,00",await Pending());
        var bill=await Bill();
        var amounts=(await d.ReadAsync("faturas-transporte",bill,ExpansionCt)).Fields;
        Assert.Equal(125m,FreightAmount(amounts));
        Assert.Equal(125m,FreightAmount(amounts,"ordens"));
        var report=await ExpansionTransportReports.ReadAsync(d,"conciliacao-armazenagem","2025-12",null,"Aprovado",ExpansionCt);
        Assert.Contains(report.Sections[0].Rows,r=>r.Link==ShopOrders+"/"+monthly);
        await ActExpanded(d,"faturas-transporte",bill,"emitir-fatura");
        await Assert.ThrowsAsync<InvalidData>(Bill);
        Assert.DoesNotContain("125,00",await Pending());
        Assert.Equal("Faturado",(await d.ReadAsync(ShopOrders,monthly,ExpansionCt)).Record.State);
        await ActExpanded(d,"faturas-transporte",bill,"cancelar-fatura",("motivo","Corrigir prazo"));
        var restored=await d.ReadAsync(ShopOrders,monthly,ExpansionCt);
        Assert.Equal("Entregue",restored.Record.State);
        Assert.False(restored.Fields.ContainsKey("fatura"));
        Assert.Contains("125,00",await Pending());
        Assert.NotEqual(bill,await Bill());
    }

    [Fact]
    public async Task ExpansionTransportOrderKeepsTripRouteAndWaitsForReturn()
    {
        await using var db=FleetDb();
        await using var tx=await db.Database.BeginTransactionAsync();
        var d=await Expanded(db,"logistica");
        var place="Matriz "+Fresh();
        var address=await AddExpanded(d,"locais-frota",("nome",place),("endereco","Rua A"),("status","Ativo"));
        var reason=await AddExpanded(d,"motivos-frota",("nome","Entrega "+Fresh()),("status","Ativo"));
        var trip=await AddExpanded(d,"viagens",("nome",Fresh()),("veiculo",await VehicleAsync(d)),("condutor",await DriverAsync(d)),
            ("data",FleetDay),("fim",FleetDay),("hora","08:00"),("ate","15:00"),("origem","ignorar"),
            ("origemId",address.ToString()),("destino","B"),("motivoId",reason.ToString()));
        var route=(await d.ReadAsync("viagens",trip,ExpansionCt)).Fields;
        Assert.Equal(place+" · Rua A",route["origem"]);
        Assert.StartsWith("Entrega",route["motivo"]);
        await Assert.ThrowsAsync<InvalidData>(()=>ActExpanded(d,"locais-frota",address,"arquivar"));
        var input=WorkInput(await FreightClient(d),await WorkServiceAsync(d));
        input.Fields!["viagem"]=trip.ToString();
        input.Fields["origem"]="A";
        input.Fields["destino"]="B";
        await Assert.ThrowsAsync<InvalidData>(()=>d.SaveAsync(HaulOrders,null,input,[],ExpansionCt));
        input.Fields["origem"]=route["origem"];
        var order=await d.SaveAsync(HaulOrders,null,input,[],ExpansionCt);
        await AuthorizeWorkAsync(d,HaulOrders,order);
        await Assert.ThrowsAsync<InvalidData>(()=>ActExpanded(d,"viagens",trip,"cancelar-agenda"));
        await ActExpanded(d,HaulOrders,order,"iniciar-os");
        Task<Guid> Finish()=>ActExpanded(d,HaulOrders,order,"finalizar-os",("executado","Entrega"));
        await Assert.ThrowsAsync<InvalidData>(Finish);
        await LeaveAsync(d,trip);
        await ReturnAsync(d,trip);
        await Finish();
        Assert.Equal("Terminada",(await d.ReadAsync(HaulOrders,order,ExpansionCt)).Record.State);
    }

    [Fact]
    public async Task ExpansionTransportOrderFiltersSearchAndPermissions()
    {
        await using var db=FleetDb();
        await using var tx=await db.Database.BeginTransactionAsync();
        var worker=await SignIn(db,"tecnico");
        var product=Products.Find("logistica")!;
        var d=new ExpansionDirectory(db,await SignIn(db,"admin",worker.CompanyId,worker.BranchId),product,new(null,0,false));
        var ops=new ExpansionDirectory(db,worker,product,new(null,0,false));
        foreach(var key in new[]{ShopOrders,HaulOrders,ServiceList,"painel-ordens"})
            Assert.Throws<AccessDenied>(()=>ops.Resolve(key));
        var keyId=Fresh();
        var order=await d.SaveAsync(ShopOrders,null,WorkInput(await FreightClient(d),await WorkServiceAsync(d,keyId)),[],ExpansionCt);
        var result=await LogisticsOrderBoard.ReadAsync(d,new("manutencao "+keyId,Status:"Orçamento",Area:ShopOrders,Mode:"kanban"),ExpansionCt);
        Assert.Equal(order,Assert.Single(result.Rows).Id);
        Assert.True(result.Rows[0].Late);
        await Assert.ThrowsAsync<InvalidData>(()=>LogisticsOrderBoard.ReadAsync(d,new(Start:"2026-01-01",End:"2025-12-31"),ExpansionCt));
        await ActExpanded(d,ShopOrders,order,"arquivar");
        Assert.Empty((await LogisticsOrderBoard.ReadAsync(d,new(keyId),ExpansionCt)).Rows);
        Assert.Equal(order,Assert.Single((await LogisticsOrderBoard.ReadAsync(d,new(keyId,Status:"Excluída"),ExpansionCt)).Rows).Id);
    }

    [Fact]
    public async Task ExpansionTransportOrderRejectsInvalidItemsAndRequiresCustomerForBilling()
    {
        await using var db=FleetDb();
        await using var tx=await db.Database.BeginTransactionAsync();
        var d=await Expanded(db,"logistica");
        var service=await d.SaveAsync(ServiceList,null,ServiceTerms(Fresh(),"Transporte"),[],ExpansionCt);
        var input=WorkInput(await FreightClient(d),service);
        Task<Guid> Save()=>d.SaveAsync(ShopOrders,null,input,[],ExpansionCt);
        await Assert.ThrowsAsync<InvalidData>(Save);
        input.Grids!.Remove("servicosOS");
        var line=input.Grids["produtosOS"][0];
        line["desconto"]="99";
        await Assert.ThrowsAsync<InvalidData>(Save);
        line["desconto"]="0";
        input.Fields!["consumidor"]="true";
        await Assert.ThrowsAsync<InvalidData>(Save);
        input.Fields.Remove("depositante");
        await Assert.ThrowsAsync<InvalidData>(Save);
        input.Fields["pagamento"]="À vista";
        var order=await Save();
        await ActExpanded(d,ShopOrders,order,"enviar-os");
        await ActExpanded(d,ShopOrders,order,"recusar-os",("motivo","Cliente não aprovou"));
        Assert.Equal("Reprovada",(await d.ReadAsync(ShopOrders,order,ExpansionCt)).Record.State);
        await ActExpanded(d,ShopOrders,order,"revisar-os",("motivo","Segundo orçamento"));
        Assert.Equal("Orçamento",(await d.ReadAsync(ShopOrders,order,ExpansionCt)).Record.State);
    }
}
