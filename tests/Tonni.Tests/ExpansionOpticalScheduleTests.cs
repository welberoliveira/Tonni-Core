using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    private static Task<Guid> OpticalStaffAsync(ExpansionDirectory d)=>AddExpanded(d,"equipe",
        ("nome","Consultora "+Fresh()),("cargo","Consultora"),("status","Ativo"),("pin","4132"));
    private static Task<Guid> OpticalBooking(ExpansionDirectory d,Guid staff,Guid? client,string time,int days=0,string type="Ajuste")=>
        AddExpanded(d,"agenda",("nome","Atendimento "+Fresh()),("responsavel",staff.ToString()),("cliente",client?.ToString()??""),
            ("inicio",TrackingDay(days)+"T"+time),("duracao","30"),("tipo",type),("origem",client==null?"Avulso":"Existente"),("status","Agendada"));

    [Fact]
    public async Task ExpansionOpticsScheduleReservesAdjacentSlotsAndReleasesCancelledBookings()
    {
        await using var db=Open("oticas");
        await using var tx=await db.Database.BeginTransactionAsync();
        var d=await Expanded(db,"oticas");
        var p=await OpticalStaffAsync(d);
        var other=await OpticalStaffAsync(d);
        var client=await TrackingClient(d);
        var first=await OpticalBooking(d,p,client,"09:00",1);
        await Assert.ThrowsAsync<InvalidData>(()=>OpticalBooking(d,p,null,"08:45",1));
        await Assert.ThrowsAsync<InvalidData>(()=>OpticalBooking(d,other,client,"09:10",1));
        await Assert.ThrowsAsync<InvalidData>(()=>OpticalBooking(d,p,null,"23:45",1));
        await Assert.ThrowsAsync<InvalidData>(()=>ActExpanded(d,"agenda",first,"registrar-chegada"));
        await OpticalBooking(d,p,null,"09:30",1,"Bloqueio");
        Task<OpticalSchedule> Day()=>OpticalSchedule.ReadAsync(d,TrackingDay(1),p.ToString(),"08:30","10:30","30",ExpansionCt);
        var day=await Day();
        Assert.Equal(new[]{"08:30","10:00"},day.Open);
        Assert.Equal(2,day.Bookings.Count);
        await ActExpanded(d,"agenda",first,"estado",("status","Cancelada"));
        Assert.Equal(new[]{"08:30","09:00","10:00"},(await Day()).Open);
        await OpticalBooking(d,p,client,"09:00",1);
        await Assert.ThrowsAsync<InvalidData>(()=>OpticalSchedule.ReadAsync(d,TrackingDay(),p.ToString(),"10:00","08:00","0",ExpansionCt));
    }

    [Fact]
    public async Task ExpansionOpticsScheduleProtectsPinAndSynchronizesArrivalCallAndResult()
    {
        await using var db=Open("oticas");
        await using var tx=await db.Database.BeginTransactionAsync();
        var d=await Expanded(db,"oticas");
        var p=await OpticalStaffAsync(d);
        var staff=await d.ReadAsync("equipe",p,ExpansionCt);
        Assert.False(staff.Fields.ContainsKey("pin"));
        Assert.False(staff.Fields.ContainsKey("pinHash"));
        await d.SaveAsync("equipe",p,ExpansionValues(("nome","Nova consultora"),("status","Ativo"),("cargo","Consultora")) with {Version=1},[],ExpansionCt);
        var client=await TrackingClient(d);
        var booking=await OpticalBooking(d,p,client,"10:00");
        await ActExpanded(d,"agenda",booking,"registrar-chegada");
        var view=await d.ReadAsync("agenda",booking,ExpansionCt);
        var item=Guid.Parse(view.Fields["fila"]);
        Assert.Equal("Na fila",view.Record.State);
        var update=ExpansionValues(("nome","Ajuste de armação"),("cliente",client.ToString()),("responsavel",p.ToString())) with {Version=1};
        await d.SaveAsync("fila-balcao",item,update,[],ExpansionCt);
        Assert.Equal(booking.ToString(),(await d.ReadAsync("fila-balcao",item,ExpansionCt)).Fields["agenda"]);
        await Assert.ThrowsAsync<InvalidData>(()=>ActExpanded(d,"fila-balcao",item,"chamar",("pin","1111")));
        await ActExpanded(d,"fila-balcao",item,"chamar",("pin","4132"));
        Assert.Equal("Em atendimento",(await d.ReadAsync("agenda",booking,ExpansionCt)).Record.State);
        var next=await AddExpanded(d,"fila-balcao",("nome","Sem hora marcada"),("responsavel",p.ToString()));
        await Assert.ThrowsAsync<InvalidData>(()=>ActExpanded(d,"fila-balcao",next,"chamar",("pin","4132")));
        var day=await OpticalSchedule.ReadAsync(d,TrackingDay(),p.ToString(),null,null,null,ExpansionCt);
        Assert.Equal(new[]{item,next},day.Queue.Select(r=>r.Id));
        await Assert.ThrowsAsync<InvalidData>(()=>ActExpanded(d,"fila-balcao",item,"encerrar-atendimento",("resultado","Perdido")));
        await ActExpanded(d,"fila-balcao",item,"encerrar-atendimento",("resultado","Perdido"),("motivo","Sem o modelo desejado"));
        Assert.Equal("Concluída",(await d.ReadAsync("agenda",booking,ExpansionCt)).Record.State);
        await ActExpanded(d,"fila-balcao",next,"chamar",("pin","4132"));
    }

    [Fact]
    public async Task ExpansionOpticsScheduleRejectsBlockedArrivalsAndCancelsBothRecords()
    {
        await using var db=Open("oticas");
        await using var tx=await db.Database.BeginTransactionAsync();
        var d=await Expanded(db,"oticas");
        var p=await OpticalStaffAsync(d);
        var closed=await OpticalBooking(d,p,null,"08:30",0,"Bloqueio");
        await Assert.ThrowsAsync<InvalidData>(()=>ActExpanded(d,"agenda",closed,"registrar-chegada"));
        var booking=await OpticalBooking(d,p,null,"09:00");
        await ActExpanded(d,"agenda",booking,"registrar-chegada");
        var item=Guid.Parse((await d.ReadAsync("agenda",booking,ExpansionCt)).Fields["fila"]);
        await ActExpanded(d,"fila-balcao",item,"cancelar-fila",("motivo","Solicitado pelo cliente"));
        var row=await d.ReadAsync("fila-balcao",item,ExpansionCt);
        Assert.Equal("Cancelada",row.Record.State);
        Assert.Equal("Desistência",row.Fields["resultado"]);
        Assert.Equal("Cancelada",(await d.ReadAsync("agenda",booking,ExpansionCt)).Record.State);
        await OpticalBooking(d,p,null,"09:00");
    }
}
