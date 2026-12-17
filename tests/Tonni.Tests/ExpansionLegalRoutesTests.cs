using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    private static Task<Guid> OfficeHub(ExpansionDirectory d,string mark,bool google=false,string? optimizer=null)=>
        LegalEntry(d,LegalRoutes.Bases,"Base "+mark,("latitude","-19,92"),("longitude","-43.94"),("endereco","Praça de teste"),
            ("veiculos","2"),("provedor",google?"Google Maps":"Local"),("otimizador",optimizer??(google?"Provedor":"Heurístico")));

    private static Task<Guid> OfficeOrder(ExpansionDirectory d,Guid customer,string name,string time,string lat,string lng)=>
        AddExpanded(d,"ordens-atendimento",("nome",name),("cliente",customer.ToString()),("data","2026-12-17"),
            ("hora",time),("local","Rua "+name),("latitude",lat),("longitude",lng));

    private static Task<LegalItinerary> OfficePlan(ExpansionDirectory d,string mark,Guid hub,string? vehicles=null,
        ExtinguisherGoogleRouting? provider=null,string? proof=null,string day="2026-12-17",string key=LegalRoutes.Plan)=>
        LegalRoutes.ReadAsync(d,key,day,mark,hub.ToString(),vehicles,provider,proof,default);

    [Fact]
    public async Task ExpansionAutomationRoutesVisitOpenOrdersOnceAndPreserveSchedules()
    {
        await using var db=Open("advocacia");
        await using var tx=await db.Database.BeginTransactionAsync();
        var d=await Expanded(db,"advocacia");
        var mark=Fresh();
        var hub=await OfficeHub(d,mark);
        var person=await AddExpanded(d,"clientes",("nome","Cliente "+mark));
        var first=await OfficeOrder(d,person,mark+" Sul","08:00","-19,97","-43,91");
        var north=await OfficeOrder(d,person,mark+" Norte","12:00","-19.89","-43.94");
        var last=await OfficeOrder(d,person,mark+" Leste","13:00","-19.93","-43.87");
        var missing=await OfficeOrder(d,person,mark+" Sem GPS","10:00","","");
        var closed=await OfficeOrder(d,person,mark+" Encerrada","16:00","-19.96","-43.93");
        await ActExpanded(d,"ordens-atendimento",closed,"iniciar-atendimento");
        await ActExpanded(d,"ordens-atendimento",closed,"concluir-atendimento");
        await ActExpanded(d,"ordens-atendimento",north,"iniciar-atendimento");
        var map=await OfficePlan(d,mark,hub,key:LegalRoutes.Map);
        Assert.Empty(map.Routes);
        Assert.Equal(new[]{first,missing,north,last},map.Visits.Select(v=>v.Id));
        Assert.Null(map.Visits[1].Latitude);
        Assert.Equal(-19.97,map.Visits[0].Latitude);
        Assert.Empty((await OfficePlan(d,mark,hub,day:"2026-12-18")).Visits);
        Assert.Equal(first,Assert.Single((await OfficePlan(d,"Rua "+mark+" Sul",hub)).Visits).Id);
        var plan=await OfficePlan(d,mark,hub);
        Assert.False(plan.CanSubmit);
        Assert.Equal(2,plan.Routes.Length);
        Assert.Equal(new[]{first,north,last}.Order(),plan.Routes.SelectMany(r=>r.Visits).Select(v=>v.Id).Order());
        Assert.All(plan.Routes,r=>{Assert.True(r.Km>0);Assert.Null(r.Minutes);});
        Assert.Single((await OfficePlan(d,mark,hub,"1")).Routes);
        Assert.Equal(map.Visits,(await OfficePlan(d,mark,hub,key:LegalRoutes.Map)).Visits);
        Assert.Equal(plan.Proof,(await OfficePlan(d,mark,hub)).Proof);
    }

    [Fact]
    public async Task ExpansionAutomationRoutesValidateCoordinatesOriginAndFilters()
    {
        await using var db=Open("advocacia");
        await using var tx=await db.Database.BeginTransactionAsync();
        var d=await Expanded(db,"advocacia");
        var mark=Fresh();
        var hub=await OfficeHub(d,mark);
        var person=await AddExpanded(d,"clientes",("nome","Cliente "+mark));
        await Assert.ThrowsAsync<InvalidData>(()=>OfficeHub(d,mark,false,"Provedor"));
        foreach(var pair in new[]{("","1"),("1",""),("-90.2","0"),("NaN","0"),("12","-181")})
            await Assert.ThrowsAsync<InvalidData>(()=>OfficeOrder(d,person,mark,"12:00",pair.Item1,pair.Item2));
        await OfficeOrder(d,person,mark,"12:00","0","0");
        Assert.Single((await OfficePlan(d,mark,hub)).Routes);
        foreach(var cars in new[]{"0","11","1.5"})
            await Assert.ThrowsAsync<InvalidData>(()=>OfficePlan(d,mark,hub,cars));
        await Assert.ThrowsAsync<InvalidData>(()=>OfficePlan(d,mark,hub,day:"2026-02-30"));
        await Assert.ThrowsAsync<InvalidData>(()=>OfficePlan(d,mark,hub,proof:"x"));
        await UpdatePracticeAsync(d,LegalRoutes.Bases,hub,("status","Inativo"));
        await Assert.ThrowsAsync<InvalidData>(()=>OfficePlan(d,mark,hub));
    }

    private sealed class OfficeProvider : HttpMessageHandler
    {
        public int Calls {get;private set;}
        public bool Duplicate {get;set;}
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken ct)
        {
            Calls++;
            Assert.Equal(HttpMethod.Post,request.Method);
            Assert.Equal("https://routes.googleapis.com/directions/v2:computeRoutes",request.RequestUri!.AbsoluteUri);
            using var doc=JsonDocument.Parse(await request.Content!.ReadAsStringAsync(ct));
            var input=doc.RootElement;
            Assert.True(input.GetProperty("optimizeWaypointOrder").GetBoolean());
            Assert.Equal(2,input.GetProperty("intermediates").GetArrayLength());
            Assert.Equal(5,input.EnumerateObject().Count());
            foreach(var point in input.GetProperty("intermediates").EnumerateArray().Append(input.GetProperty("origin")).Append(input.GetProperty("destination")))
            {
                Assert.Equal("location",Assert.Single(point.EnumerateObject()).Name);
                var latLng=Assert.Single(point.GetProperty("location").EnumerateObject());
                Assert.Equal("latLng",latLng.Name);
                Assert.Equal(new[]{"latitude","longitude"},latLng.Value.EnumerateObject().Select(x=>x.Name).Order());
            }
            var sequence=Duplicate ? "[0,0]" : "[1,0]";
            var body="""{"routes":[{"distanceMeters":3750,"duration":"900s","optimizedIntermediateWaypointIndex":"""+sequence+"}]}";
            return new HttpResponseMessage(HttpStatusCode.OK){Content=new StringContent(body,Encoding.UTF8,"application/json")};
        }
    }

    private static async Task<Guid> OfficeGoogleFixture(ExpansionDirectory d,string mark)
    {
        var hub=await OfficeHub(d,mark,true);
        var person=await AddExpanded(d,"clientes",("nome","Pessoa "+mark));
        await OfficeOrder(d,person,mark+" Sul","08:00","-19,97","-43,91");
        await OfficeOrder(d,person,mark+" Norte","12:00","-19.89","-43.94");
        return hub;
    }

    [Fact]
    public async Task ExpansionAutomationRoutesSendCoordinatesOnlyAfterApproval()
    {
        await using var db=Open("advocacia");
        await using var tx=await db.Database.BeginTransactionAsync();
        var d=await Expanded(db,"advocacia");
        var mark=Fresh();
        var hub=await OfficeGoogleFixture(d,mark);
        var handler=new OfficeProvider();
        using var http=new HttpClient(handler);
        var provider=new ExtinguisherGoogleRouting(http,"fixture");
        Assert.False((await OfficePlan(d,mark,hub,"1")).CanSubmit);
        var preview=await OfficePlan(d,mark,hub,"1",provider);
        Assert.True(preview.CanSubmit);
        Assert.False(preview.External);
        Assert.Equal(0,handler.Calls);
        var result=await OfficePlan(d,mark,hub,"1",provider,preview.Proof);
        Assert.True(result.External);
        var route=Assert.Single(result.Routes);
        Assert.Equal(3.75m,route.Km);
        Assert.Equal(15,route.Minutes);
        Assert.Equal(preview.Routes[0].Visits.Reverse(),route.Visits);
        Assert.Equal(1,handler.Calls);
    }

    [Fact]
    public async Task ExpansionAutomationRoutesRejectStaleOrChangedSelection()
    {
        await using var db=Open("advocacia");
        await using var tx=await db.Database.BeginTransactionAsync();
        var d=await Expanded(db,"advocacia");
        var mark=Fresh();
        var hub=await OfficeGoogleFixture(d,mark);
        var handler=new OfficeProvider();
        using var http=new HttpClient(handler);
        var provider=new ExtinguisherGoogleRouting(http,"fixture");
        var preview=await OfficePlan(d,mark,hub,"1",provider);
        await Assert.ThrowsAsync<InvalidData>(()=>OfficePlan(d,mark,hub,"2",provider,preview.Proof));
        await Assert.ThrowsAsync<InvalidData>(()=>OfficePlan(d,mark,hub,"1",provider,preview.Proof,key:LegalRoutes.Map));
        await UpdatePracticeAsync(d,"ordens-atendimento",preview.Visits[0].Id,("local","Endereço corrigido"));
        await Assert.ThrowsAsync<InvalidData>(()=>OfficePlan(d,mark,hub,"1",provider,preview.Proof));
        Assert.Equal(0,handler.Calls);
    }

    [Fact]
    public async Task ExpansionAutomationRoutesRejectIncompleteProviderSequence()
    {
        await using var db=Open("advocacia");
        await using var tx=await db.Database.BeginTransactionAsync();
        var d=await Expanded(db,"advocacia");
        var mark=Fresh();
        var hub=await OfficeGoogleFixture(d,mark);
        var handler=new OfficeProvider{Duplicate=true};
        using var http=new HttpClient(handler);
        var provider=new ExtinguisherGoogleRouting(http,"fixture");
        var preview=await OfficePlan(d,mark,hub,"1",provider);
        await Assert.ThrowsAsync<ExternalUnavailable>(()=>OfficePlan(d,mark,hub,"1",provider,preview.Proof));
        Assert.Equal(1,handler.Calls);
    }
}
