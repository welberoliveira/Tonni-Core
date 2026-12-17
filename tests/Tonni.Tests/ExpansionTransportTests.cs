using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    private static async Task<string> FreightClient(ExpansionDirectory d)=>
        (await AddExpanded(d,"depositantes",("nome","Cliente "+Fresh()))).ToString();

    private static ExpansionInput FreightTable(string client,string perKm="2")=>ExpansionValues(("nome",Fresh()),("depositante",client),
        ("status","Ativo"),("inicio","2026-01-01"),("fim","2026-12-31"),("tarifa",perKm),("porKg","0.50"),("base","10"),
        ("fator","300"),("seguro","1"),("uf","mg"),("ibge","3170107"),("minimo","180"));

    private static ExpansionInput Quote(string client, Guid table,string date=FleetDay)=>ExpansionValues(("nome",Fresh()),("depositante",client),
        ("tabela",table.ToString()),("origem","Contagem"),("destino","Uberaba"),("uf","MG"),("ibge","3170107"),
        ("peso","10"),("distancia","100"),("data",date),("cubagem","0.2"),("mercadoria","1000"));

    private static decimal FreightAmount(Dictionary<string,string> data,string key="valor")=>
        decimal.Parse(data[key],CultureInfo.InvariantCulture);

    private static async Task<Guid> ApprovedFreight(ExpansionDirectory d,string client,string price="4")
    {
        var id=await AddExpanded(d,"cotacoes",("nome","Frete "+Fresh()),("depositante",client),("origem","A"),
            ("destino","B"),("peso","30"),("distancia","10"),("data",FleetDay),("tarifa",price));
        await ActExpanded(d,"cotacoes",id,"aprovar-servico");
        return id;
    }

    private static Task<Guid> BillFor(ExpansionDirectory d,string client)=>
        AddExpanded(d,"faturas-transporte",("nome","Mensal "+Fresh()),("depositante",client),
            ("competencia","2026-12"),("vencimento","2027-01-01"));

    [Fact]
    public async Task ExpansionTransportRouteKeepsStopsAndValidatesOvernightCollisions()
    {
        await using var db=FleetDb();
        await using var tx=await db.Database.BeginTransactionAsync();
        var d=await Expanded(db,"logistica");
        var driver=await DriverAsync(d);
        var car=await VehicleAsync(d);
        var route=ExpansionValues(("nome","Viagem "+Fresh()),("origem","A"),("destino","B"),("hora","23:30"),("duracao","90"),
            ("carga","800"),("estimativa","80"),("status","Ativo")) with { Grids=new(){
                ["paradas"]=[new(){["local"]="Pátio 1"},new(){["local"]="Pátio 2"}]
            }};
        var model=await d.SaveAsync("modelos-rota",null,route,[],ExpansionCt);
        var order=ExpansionValues(("veiculo",car),("condutor",driver),("data",FleetDay)) with {Version=1};
        await d.ActAsync("modelos-rota",model,"programar-rota",order,[],ExpansionCt);
        await d.ActAsync("modelos-rota",model,"programar-rota",order,[],ExpansionCt);
        var trip=Guid.Parse(Assert.Single(await d.TripsFromRouteAsync(model,ExpansionCt)).Value);
        var details=(await d.ReadAsync("viagens",trip,ExpansionCt)).Fields;
        Assert.Equal("2026-12-15",details["fim"]);
        Assert.Equal("01:00",details["ate"]);
        var stops=JsonSerializer.Deserialize<Dictionary<string,string>[]>(details["paradas"])!;
        Assert.Equal(new[]{"Pátio 1","Pátio 2"},stops.Select(s=>s["local"]));
        await Assert.ThrowsAsync<InvalidData>(()=>ActExpanded(d,"modelos-rota",model,"programar-rota",("veiculo",car),
            ("condutor",driver),("data","2026-12-15"),("hora","00:30")));
        await ActExpanded(d,"modelos-rota",model,"programar-rota",("veiculo",car),("condutor",driver),("data","2026-12-15"),("hora","01:00"));
        Assert.Equal(2,(await d.TripsFromRouteAsync(model,ExpansionCt)).Length);
        route.Fields!["origem"]="C";
        route.Fields!["carga"]="801";
        await d.SaveAsync("modelos-rota",model,route with {Version=3,Operation=Guid.NewGuid()},[],ExpansionCt);
        Assert.Equal("A",(await d.ReadAsync("viagens",trip,ExpansionCt)).Fields["origem"]);
        await Assert.ThrowsAsync<InvalidData>(()=>ActExpanded(d,"modelos-rota",model,"programar-rota",("veiculo",car),
            ("condutor",driver),("data","2026-12-16")));
    }

    [Fact]
    public async Task ExpansionTransportFreightRateChecksDestinationClientPeriodAndMinimum()
    {
        await using var db=FleetDb();
        await using var tx=await db.Database.BeginTransactionAsync();
        var s=await Expanded(db,"logistica");
        var client=await FreightClient(s);
        var table=await s.SaveAsync("tabelas-frete",null,FreightTable(client),[],ExpansionCt);
        var quote=Quote(client,table);
        var preview=await s.PreviewTransportAsync("cotacoes",quote,ExpansionCt);
        Assert.Equal(60m,FreightAmount(preview,"pesoCobravel"));
        Assert.Equal(250m,FreightAmount(preview));
        Assert.Empty((await s.ListAsync("cotacoes",quote.Fields!["nome"],1,ExpansionCt)).Items);
        quote.Fields["distancia"]="5";
        quote.Fields["valor"]="0";
        var id=await s.SaveAsync("cotacoes",null,quote,[],ExpansionCt);
        var data=(await s.ReadAsync("cotacoes",id,ExpansionCt)).Fields;
        Assert.Equal(180m,FreightAmount(data));
        Assert.Equal(120m,FreightAmount(data,"complemento"));
        var other=await FreightClient(s);
        foreach(var (key,value) in new[]{("data","2027-01-01"),("ibge","100"),("uf","SP"),("depositante",other),("tarifa","1")})
        {
            var bad=Quote(client,table);
            bad.Fields![key]=value;
            await Assert.ThrowsAsync<InvalidData>(()=>s.SaveAsync("cotacoes",null,bad,[],ExpansionCt));
        }
        await s.SaveAsync("tabelas-frete",table,FreightTable(client,"5") with {Version=1},[],ExpansionCt);
        await Assert.ThrowsAsync<InvalidData>(()=>ActExpanded(s,"cotacoes",id,"aprovar-servico"));
        Assert.Equal("Rascunho",(await s.ReadAsync("cotacoes",id,ExpansionCt)).Record.State);
    }

    [Fact]
    public async Task ExpansionTransportStorageRuleLocksModeRejectsOverlapAndUsesAllowance()
    {
        await using var db=FleetDb();
        await using var tx=await db.Database.BeginTransactionAsync();
        var d=await Expanded(db,"logistica");
        var client=await FreightClient(d);
        ExpansionInput Rule(string start,string mode="Diária")=>ExpansionValues(("nome",Fresh()),("depositante",client),
            ("inicio",start),("modo",mode),("status","Ativo"),("franquia","2"),("minimo","18"),("custo","12.50"));
        var first=Rule("2026-01-01");
        first.Fields!["fim"]="2026-12-31";
        var rate=await d.SaveAsync("regras-armazenagem",null,first,[],ExpansionCt);
        await Assert.ThrowsAsync<InvalidData>(()=>d.SaveAsync("regras-armazenagem",null,Rule("2026-12-31"),[],ExpansionCt));
        await d.SaveAsync("regras-armazenagem",null,Rule("2027-01-01"),[],ExpansionCt);
        await Assert.ThrowsAsync<InvalidData>(()=>d.SaveAsync("regras-armazenagem",rate,Rule("2026-01-01","Serviço") with {Version=1},[],ExpansionCt));
        var input=ExpansionValues(("nome",Fresh()),("depositante",client),("regra",rate.ToString()),("competencia","2026-12"),
            ("quantidade","6"),("data",FleetDay));
        Assert.Equal(50m,FreightAmount(await d.PreviewTransportAsync("faturamento",input,ExpansionCt)));
        input.Fields!["quantidade"]="3";
        Assert.Equal(18m,FreightAmount(await d.PreviewTransportAsync("faturamento",input,ExpansionCt)));
        input.Fields["data"]="2026-11-01";
        await Assert.ThrowsAsync<InvalidData>(()=>d.SaveAsync("faturamento",null,input,[],ExpansionCt));
    }

    [Fact]
    public async Task ExpansionTransportBillRejectsChangedPreviewAndDuplicateBinding()
    {
        await using var db=FleetDb();
        await using var tx=await db.Database.BeginTransactionAsync();
        var d=await Expanded(db,"logistica");
        var client=await FreightClient(d);
        var first=await ApprovedFreight(d,client);
        var stale=await BillFor(d,client);
        var second=await ApprovedFreight(d,client,"5");
        var different=await ApprovedFreight(d,await FreightClient(d));
        await Assert.ThrowsAsync<InvalidData>(()=>ActExpanded(d,"faturas-transporte",stale,"emitir-fatura"));
        Assert.Equal("Aprovado",(await d.ReadAsync("cotacoes",first,ExpansionCt)).Record.State);
        var bill=await BillFor(d,client);
        var concurrent=await BillFor(d,client);
        var issue=ExpansionValues() with {Version=1};
        await d.ActAsync("faturas-transporte",bill,"emitir-fatura",issue,[],ExpansionCt);
        await d.ActAsync("faturas-transporte",bill,"emitir-fatura",issue,[],ExpansionCt);
        Assert.Equal(90m,FreightAmount((await d.ReadAsync("faturas-transporte",bill,ExpansionCt)).Fields));
        await Assert.ThrowsAsync<InvalidData>(()=>ActExpanded(d,"faturas-transporte",concurrent,"emitir-fatura"));
        await Assert.ThrowsAsync<InvalidData>(()=>ActExpanded(d,"cotacoes",first,"reabrir-servico",("motivo","Teste")));
        foreach(var source in new[]{first,second})
        {
            var item=await d.ReadAsync("cotacoes",source,ExpansionCt);
            Assert.Equal("Faturado",item.Record.State);
            Assert.Equal(bill.ToString(),item.Fields["fatura"]);
            Assert.False(d.MayManage(d.Resolve("cotacoes"),item.Record));
        }
        Assert.Equal("Aprovado",(await d.ReadAsync("cotacoes",different,ExpansionCt)).Record.State);
        await ActExpanded(d,"faturas-transporte",bill,"cancelar-fatura",("motivo","Conferir composição"));
        // Mesmo com os mesmos valores, os serviços voltaram com novas versões.
        await Assert.ThrowsAsync<InvalidData>(()=>ActExpanded(d,"faturas-transporte",concurrent,"emitir-fatura"));
        Assert.Equal("Aprovado",(await d.ReadAsync("cotacoes",first,ExpansionCt)).Record.State);
    }

    [Fact]
    public async Task ExpansionTransportReceiptUsesOnlyOutstandingBalanceAndReversesLastPayment()
    {
        await using var db=FleetDb();
        await using var tx=await db.Database.BeginTransactionAsync();
        var d=await Expanded(db,"logistica");
        var client=await FreightClient(d);
        await ApprovedFreight(d,client);
        var bill=await BillFor(d,client);
        await ActExpanded(d,"faturas-transporte",bill,"emitir-fatura");
        Task<Guid> Pay(string amount,string reference)=>ActExpanded(d,"faturas-transporte",bill,"receber-fatura",
            ("data",DateTime.Today.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture)),("valor",amount),("referencia",reference));
        await Pay("15.25","Recibo 1");
        await Assert.ThrowsAsync<InvalidData>(()=>Pay("15.25","recibo 1"));
        await Assert.ThrowsAsync<InvalidData>(()=>Pay("24.76","Recibo 2"));
        await Assert.ThrowsAsync<InvalidData>(()=>ActExpanded(d,"faturas-transporte",bill,"cancelar-fatura",("motivo","Teste")));
        await Pay("24.75","Recibo 2");
        Assert.Equal("Quitada",(await d.ReadAsync("faturas-transporte",bill,ExpansionCt)).Record.State);
        await ActExpanded(d,"faturas-transporte",bill,"estornar-recebimento",("motivo","Duplicidade"));
        var read=await d.ReadAsync("faturas-transporte",bill,ExpansionCt);
        Assert.Equal(24.75m,FreightAmount(read.Fields,"saldo"));
        Assert.Equal("Duplicidade",TransportPayment.Read(read.Fields)[1].Reversal);
        Assert.Equal("Parcial",read.Record.State);
    }

    [Fact]
    public async Task ExpansionTransportShowsPhysicalInventoryAndCompletedDelivery()
    {
        await using var db=FleetDb();
        await using var tx=await db.Database.BeginTransactionAsync();
        var admin=await Expanded(db,"logistica");
        var client=await FreightClient(admin);
        var name=(await admin.ReadAsync("depositantes",Guid.Parse(client),ExpansionCt)).Record.Name;
        var today=DateTime.Today.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture);
        var lot=await AddExpanded(admin,"recebimento",("nome","Produto"),("depositante",client),("lote",Fresh()),
            ("data",today),("local","A-02"),("custo","40"),("quantidade","5"));
        await AddExpanded(admin,"paletes",("nome",Fresh()),("lote",lot.ToString()),("local","A-02"),("status","Em uso"));
        var label="Pedido "+Fresh();
        var order=await AddExpanded(admin,"pedidos",("nome",label),("lote",lot.ToString()),("quantidade","1"),("data",today));
        await ActExpanded(admin,"pedidos",order,"separar");
        await ActExpanded(admin,"pedidos",order,"romaneio",("veiculo",await VehicleAsync(admin)),("destino","Loja"),("previsao",today));
        var delivery=Assert.Single((await admin.ListAsync("entregas",label,1,ExpansionCt)).Items);
        await ActExpanded(admin,"entregas",delivery.Id,"entregar",("recebedor","Teste"),("nota","9"));
        var report=await ExpansionTransportReports.ReadAsync(admin,"painel-transporte",today[..7],null,null,ExpansionCt);
        var stock=Assert.Single(report.Sections.Single(s=>s.Title=="Estoque por depositante").Rows,r=>r.Cells[0]==name);
        Assert.Equal("1",stock.Cells[2]);
        Assert.Equal("1",stock.Cells[3]);
        Assert.Contains("160,00",stock.Cells[5]);
        Assert.Equal("0",stock.Cells[6]);
        var row=Assert.Single(report.Sections.Single(s=>s.Title=="Entregas do mês").Rows,r=>r.Cells[0]==delivery.Name);
        Assert.Equal("No prazo",row.Cells[3]);
        Assert.Equal("9",row.Cells[4]);
    }

    [Fact]
    public async Task ExpansionTransportDashboardLimitsFinancialDataAndKeepsTripMetrics()
    {
        await using var db=FleetDb();
        await using var tx=await db.Database.BeginTransactionAsync();
        var worker=await SignIn(db,"tecnico");
        var product=Products.Find("logistica")!;
        var admin=new ExpansionDirectory(db,await SignIn(db,"admin",worker.CompanyId,worker.BranchId),product,new(null,0,false));
        var ops=new ExpansionDirectory(db,worker,product,new(null,0,false));
        var car=await VehicleAsync(admin);
        var driver=await DriverAsync(admin);
        var name=(await admin.ReadAsync("frota",Guid.Parse(car),ExpansionCt)).Record.Name;
        var id=await AddExpanded(admin,"viagens",("nome",Fresh()),("veiculo",car),("condutor",driver),("data",FleetDay),("hora","08:00"),
            ("fim",FleetDay),("ate","15:00"),("origem","A"),("destino","B"),("estimativa","130"),("pedagios","100"));
        await LeaveAsync(admin,id);
        await ReturnAsync(admin,id);
        var full=await ExpansionTransportReports.ReadAsync(admin,"painel-transporte","2026-12",null,null,ExpansionCt);
        var cpk=Assert.Single(full.Sections.Single(s=>s.Title=="Custo por km").Rows,r=>r.Cells[0]==name);
        Assert.Contains("1,00",cpk.Cells[3]);
        Assert.Equal(12,full.Sections.Single(s=>s.Title=="Últimos 12 meses").Rows.Length);
        var limited=await ExpansionTransportReports.ReadAsync(ops,"painel-transporte","2026-12",null,null,ExpansionCt);
        Assert.False(limited.Finance);
        Assert.DoesNotContain("Faturado",limited.Totals.Keys);
        Assert.DoesNotContain(limited.Sections,s=>s.Columns.Contains("Valor em estoque"));
        Assert.Equal(limited.Clients,limited.Sections.Any(s=>s.Title=="Estoque por depositante"));
        Assert.DoesNotContain(limited.Sections,s=>s.Title=="Custo por km");
        await Assert.ThrowsAsync<AccessDenied>(()=>ExpansionTransportReports.ReadAsync(ops,"conciliacao-armazenagem","2026-12",null,null,ExpansionCt));
        await Assert.ThrowsAsync<InvalidData>(()=>ExpansionTransportReports.ReadAsync(admin,"painel-transporte","2026-13",null,null,ExpansionCt));
    }
}
