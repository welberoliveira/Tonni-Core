using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Infrastructure;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    private const string FleetDay="2026-12-14";
    private static TonniDb FleetDb() => Open("logistica");
    private static async Task<string> VehicleAsync(ExpansionDirectory s) =>
        (await AddExpanded(s,"frota",("nome","Caminhão "+Fresh()),("placa",Fresh()),("km","100"),
            ("status","Disponível"),("carga","800"),("tanque","90"),("meta","9"))).ToString();
    private static async Task<string> DriverAsync(ExpansionDirectory s,string expires="2030-01-01") =>
        (await AddExpanded(s,"motoristas",("nome","Condutor "+Fresh()),("cnh",Fresh()),("categoria","D"),
            ("validade",expires),("status","Ativo"))).ToString();

    private static Task<Guid> BookingAsync(ExpansionDirectory s,string car,string driver,string from="08:00",string to="16:00") =>
        AddExpanded(s,"reservas-frota",("nome",Fresh()),("veiculo",car),("condutor",driver),("data",FleetDay),
            ("hora",from),("fim",FleetDay),("ate",to),("solicitante","Comercial"),("motivo","Rota"),("destino","Uberaba"));

    private static Task<Guid> TripAsync(ExpansionDirectory s,string car,string driver,string booking="",string load="50") =>
        AddExpanded(s,"viagens",("nome",Fresh()),("veiculo",car),("condutor",driver),("data",FleetDay),("hora","08:00"),
            ("fim",FleetDay),("ate","16:00"),("origem","A"),("destino","B"),("reserva",booking),
            ("tarifa","2.50"),("pedagios","18"),("carga",load));

    private static Task<Guid> LeaveAsync(ExpansionDirectory s,Guid id,string km="100",string when="08:00") =>
        ActExpanded(s,"viagens",id,"sair",("saida",FleetDay),("horaSaida",when),("kmSaida",km));

    private static Task<Guid> ReturnAsync(ExpansionDirectory s,Guid id,string km="200",string when="13:00") =>
        ActExpanded(s,"viagens",id,"retornar",("retorno",FleetDay),("horaRetorno",when),("kmRetorno",km));

    private static Task<FleetView> FleetQueryAsync(ExpansionDirectory s,string key,string car,bool alerts=false) =>
        ExpansionFleetViews.ReadAsync(s,key,new(car,Alerts:alerts),ExpansionCt);

    [Fact]
    public async Task ExpansionFleetRefusesDuplicatePlateAndManualStatusOrMileageOverride()
    {
        await using var db=FleetDb();
        await using var tx=await db.Database.BeginTransactionAsync();
        var s=await Expanded(db,"logistica");
        var plate="QA"+Fresh();
        ExpansionInput Form(string p,string km,string state="Disponível")=>ExpansionValues(("nome",Fresh()),("placa",p),
            ("km",km),("status",state));
        var car=await s.SaveAsync("frota",null,Form(plate,"12"),[],ExpansionCt);
        await Assert.ThrowsAsync<InvalidData>(()=>s.SaveAsync("frota",null,Form(plate.ToLowerInvariant().Insert(2,"-"),"20"),[],ExpansionCt));
        await Assert.ThrowsAsync<InvalidData>(()=>s.SaveAsync("frota",car,Form(plate,"12","Em rota") with {Version=1},[],ExpansionCt));
        var reading=await AddExpanded(s,"leituras",("nome",Fresh()),("veiculo",car.ToString()),("data",FleetDay),("hora","12:00"),("km","47"));
        await ActExpanded(s,"leituras",reading,"ler-km");
        await Assert.ThrowsAsync<ConcurrentEdit>(()=>s.SaveAsync("frota",car,Form(plate,"47") with {Version=1},[],ExpansionCt));
        await Assert.ThrowsAsync<InvalidData>(()=>s.SaveAsync("frota",car,Form(plate,"99") with {Version=2},[],ExpansionCt));
        await s.SaveAsync("frota",car,Form(plate,"47","Em manutenção") with {Version=2},[],ExpansionCt);
        var final=await s.ReadAsync("frota",car,ExpansionCt);
        Assert.Equal("Em manutenção",final.Record.State);
        Assert.Equal("2026-12-14 12:00",final.Fields["marco"]);
        Assert.Equal("47",final.Fields["km"]);
    }

    [Fact]
    public async Task ExpansionFleetRejectsCalendarConflictsWithEitherResourceAndAllowsAdjacentBookings()
    {
        await using var db=FleetDb();
        await using var tx=await db.Database.BeginTransactionAsync();
        var s=await Expanded(db,"logistica");
        var car=await VehicleAsync(s);
        var driver=await DriverAsync(s);
        var other=await VehicleAsync(s);
        var second=await DriverAsync(s);
        var first=await BookingAsync(s,car,driver);
        await Assert.ThrowsAsync<InvalidData>(()=>BookingAsync(s,car,second,"15:59","18:00"));
        await Assert.ThrowsAsync<InvalidData>(()=>BookingAsync(s,other,driver));
        await Assert.ThrowsAsync<InvalidData>(()=>BookingAsync(s,other,second,"24:30"));
        await Assert.ThrowsAsync<InvalidData>(()=>BookingAsync(s,other,second,"09:00","09:00"));
        await Assert.ThrowsAsync<InvalidData>(()=>TripAsync(s,other,driver,first.ToString()));
        await Assert.ThrowsAsync<InvalidData>(()=>TripAsync(s,car,driver,first.ToString(),"900"));
        await BookingAsync(s,car,driver,"16:00","17:00");
        var expired=await DriverAsync(s,"2026-12-13");
        await Assert.ThrowsAsync<InvalidData>(()=>TripAsync(s,other,expired));
        var trip=await TripAsync(s,car,driver,first.ToString());
        await Assert.ThrowsAsync<InvalidData>(()=>TripAsync(s,car,driver,first.ToString()));
        await Assert.ThrowsAsync<InvalidData>(()=>ActExpanded(s,"reservas-frota",first,"cancelar-agenda",("justificativa","Teste")));
        await ActExpanded(s,"viagens",trip,"cancelar-agenda",("justificativa","Adiada"));
        await ActExpanded(s,"reservas-frota",first,"cancelar-agenda",("justificativa","Adiada"));
        await TripAsync(s,car,second);
    }

    [Fact]
    public async Task ExpansionFleetMovesTripVehicleAndReservationOnceAndLocksDispatch()
    {
        await using var db=FleetDb();
        await using var tx=await db.Database.BeginTransactionAsync();
        var s=await Expanded(db,"logistica");
        var car=await VehicleAsync(s);
        var driver=await DriverAsync(s);
        var booking=await BookingAsync(s,car,driver);
        var trip=await TripAsync(s,car,driver,booking.ToString());
        var owner=await AddExpanded(s,"depositantes",("nome",Fresh()));
        var stock=await AddExpanded(s,"recebimento",("nome",Fresh()),("depositante",owner.ToString()),("data",FleetDay),
            ("local","A1"),("lote",Fresh()),("quantidade","3"));
        var order=await AddExpanded(s,"pedidos",("nome",Fresh()),("lote",stock.ToString()),("quantidade","2"),("data",FleetDay));
        await ActExpanded(s,"pedidos",order,"separar");
        await Assert.ThrowsAsync<InvalidData>(()=>LeaveAsync(s,trip,"99"));
        await Assert.ThrowsAsync<InvalidData>(()=>LeaveAsync(s,trip,"100","07:59"));
        var start=ExpansionValues(("saida",FleetDay),("horaSaida","08:30"),("kmSaida","100")) with {Version=1};
        for(var i=0;i<2;i++) await s.ActAsync("viagens",trip,"sair",start,[],ExpansionCt);
        var active=await s.ReadAsync("frota",Guid.Parse(car),ExpansionCt);
        Assert.Equal(2,active.Record.Version);
        Assert.Equal("Em viagem",active.Fields["status"]);
        Assert.Equal("Em uso",(await s.ReadAsync("reservas-frota",booking,ExpansionCt)).Record.State);
        await Assert.ThrowsAsync<InvalidData>(()=>ActExpanded(s,"frota",Guid.Parse(car),"arquivar"));
        await Assert.ThrowsAsync<InvalidData>(()=>ActExpanded(s,"pedidos",order,"romaneio",("veiculo",car),("destino","B")));
        await Assert.ThrowsAsync<InvalidData>(()=>ReturnAsync(s,trip,"99"));
        await Assert.ThrowsAsync<InvalidData>(()=>ReturnAsync(s,trip,"120","08:00"));
        await ReturnAsync(s,trip);
        var done=await s.ReadAsync("viagens",trip,ExpansionCt);
        Assert.Equal("100",done.Fields["distancia"]);
        Assert.Equal("Concluída",(await s.ReadAsync("reservas-frota",booking,ExpansionCt)).Record.State);
        var line=Assert.Single((await FleetQueryAsync(s,"resultado-frota",car)).Lines);
        Assert.Equal(250m,line.Income);
        Assert.Equal(18m,line.Cost);
        await ActExpanded(s,"pedidos",order,"romaneio",("veiculo",car),("destino","B"));
        var route=await s.ReadAsync("frota",Guid.Parse(car),ExpansionCt);
        Assert.Equal("Em rota",route.Fields["status"]);
        Assert.False(s.MayManage(s.Resolve("frota"),route.Record));
        var delivery=Assert.Single((await FleetQueryAsync(s,"historico-frota",car)).Lines,r=>r.Kind=="entregas");
        await ActExpanded(s,"entregas",delivery.Id,"entregar",("recebedor","Loja"));
        Assert.Equal("Disponível",(await s.ReadAsync("frota",Guid.Parse(car),ExpansionCt)).Fields["status"]);
    }

    [Fact]
    public async Task ExpansionFleetRequiresCompletedChecklistOfSameTripAndCurrentOdometer()
    {
        await using var db=FleetDb();
        await using var tx=await db.Database.BeginTransactionAsync();
        var s=await Expanded(db,"logistica");
        var car=await VehicleAsync(s);
        var driver=await DriverAsync(s);
        var trip=await TripAsync(s,car,driver);
        var model=await AddExpanded(s,"tipos-checklist",("nome",Fresh()),("tipo","Saída"),("descricao","Luzes"),("obrigatorio","true"));
        Task<Guid> Check(string who) => AddExpanded(s,"checklists",("nome",Fresh()),("veiculo",car),("condutor",who),
            ("viagem",trip.ToString()),("modelo",model.ToString()),("data",FleetDay),("hora","08:10"),("km","100"),("resultado","Aprovado"));
        var other=await DriverAsync(s);
        await Assert.ThrowsAsync<InvalidData>(()=>Check(other));
        var check=await Check(driver);
        await Assert.ThrowsAsync<InvalidData>(()=>LeaveAsync(s,trip,"100","08:10"));
        await ActExpanded(s,"checklists",check,"validar-checklist");
        await Assert.ThrowsAsync<InvalidData>(()=>LeaveAsync(s,trip,"101","08:10"));
        await Assert.ThrowsAsync<InvalidData>(()=>LeaveAsync(s,trip,"100","08:09"));
        await LeaveAsync(s,trip,"100","08:10");
        await Assert.ThrowsAsync<InvalidData>(()=>Check(driver));
        await ReturnAsync(s,trip);
    }

    [Fact]
    public async Task ExpansionFleetCalculatesWeightedFuelCyclesIncludesPartialFillsAndRejectsStaleMeter()
    {
        await using var db=FleetDb();
        await using var tx=await db.Database.BeginTransactionAsync();
        var s=await Expanded(db,"logistica");
        var car=await VehicleAsync(s);
        var station=await AddExpanded(s,"postos",("nome",Fresh()),("convenio","true"),("percentual","10"));
        var fuel=await AddExpanded(s,"combustiveis",("nome",Fresh()));
        Task<Guid> Fuel(string time,string km,string liters,string full="true")=>AddExpanded(s,"abastecimentos",
            ("nome",Fresh()),("data",FleetDay),("hora",time),("veiculo",car),("posto",station.ToString()),("combustivel",fuel.ToString()),
            ("km",km),("litros",liters),("preco","5.111"),("desconto","1"),("cheio",full));
        async Task Confirm(string time,string km,string liters,string full="true") =>
            await ActExpanded(s,"abastecimentos",await Fuel(time,km,liters,full),"abastecer");
        await Confirm("08:00","100","20");
        await Confirm("09:00","180","10","false");
        await Confirm("11:00","340","20");
        await Confirm("13:00","440","10");
        await Assert.ThrowsAsync<InvalidData>(()=>Confirm("14:00","500","99"));
        await Assert.ThrowsAsync<InvalidData>(()=>Confirm("14:00","439","10"));
        await Assert.ThrowsAsync<InvalidData>(()=>Confirm("12:00","500","10"));
        var report=await FleetQueryAsync(s,"consumo-frota",car);
        Assert.Equal(4,report.Lines.Count);
        var alert=Assert.Single((await FleetQueryAsync(s,"consumo-frota",car,true)).Lines);
        Assert.Equal(30m,alert.CycleLiters);
        Assert.Equal(240m,alert.Km);
        Assert.Equal(91m,alert.Cost);
        Assert.Equal("8,50 km/L",report.Totals["Média dos ciclos"]);
        Assert.Equal("440",(await s.ReadAsync("frota",Guid.Parse(car),ExpansionCt)).Fields["km"]);
        var empty=await ExpansionFleetViews.ReadAsync(s,"consumo-frota",new(car,Start:"2026-12-15"),ExpansionCt);
        Assert.Empty(empty.Lines);
        await Assert.ThrowsAsync<MissingRecord>(()=>FleetQueryAsync(s,"historico-frota",Guid.NewGuid().ToString()));
        await Assert.ThrowsAsync<InvalidData>(()=>ExpansionFleetViews.ReadAsync(s,"consumo-frota",new(car,"2026-12-14","2026-12-01"),ExpansionCt));
    }

    [Fact]
    public async Task ExpansionFleetProtectsPersonalRecordsAndFinanceFromOperations()
    {
        await using var db=FleetDb();
        await using var tx=await db.Database.BeginTransactionAsync();
        var worker=await SignIn(db,"tecnico");
        var product=Products.Find("logistica")!;
        var s=new ExpansionDirectory(db,await SignIn(db,"admin",worker.CompanyId,worker.BranchId),product,new(null,0,false));
        var ops=new ExpansionDirectory(db,worker,product,new(null,0,false));
        var car=await VehicleAsync(s);
        var driver=await s.SaveAsync("motoristas",null,ExpansionValues(("nome",Fresh()),("cnh",Fresh()),("categoria","B"),
            ("validade","2030-12-31"),("cpf","privado"),("status","Ativo")),[new("arquivo","teste.txt","documento"u8.ToArray())],ExpansionCt);
        var file=Assert.Single((await s.ReadAsync("motoristas",driver,ExpansionCt)).Attachments);
        Assert.False(ops.Resolve("motoristas").Create);
        var simple=await ops.ReadAsync("motoristas",driver,ExpansionCt);
        Assert.Empty(simple.Attachments);
        Assert.Equal(2,simple.Fields.Count);
        Assert.False(simple.Fields.ContainsKey("cpf"));
        await Assert.ThrowsAsync<AccessDenied>(()=>ops.DownloadAsync("motoristas",driver,file.Id,ExpansionCt));
        await Assert.ThrowsAsync<AccessDenied>(()=>DriverAsync(ops));
        await Assert.ThrowsAsync<AccessDenied>(()=>FleetQueryAsync(ops,"resultado-frota",car));
        Assert.Throws<AccessDenied>(()=>ops.Resolve("caixa-frota"));
        await BookingAsync(ops,car,driver.ToString());
    }

    [Fact]
    public async Task ExpansionFleetLimitsTirePositionAndChecksWearAtRemoval()
    {
        await using var db=FleetDb();
        await using var tx=await db.Database.BeginTransactionAsync();
        var s=await Expanded(db,"logistica");
        var car=await VehicleAsync(s);
        Task<Guid> Tire()=>AddExpanded(s,"pneus",("nome",Fresh()),("veiculo",car),("serie",Fresh()),("posicao","D1"),
            ("data",FleetDay),("km","100"),("sulco","8"),("valor","800"));
        var a=await Tire();
        var b=await Tire();
        await ActExpanded(s,"pneus",a,"instalar");
        await Assert.ThrowsAsync<InvalidData>(()=>ActExpanded(s,"pneus",b,"instalar"));
        Task<Guid> Remove(string depth)=>ActExpanded(s,"pneus",a,"remover",("remocao",FleetDay),("kmFinal","125"),
            ("sulcoFinal",depth),("motivo","Troca"));
        await Assert.ThrowsAsync<InvalidData>(()=>Remove("8.1"));
        await Remove("7");
        Assert.Equal("25",(await s.ReadAsync("pneus",a,ExpansionCt)).Fields["rodagem"]);
        await ActExpanded(s,"pneus",b,"instalar");
        Assert.Equal(1600m,(await FleetQueryAsync(s,"resultado-frota",car)).Lines.Sum(r=>r.Cost));
    }

    [Fact]
    public async Task ExpansionFleetLimitsClaimsToPolicyTermAndVehicleEvenOnPolicyEdit()
    {
        await using var db=FleetDb();
        await using var tx=await db.Database.BeginTransactionAsync();
        var s=await Expanded(db,"logistica");
        var car=await VehicleAsync(s);
        var other=await VehicleAsync(s);
        ExpansionInput Policy(string c) => ExpansionValues(("nome",Fresh()),("seguradora","Teste"),("apolice",Fresh()),
            ("data",FleetDay),("vencimento","2027-12-14"),("valor","900"),("veiculo",c));
        var policy=await s.SaveAsync("seguros",null,Policy(car),[],ExpansionCt);
        Task<Guid> Claim(string c,string d)=>AddExpanded(s,"sinistros",("nome",Fresh()),("veiculo",c),("data",d),
            ("hora","15:10"),("seguro",policy.ToString()),("franquia","500"),("indenizacao","770"));
        await Assert.ThrowsAsync<InvalidData>(()=>Claim(other,FleetDay));
        await Assert.ThrowsAsync<InvalidData>(()=>Claim(car,"2027-12-15"));
        var incident=await Claim(car,FleetDay);
        await Assert.ThrowsAsync<InvalidData>(()=>s.SaveAsync("seguros",policy,Policy(other) with {Version=1},[],ExpansionCt));
        await ActExpanded(s,"sinistros",incident,"encerrar-sinistro");
        var lines=(await FleetQueryAsync(s,"resultado-frota",car)).Lines;
        Assert.Equal(770m,lines.Sum(r=>r.Income));
        Assert.Equal(1400m,lines.Sum(r=>r.Cost));
    }

    [Fact]
    public async Task ExpansionFleetReconcilesPaymentsDiscountsAndDueItemsWithMeterAndService()
    {
        await using var db=FleetDb();
        await using var tx=await db.Database.BeginTransactionAsync();
        var s=await Expanded(db,"logistica");
        var car=await VehicleAsync(s);
        var cat=await AddExpanded(s,"categorias-frota",("nome",Fresh()),("tipo","Receita"));
        var cash=await AddExpanded(s,"caixa-frota",("nome",Fresh()),("veiculo",car),("data",FleetDay),("hora","14:00"),
            ("categoria",cat.ToString()),("valor","550"),("desconto","40"));
        await ActExpanded(s,"caixa-frota",cash,"lancar-frota");
        var doc=await AddExpanded(s,"documentos-frota",("nome",Fresh()),("veiculo",car),("vencimento",FleetDay),("tipo","Anual"),
            ("ano","2026"),("valor","350"),("juros","10"),("desconto","22"));
        var fine=await AddExpanded(s,"multas",("nome",Fresh()),("veiculo",car),("vencimento",FleetDay),("data",FleetDay),
            ("valor","100"),("comDesconto","90"),("condutor",await DriverAsync(s)),("percentual","25"));
        Assert.Equal("22.5",(await s.ReadAsync("multas",fine,ExpansionCt)).Fields["parte"]);
        Assert.Equal(2,(await FleetQueryAsync(s,"vencimentos-frota",car)).Lines.Count);
        foreach(var (kind,id) in new[]{("multas",fine),("documentos-frota",doc)})
            await ActExpanded(s,kind,id,"pagar-frota",("liquidacao",FleetDay),("conta","Caixa"));
        var maintenance=await AddExpanded(s,"manutencoes",("veiculo",car),("nome",Fresh()),("data",FleetDay),
            ("valor","35"),("proxima","150"));
        await ActExpanded(s,"manutencoes",maintenance,"fechar-manutencao");
        Assert.Empty((await FleetQueryAsync(s,"vencimentos-frota",car,true)).Lines);
        var reading=await AddExpanded(s,"leituras",("nome",Fresh()),("veiculo",car),("data",FleetDay),("hora","15:00"),("km","150"));
        await ActExpanded(s,"leituras",reading,"ler-km");
        var alert=Assert.Single((await FleetQueryAsync(s,"vencimentos-frota",car,true)).Lines);
        Assert.Equal("KM atingido",alert.Status);
        var lines=(await FleetQueryAsync(s,"resultado-frota",car)).Lines;
        Assert.Equal(510m,lines.Sum(r=>r.Income));
        Assert.Equal(463m,lines.Sum(r=>r.Cost));
    }
}
