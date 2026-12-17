using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    private static string TrackingDay(int add=0)=> DateTime.Today.AddDays(add).ToString("yyyy-MM-dd");
    private static Task<Guid> TrackingClient(ExpansionDirectory d)=> AddExpanded(d,"clientes",
        ("nome","Alice Interno "+Fresh()),("status","Ativo"),("tipo","Física"),("email","privado@example.test"));
    private static ExpansionInput TrackingFields(Guid client,Guid? order=null,string mode="Manual") =>
        ExpansionValues(("nome","Armação azul"),("cliente",client.ToString()),("os",order?.ToString()??""),
            ("modo",mode),("etapa","Pedido feito"),("status","Ativo"),("previsao",TrackingDay(3)),("validade",TrackingDay(10)),
            ("saldo","45.30"),("recado","Aguarde nosso aviso"),("obs","Somente equipe"),("acessos","450"),("codigo","forjado"));
    private static Task<Guid> TrackingOrder(ExpansionDirectory d,Guid client,Guid? product=null)=> AddExpanded(d,"ordens-servico",
        ("nome","OS reservada "+Fresh()),("cliente",client.ToString()),("quantidade","1"),("tipo","Óculos de grau"),
        ("origem","Da loja"),("prazo",TrackingDay(5)),("produto",product?.ToString()??""),("obs","Medidas internas"));
    private static async Task<string> TrackingLink(ExpansionDirectory d, Guid id) =>
        (await OpticalTracking.ShareAsync(d,id,ExpansionCt))!.Ticket;

    [Fact]
    public async Task ExpansionOpticsTrackingOnlyPublishesAllowedFieldsAndKeepsEditVersion()
    {
        await using var db=Open("oticas");
        await using var tx=await db.Database.BeginTransactionAsync();
        var d=await Expanded(db,"oticas");
        var client=await TrackingClient(d);
        var input=TrackingFields(client);
        var id=await d.SaveAsync(OpticalTracking.Key,null,input,[],ExpansionCt);
        var ticket=await TrackingLink(d,id);
        var view=Assert.IsType<OpticalProgress>(await OpticalTracking.VisitAsync(db,ticket,ExpansionCt));
        Assert.Null(view.FirstName);
        Assert.Null(view.Balance);
        Assert.Equal("Aguarde nosso aviso",view.Message);
        Assert.DoesNotContain("Interno",JsonSerializer.Serialize(view));
        Assert.DoesNotContain("Somente equipe",JsonSerializer.Serialize(view));
        Assert.NotEqual("forjado",view.Code);
        var item=await d.ReadAsync(OpticalTracking.Key,id,ExpansionCt);
        Assert.False(item.Fields.ContainsKey("chavePortal"));
        Assert.Equal(1,item.Record.Version);
        Assert.Equal("1",item.Fields["acessos"]);
        var change=TrackingFields(client);
        change.Fields!["mostrarNome"]="true";
        change.Fields["mostrarSaldo"]="true";
        change.Fields["etapa"]="Montagem na loja";
        await d.SaveAsync(OpticalTracking.Key,id,change with {Version=1},[],ExpansionCt);
        var updated=Assert.IsType<OpticalProgress>(await OpticalTracking.VisitAsync(db,ticket,ExpansionCt));
        Assert.Equal("Alice",updated.FirstName);
        Assert.Equal(45.30m,updated.Balance);
        Assert.Equal("Montagem na loja",updated.Stage);
        Assert.Equal("2",(await d.ReadAsync(OpticalTracking.Key,id,ExpansionCt)).Fields["acessos"]);
        Assert.Equal(id,Assert.Single((await d.ListAsync(OpticalTracking.Key,updated.Code,1,ExpansionCt)).Items).Id);
        Assert.Equal(id,Assert.Single((await d.ListAsync(OpticalTracking.Key,(await d.ReadAsync("clientes",client,ExpansionCt)).Record.Name,1,ExpansionCt)).Items).Id);
    }

    [Fact]
    public async Task ExpansionOpticsTrackingRenewsOnceAndRevokesAfterDisableAndArchive()
    {
        await using var db=Open("oticas");
        await using var tx=await db.Database.BeginTransactionAsync();
        var d=await Expanded(db,"oticas");
        var client=await TrackingClient(d);
        var id=await d.SaveAsync(OpticalTracking.Key,null,TrackingFields(client),[],ExpansionCt);
        var old=await TrackingLink(d,id);
        var action=ExpansionValues(("validade",TrackingDay(15))) with {Version=1};
        await d.ActAsync(OpticalTracking.Key,id,"renovar-link",action,[],ExpansionCt);
        var next=await TrackingLink(d,id);
        await d.ActAsync(OpticalTracking.Key,id,"renovar-link",action,[],ExpansionCt);
        Assert.Equal(next,await TrackingLink(d,id));
        Assert.NotEqual(old,next);
        Assert.Null(await OpticalTracking.VisitAsync(db,old,ExpansionCt));
        await ActExpanded(d,OpticalTracking.Key,id,"desativar-link");
        Assert.Null(await OpticalTracking.ShareAsync(d,id,ExpansionCt));
        Assert.Null(await OpticalTracking.VisitAsync(db,next,ExpansionCt));
        await d.SaveAsync(OpticalTracking.Key,id,TrackingFields(client) with {Version=3},[],ExpansionCt);
        var active=await TrackingLink(d,id);
        Assert.NotEqual(next,active);
        Assert.Null(await OpticalTracking.VisitAsync(db,next,ExpansionCt));
        await ActExpanded(d,OpticalTracking.Key,id,"arquivar");
        Assert.Null(await OpticalTracking.VisitAsync(db,active,ExpansionCt));
    }

    [Fact]
    public async Task ExpansionOpticsTrackingExpiryAndWrongKeyNeverCountAVisit()
    {
        await using var db=Open("oticas");
        await using var tx=await db.Database.BeginTransactionAsync();
        var d=await Expanded(db,"oticas");
        var client=await TrackingClient(d);
        foreach(var days in new[]{-1,366})
        {
            var invalid=TrackingFields(client);
            invalid.Fields!["validade"]=TrackingDay(days);
            await Assert.ThrowsAsync<InvalidData>(()=>d.SaveAsync(OpticalTracking.Key,null,invalid,[],ExpansionCt));
        }
        var id=await d.SaveAsync(OpticalTracking.Key,null,TrackingFields(client),[],ExpansionCt);
        var link=await TrackingLink(d,id);
        Assert.Null(await OpticalTracking.VisitAsync(db,link[..^1]+(link[^1]=='A'?"B":"A"),ExpansionCt));
        Assert.Null(await OpticalTracking.VisitAsync(db,null,ExpansionCt));
        var row=await db.ExpansionRecords.SingleAsync(r=>r.Id==id);
        var values=JsonSerializer.Deserialize<Dictionary<string,string>>(row.Data)!;
        values["validade"]=TrackingDay(-1);
        row.Data=JsonSerializer.Serialize(values);
        await db.SaveChangesAsync();
        Assert.Null(await OpticalTracking.VisitAsync(db,link,ExpansionCt));
        Assert.Null(await OpticalTracking.ShareAsync(d,id,ExpansionCt));
        await d.SaveAsync(OpticalTracking.Key,id,TrackingFields(client) with {Version=1},[],ExpansionCt);
        Assert.Null(await OpticalTracking.VisitAsync(db,link,ExpansionCt));
        Assert.Equal("0",(await d.ReadAsync(OpticalTracking.Key,id,ExpansionCt)).Fields["acessos"]);
    }

    [Fact]
    public async Task ExpansionOpticsTrackingBindsOneOrderToItsClientAndRejectsStaleLinks()
    {
        await using var db=Open("oticas");
        await using var tx=await db.Database.BeginTransactionAsync();
        var d=await Expanded(db,"oticas");
        var client=await TrackingClient(d);
        var other=await TrackingClient(d);
        var os=await TrackingOrder(d,client);
        Task<Guid> Save(ExpansionInput data)=>d.SaveAsync(OpticalTracking.Key,null,data,[],ExpansionCt);
        await Assert.ThrowsAsync<InvalidData>(()=>Save(TrackingFields(other,os)));
        await Assert.ThrowsAsync<InvalidData>(()=>Save(TrackingFields(client,null,"Pela ordem de serviço")));
        var id=await Save(TrackingFields(client,os));
        var ticket=await TrackingLink(d,id);
        await Assert.ThrowsAsync<InvalidData>(()=>Save(TrackingFields(client,os)));
        Assert.Equal(id,await OpticalTracking.FindAsync(d,os,ExpansionCt));
        await d.SaveAsync(OpticalTracking.Key,id,TrackingFields(other) with {Version=1},[],ExpansionCt);
        Assert.Null(await OpticalTracking.VisitAsync(db,ticket,ExpansionCt));
        Assert.Null(await OpticalTracking.FindAsync(d,os,ExpansionCt));
        var second=await Save(TrackingFields(client,os));
        var replacement=await TrackingLink(d,second);
        await ActExpanded(d,"ordens-servico",os,"cancelar-os",("motivo","Cancelado a pedido do cliente"));
        Assert.Null(await OpticalTracking.VisitAsync(db,replacement,ExpansionCt));
        Assert.Equal("Desativado",(await d.ReadAsync(OpticalTracking.Key,second,ExpansionCt)).Record.State);
        await Assert.ThrowsAsync<InvalidData>(()=>d.SaveAsync(OpticalTracking.Key,second,TrackingFields(client,os) with {Version=2},[],ExpansionCt));
    }

    [Fact]
    public async Task ExpansionOpticsTrackingFollowsRemakeSaleAndReversal()
    {
        await using var db=Open("oticas");
        await using var tx=await db.Database.BeginTransactionAsync();
        var d=await Expanded(db,"oticas");
        var client=await TrackingClient(d);
        var product=await AddExpanded(d,"produtos",("nome",Fresh()),("tipo","Armação"),("status","Ativo"),("semEstoque","true"),("valor","100"));
        var lab=await AddExpanded(d,"laboratorios",("nome",Fresh()),("status","Ativo"));
        var os=await TrackingOrder(d,client,product);
        var input=TrackingFields(client,os,"Pela ordem de serviço");
        input.Fields!["etapa"]="Retirado";
        input.Fields["mostrarSaldo"]="true";
        var id=await d.SaveAsync(OpticalTracking.Key,null,input,[],ExpansionCt);
        var ticket=await TrackingLink(d,id);
        async Task Stage(string value)
        {
            var view=Assert.IsType<OpticalProgress>(await OpticalTracking.VisitAsync(db,ticket,ExpansionCt));
            Assert.Equal(value,view.Stage);
            Assert.Equal(value,(await d.ReadAsync(OpticalTracking.Key,id,ExpansionCt)).Fields["etapa"]);
            if(value=="Retirado"){Assert.Null(view.Balance);Assert.Null(view.Expected);}
        }
        await Stage("Pedido feito");
        foreach(var check in new[]{"Refação","Aprovado"})
        {
            await ActExpanded(d,"ordens-servico",os,"laboratorio",("laboratorio",lab.ToString()),("previsao",TrackingDay(1)),("resultado","Sucesso"));
            await Stage("Lentes no laboratório");
            await ActExpanded(d,"ordens-servico",os,"receber-lab");
            await Stage("Montagem na loja");
            await ActExpanded(d,"ordens-servico",os,"conferir-par",("resultado",check));
            await Stage(check=="Aprovado"?"Pronto para retirar":"Lentes no laboratório");
        }
        var sale=await AddExpanded(d,"vendas",("nome","Compra "+Fresh()),("os",os.ToString()),("cliente",client.ToString()),("quantidade","1"),("meio","Pix"));
        await ActExpanded(d,"vendas",sale,"confirmar-venda");
        await Stage("Retirado");
        await ActExpanded(d,"vendas",sale,"cancelar-venda",("motivo","Estorno de teste no acompanhamento"));
        await Stage("Pronto para retirar");
    }
}
