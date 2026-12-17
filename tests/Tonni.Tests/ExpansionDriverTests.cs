using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Infrastructure;
using Tonni.Modules;
using Xunit;
using static Tonni.Application.DeliveryTracking;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    private sealed record Transit(Guid RouteId,Guid Order,Guid Shipment,Guid Lot,Guid Car,Guid Person,string Tag);
    private static Task<Guid> TrackingProfile(ExpansionDirectory d,bool auto=false,bool queue=false,bool weekly=false)=>
        AddExpanded(d,Settings,("nome","Avisos "+Fresh()),("status","Ativo"),("velocidade","30"),("parada","8"),("fator","1.3"),
            ("raio","400"),("cep","30110-000"),("latitude","-19,92"),("longitude","-43.94"),
            ("saida","true"),("proximo","true"),("avaliar","true"),("insucesso","true"),("previsaoAvisos","true"),
            ("automatico",auto?"true":"false"),("fila",queue?"true":"false"),("resumo",weekly?"true":"false"),
            ("whatsapp",weekly?"5531000000000":""),("textoSaida","Olá {nome}, {pedido} em trânsito."));

    private static async Task<Guid> TrackingOrderAsync(ExpansionDirectory d,string mark,Guid lot)
    {
        var order=await AddExpanded(d,"pedidos",("nome",mark),("lote",lot.ToString()),("quantidade","2"),("data",StockDay()));
        await ActExpanded(d,"pedidos",order,"separar");
        return order;
    }

    private static async Task<Transit> DispatchAsync(ExpansionDirectory d,bool consent=true)
    {
        var mark="Rota "+Fresh();
        var owner=await AddExpanded(d,"depositantes",("nome","Privado "+Fresh()));
        var lot=await StockLot(d,owner,await StockProduct(d,Fresh()),Fresh(),10,60);
        var order=await TrackingOrderAsync(d,mark,lot);
        var car=await VehicleAsync(d);
        var person=await DriverAsync(d,StockDay(365));
        await ActExpanded(d,"pedidos",order,"romaneio",("veiculo",car),("condutor",person),("destino","Rua de teste"),
            ("latitude","-19,91"),("longitude","-43.92"),("previsao",StockDay()),("destinatario","Ana"),("avisos",consent?"true":"false"));
        var route=Assert.Single((await d.ListAsync(Route,mark,1,ExpansionCt)).Items);
        var view=await d.ReadAsync(Route,route.Id,ExpansionCt);
        Assert.DoesNotContain("acessoRota",view.Fields.Keys);
        var shipment=Guid.Parse(view.Fields["entrega"]);
        Assert.Equal(route.Id.ToString(),(await d.ReadAsync("entregas",shipment,ExpansionCt)).Fields["roteiro"]);
        return new(route.Id,order,shipment,lot,Guid.Parse(car),Guid.Parse(person),mark);
    }

    private static async Task<DeliveryGrant> TransitLink(ExpansionDirectory d,string kind,Guid subject)
    {
        var id=await AddExpanded(d,kind,("nome",Fresh()),(kind==Gps?"veiculo":"condutor",subject.ToString()),
            ("status","Ativo"),("validade",StockDay(20)));
        Assert.DoesNotContain("acessoRota",(await d.ReadAsync(kind,id,ExpansionCt)).Fields.Keys);
        return Assert.IsType<DeliveryGrant>(await GrantAsync(d,kind,id,ExpansionCt));
    }

    [Fact]
    public async Task ExpansionDriverScheduleIsIndividualAndRevocable()
    {
        await using var db=FleetDb();
        await using var tx=await db.Database.BeginTransactionAsync();
        var d=await Expanded(db,"logistica");
        var a=await DispatchAsync(d);
        var b=await DispatchAsync(d);
        var grant=await TransitLink(d,Driver,a.Person);
        var list=Assert.IsType<DriverSchedule>(await ScheduleAsync(db,grant,ExpansionCt));
        Assert.Equal(a.RouteId,Assert.Single(list.Stops).Id);
        Assert.DoesNotContain(list.Stops,x=>x.Id==b.RouteId);
        Assert.Null(await ScheduleAsync(db,grant with {Code=new string('0',48)},ExpansionCt));
        await Assert.ThrowsAsync<InvalidData>(()=>TransitLink(d,Driver,a.Person));
        await ActExpanded(d,Driver,grant.Id,"substituir-acesso");
        var replacement=Assert.IsType<DeliveryGrant>(await GrantAsync(d,Driver,grant.Id,ExpansionCt));
        Assert.Null(await ScheduleAsync(db,grant,ExpansionCt));
        Assert.NotNull(await ScheduleAsync(db,replacement,ExpansionCt));
        await ActExpanded(d,Driver,grant.Id,"revogar-acesso",("motivo","Fim da escala"));
        Assert.Null(await ScheduleAsync(db,replacement,ExpansionCt));
    }

    [Fact]
    public async Task ExpansionDriverGpsIdentifiesVehicleAndDoesNotReplacePositionsWithPings()
    {
        await using var db=FleetDb();
        await using var tx=await db.Database.BeginTransactionAsync();
        var d=await Expanded(db,"logistica");
        var trip=await DispatchAsync(d);
        var key=await TransitLink(d,Gps,trip.Car);
        var plate=(await d.ReadAsync("frota",trip.Car,ExpansionCt)).Fields["placa"];
        var point=new GpsReport(Placa:plate,Lat:-19.927m,Lng:-43.917m,Velocidade:52,Instante:DateTimeOffset.UtcNow);
        Assert.False(await ReceiveAsync(db,key,point with {Vehicle=Guid.NewGuid()},ExpansionCt));
        Assert.False(await ReceiveAsync(db,key,point with {Placa="OUTRA"},ExpansionCt));
        Assert.False(await ReceiveAsync(db,key,point with {Placa=null},ExpansionCt));
        Assert.True(await ReceiveAsync(db,key,point,ExpansionCt));
        var record=await d.ReadAsync(Gps,key.Id,ExpansionCt);
        Assert.True(await ReceiveAsync(db,key,point,ExpansionCt));
        Assert.Equal(record.Record.Version,(await d.ReadAsync(Gps,key.Id,ExpansionCt)).Record.Version);
        Assert.True(await ReceiveAsync(db,key,new(Vehicle:trip.Car,Teste:true),ExpansionCt));
        var item=Assert.Single((await LiveAsync(d,ExpansionCt)).Items,x=>x.Id==trip.RouteId);
        Assert.Equal(52m,item.Speed);
        Assert.Equal(-19.927,item.Latitude);
        Assert.False(item.Stale);
        await ActExpanded(d,Gps,key.Id,"revogar-acesso",("motivo","Troca de equipamento"));
        Assert.False(await ReceiveAsync(db,key,point,ExpansionCt));
        Assert.Null(Assert.Single((await LiveAsync(d,ExpansionCt)).Items,x=>x.Id==trip.RouteId).Latitude);
    }

    [Fact]
    public async Task ExpansionDriverGpsRejectsInvalidAndOutOfOrderData()
    {
        await using var db=FleetDb();
        await using var tx=await db.Database.BeginTransactionAsync();
        var d=await Expanded(db,"logistica");
        var car=Guid.Parse(await VehicleAsync(d));
        var key=await TransitLink(d,Gps,car);
        var now=DateTimeOffset.UtcNow;
        var point=new GpsReport(Vehicle:car,Lat:0,Lng:0,Velocidade:0,Instante:now);
        Assert.True(await ReceiveAsync(db,key,point,ExpansionCt));
        foreach(var bad in new[]{point with {Lat=91},point with {Lng=-181},point with {Lat=null},point with {Velocidade=-1},
            point with {Instante=now.AddMinutes(-20)},point with {Instante=now.AddMinutes(2)},
            point with {Instante=now.AddSeconds(-1)},point with {Lng=1},point with {Teste=true}})
            await Assert.ThrowsAsync<InvalidData>(()=>ReceiveAsync(db,key,bad,ExpansionCt));
        await Assert.ThrowsAsync<InvalidData>(()=>TransitLink(d,Gps,car));
        await ActExpanded(d,Gps,key.Id,"substituir-acesso");
        Assert.False(await ReceiveAsync(db,key,point,ExpansionCt));
    }

    [Fact]
    public async Task ExpansionDriverFailureKeepsReservationUntilConfirmedAndManualClosureReleasesCar()
    {
        await using var db=FleetDb();
        await using var tx=await db.Database.BeginTransactionAsync();
        var d=await Expanded(db,"logistica");
        await TrackingProfile(d);
        var trip=await DispatchAsync(d);
        var grant=(await GrantAsync(d,Route,trip.RouteId,ExpansionCt))!;
        await ActExpanded(d,Route,trip.RouteId,"falha-entrega",("motivo","Sem recebedor"));
        await Assert.ThrowsAsync<InvalidData>(()=>ActExpanded(d,"entregas",trip.Shipment,"entregar",("recebedor","Equipe")));
        var lot=await d.ReadAsync("estoque",trip.Lot,ExpansionCt);
        Assert.Equal("10",lot.Fields["fisico"]);
        Assert.Equal("2",lot.Fields["reservado"]);
        Assert.Equal(2,(await CustomerAsync(db,grant,null,ExpansionCt))!.Messages.Length);
        await Assert.ThrowsAsync<InvalidData>(()=>ActExpanded(d,Route,trip.RouteId,"retomar-entrega",("data",StockDay(-1))));
        await ActExpanded(d,Route,trip.RouteId,"retomar-entrega",("data",StockDay()));
        var payload=ExpansionValues(("recebedor","Equipe")) with {Version=1};
        await d.ActAsync("entregas",trip.Shipment,"entregar",payload,[],ExpansionCt);
        await d.ActAsync("entregas",trip.Shipment,"entregar",payload,[],ExpansionCt);
        Assert.Equal("Aguardando encerramento",(await d.ReadAsync(Route,trip.RouteId,ExpansionCt)).Record.State);
        Assert.Equal("Em rota",(await d.ReadAsync("frota",trip.Car,ExpansionCt)).Record.State);
        var after=await d.ReadAsync("estoque",trip.Lot,ExpansionCt);
        Assert.Equal("8",after.Fields["fisico"]);
        Assert.Equal("0",after.Fields["reservado"]);
        await ActExpanded(d,Route,trip.RouteId,"encerrar-rota");
        Assert.Equal("Disponível",(await d.ReadAsync("frota",trip.Car,ExpansionCt)).Record.State);
        await Assert.ThrowsAsync<InvalidData>(()=>ActExpanded(d,Route,trip.RouteId,"encerrar-rota"));
    }

    [Fact]
    public async Task ExpansionDriverArrivalAndReviewOnceWithAutomaticClosure()
    {
        await using var db=FleetDb();
        await using var tx=await db.Database.BeginTransactionAsync();
        var d=await Expanded(db,"logistica");
        await TrackingProfile(d,true);
        var trip=await DispatchAsync(d);
        var grant=(await GrantAsync(d,Route,trip.RouteId,ExpansionCt))!;
        var key=await TransitLink(d,Gps,trip.Car);
        var inbox=(await CustomerAsync(db,grant,null,ExpansionCt))!;
        Assert.Contains("Olá Ana",Assert.Single(inbox.Messages).Text);
        Assert.Contains("Previsão de chegada",inbox.Messages[0].Text);
        await Assert.ThrowsAsync<InvalidData>(()=>CustomerAsync(db,grant,new(5),ExpansionCt));
        Assert.True(await ReceiveAsync(db,key,new(Vehicle:trip.Car,Lat:-19.91m,Lng:-43.92m),ExpansionCt));
        Assert.True(await ReceiveAsync(db,key,new(Vehicle:trip.Car,Lat:-19.91m,Lng:-43.92m),ExpansionCt));
        Assert.Single((await CustomerAsync(db,grant,null,ExpansionCt))!.Messages,m=>m.Title=="Estamos chegando");
        await ActExpanded(d,"entregas",trip.Shipment,"entregar",("recebedor","Equipe"));
        Assert.Equal("Encerrada",(await d.ReadAsync(Route,trip.RouteId,ExpansionCt)).Record.State);
        Assert.Equal("Disponível",(await d.ReadAsync("frota",trip.Car,ExpansionCt)).Record.State);
        await Assert.ThrowsAsync<InvalidData>(()=>CustomerAsync(db,grant,new(6),ExpansionCt));
        var saved=(await CustomerAsync(db,grant,new(5,"Pontual"),ExpansionCt))!;
        Assert.Equal(5,saved.Stars);
        Assert.False(saved.MayReview);
        await Assert.ThrowsAsync<InvalidData>(()=>CustomerAsync(db,grant,new(1),ExpansionCt));
        await ActExpanded(d,Route,trip.RouteId,"revogar-avisos");
        Assert.Null(await CustomerAsync(db,grant,null,ExpansionCt));
    }

    [Fact]
    public async Task ExpansionDriverQueueHonorsConsentKillSwitchAndRevocation()
    {
        await using var db=FleetDb();
        await using var tx=await db.Database.BeginTransactionAsync();
        var d=await Expanded(db,"logistica");
        var profile=await TrackingProfile(d,queue:true);
        var noConsent=await DispatchAsync(d,false);
        Assert.Null(await GrantAsync(d,Route,noConsent.RouteId,ExpansionCt));
        var first=await DispatchAsync(d);
        var key=(await GrantAsync(d,Route,first.RouteId,ExpansionCt))!;
        Assert.Empty((await CustomerAsync(db,key,null,ExpansionCt))!.Messages);
        await PublishAsync(db,DateTimeOffset.UtcNow,ExpansionCt);
        Assert.Single((await CustomerAsync(db,key,null,ExpansionCt))!.Messages);
        var second=await DispatchAsync(d);
        var pending=(await GrantAsync(d,Route,second.RouteId,ExpansionCt))!;
        await ActExpanded(d,Settings,profile,"pausar-avisos");
        await PublishAsync(db,DateTimeOffset.UtcNow,ExpansionCt);
        Assert.Empty((await CustomerAsync(db,pending,null,ExpansionCt))!.Messages);
        await ActExpanded(d,Route,second.RouteId,"falha-entrega",("motivo","Acesso fechado"));
        await PublishAsync(db,DateTimeOffset.UtcNow,ExpansionCt);
        Assert.Empty((await CustomerAsync(db,pending,null,ExpansionCt))!.Messages);
        Assert.Single((await CustomerAsync(db,key,null,ExpansionCt))!.Messages);
    }

    [Fact]
    public async Task ExpansionDriverWeeklySummaryRunsOnceAfterSevenOnMonday()
    {
        await using var db=FleetDb();
        await using var tx=await db.Database.BeginTransactionAsync();
        var d=await Expanded(db,"logistica");
        await TrackingProfile(d,weekly:true);
        var monday=new DateTimeOffset(2026,12,14,10,0,0,TimeSpan.Zero);
        async Task<int> Count()=> (await d.ListAsync(Notices,"Resumo semanal",1,ExpansionCt)).Items.Count;
        var before=await Count();
        await PublishAsync(db,monday.AddMinutes(-1),ExpansionCt);
        Assert.Equal(before,await Count());
        await PublishAsync(db,monday,ExpansionCt);
        await PublishAsync(db,monday.AddMinutes(1),ExpansionCt);
        Assert.Equal(before+1,await Count());
    }

    [Fact]
    public async Task ExpansionDriverPreventsDoubleAssignmentAndUnboundCoordinates()
    {
        await using var db=FleetDb();
        await using var tx=await db.Database.BeginTransactionAsync();
        var d=await Expanded(db,"logistica");
        var trip=await DispatchAsync(d);
        var another=await TrackingOrderAsync(d,Fresh(),trip.Lot);
        var car=await VehicleAsync(d);
        await Assert.ThrowsAsync<InvalidData>(()=>ActExpanded(d,"pedidos",another,"romaneio",("veiculo",car),
            ("condutor",trip.Person.ToString()),("destino","Outro")));
        await Assert.ThrowsAsync<InvalidData>(()=>ActExpanded(d,"pedidos",another,"romaneio",("veiculo",car),
            ("destino","Outro"),("latitude","1"),("longitude","2")));
        await Assert.ThrowsAsync<InvalidData>(()=>ActExpanded(d,"pedidos",another,"romaneio",("veiculo",car),
            ("destino","Outro"),("latitude","1")));
        Assert.Equal("Separado",(await d.ReadAsync("pedidos",another,ExpansionCt)).Record.State);
        Assert.Equal("Disponível",(await d.ReadAsync("frota",Guid.Parse(car),ExpansionCt)).Record.State);
        await ActExpanded(d,"pedidos",another,"romaneio",("veiculo",car),("destino","Outro"));
    }

    [Fact]
    public async Task ExpansionDriverSettingsValidateTemplatesAndScope()
    {
        await using var db=FleetDb();
        await using var tx=await db.Database.BeginTransactionAsync();
        var d=await Expanded(db,"logistica");
        var profile=await TrackingProfile(d);
        await Assert.ThrowsAsync<InvalidData>(()=>TrackingProfile(d));
        await Assert.ThrowsAsync<InvalidData>(()=>UpdatePracticeAsync(d,Settings,profile,("textoSaida","{endereco}")));
        await Assert.ThrowsAsync<InvalidData>(()=>UpdatePracticeAsync(d,Settings,profile,("cep","999")));
        await Assert.ThrowsAsync<InvalidData>(()=>UpdatePracticeAsync(d,Settings,profile,("resumo","true")));
        await Assert.ThrowsAsync<InvalidData>(()=>UpdatePracticeAsync(d,Settings,profile,("latitude","-93")));
        var actor=await SignIn(db,"admin");
        var other=await SignIn(db,"admin",actor.CompanyId,actor.Units.First(u=>u.CompanyId==actor.CompanyId && u.BranchId!=actor.BranchId).BranchId);
        var unit=new ExpansionDirectory(db,other,Products.Find("logistica")!,new(null,0,false));
        var trip=await DispatchAsync(d);
        Assert.DoesNotContain((await LiveAsync(unit,ExpansionCt)).Items,x=>x.Id==trip.RouteId);
        Assert.Null(await GrantAsync(unit,Route,trip.RouteId,ExpansionCt));
        var staff=new ExpansionDirectory(db,await SignIn(db,"tecnico"),Products.Find("logistica")!,new(null,0,false));
        foreach(var key in new[]{Driver,Gps,Notices,Settings})
            Assert.Throws<AccessDenied>(()=>staff.Resolve(key));
        await Assert.ThrowsAsync<AccessDenied>(()=>GrantAsync(staff,Route,trip.RouteId,ExpansionCt));
    }
}
