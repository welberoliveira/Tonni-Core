using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    private const string TestDocument="52998224725";
    private static readonly CancellationToken ResearchCt=CancellationToken.None;
    private sealed class SourceHandler(Func<Guid,ResearchReply?> reply):HttpMessageHandler
    {
        public List<JsonElement> Sent {get;}=[];
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken ct)
        {
            Assert.Equal("Bearer token-teste",request.Headers.Authorization!.ToString());
            Assert.Equal(HttpMethod.Post,request.Method);
            var json=await request.Content!.ReadFromJsonAsync<JsonElement>(ct);
            Sent.Add(json);
            var response=reply(json.GetProperty("requestId").GetGuid());
            return response==null ? new(HttpStatusCode.ServiceUnavailable) :
                new(HttpStatusCode.OK){Content=JsonContent.Create(response)};
        }
    }

    private static LegalResearch Research(ExpansionDirectory d,Guid? branch=null,HttpClient? client=null)=>
        new(d,new(client??new HttpClient(new SourceHandler(_=>null)),branch??Guid.Empty,
            "https://api.example.test/consulta","token-teste","Fonte de teste"));
    private static async Task<(Guid Client,Guid Process)> VehicleCaseAsync(ExpansionDirectory d,string name)
    {
        var client=await AddExpanded(d,"clientes",("nome",name),("documento",TestDocument));
        var process=await AddExpanded(d,"processos",("nome","Processo "+name),("cliente",client.ToString()),
            ("area","Cível"),("classe","Procedimento comum"),("fase","Inicial"),("tribunal","Tribunal de teste"),
            ("responsavel","Equipe"),("partes","Parte "+name));
        return (client,process);
    }
    private static VehicleEntry TestReturn(Guid process)=>new(Guid.NewGuid(),process,"529.982.247-25","registro",true,
        "Fonte informada","TESTE-01","2026-01-01","ABC-1234; Modelo um\nbcd1f23; Modelo dois");

    [Fact]
    public async Task ExpansionResearchSeparatesNamesDocumentsAndMatchesWithoutDuplicatingCases()
    {
        await using var db=Open("advocacia");
        await using var tx=await db.Database.BeginTransactionAsync();
        var d=await Expanded(db,"advocacia");
        var desk=Research(d);
        var name="Inês "+Fresh();
        var (owner,process)=await VehicleCaseAsync(d,name);
        var homonym=await AddExpanded(d,"clientes",("nome",name));
        var names=await desk.SearchAsync("nome",name.Replace("Inês","INES"),"",ResearchCt);
        Assert.Equal(3,names.Length);
        Assert.Contains(names,n=>n.Id==homonym);
        Assert.Single(names,n=>n.Id==process);
        var byId=await desk.SearchAsync("documento","529.982.247-25","",ResearchCt);
        Assert.Contains(byId,n=>n.Id==owner);
        Assert.Contains(byId,n=>n.Id==process);
        Assert.DoesNotContain(byId,n=>n.Id==homonym);
        Assert.Empty(await desk.SearchAsync("nome","Nada "+Fresh(),"",ResearchCt));
        await Assert.ThrowsAsync<InvalidData>(()=>desk.SearchAsync("documento","00000000000","",ResearchCt));
        await Assert.ThrowsAsync<InvalidData>(()=>desk.SearchAsync("nome","%","",ResearchCt));
    }

    [Fact]
    public async Task ExpansionResearchOabRequiresExactStateAndApprovedMonitoring()
    {
        await using var db=Open("advocacia");
        await using var tx=await db.Database.BeginTransactionAsync();
        var d=await Expanded(db,"advocacia");
        var desk=Research(d);
        var key=Fresh();
        var (owner,process)=await LawCase(d,key);
        var lawyer=await PracticeLawyerAsync(d,key);
        var watch=await WatchAsync(d,owner,process,lawyer,key);
        Task<ResearchHit[]> Find(string state)=>desk.SearchAsync("oab","1."+key,state,ResearchCt);
        Assert.Equal(lawyer,Assert.Single(await Find("mg")).Id);
        await Assert.ThrowsAsync<InvalidData>(()=>ActExpanded(d,"monitoramentos",watch,"aprovar-pedido"));
        await ActExpanded(d,"monitoramentos",watch,"solicitar-revisao");
        Assert.Equal(lawyer,Assert.Single(await Find("MG")).Id);
        await ActExpanded(d,"monitoramentos",watch,"aprovar-pedido");
        Assert.Contains(await Find("MG"),hit=>hit.Id==process);
        Assert.Empty(await Find("SP"));
        await Assert.ThrowsAsync<InvalidData>(()=>Find("XX"));
    }

    [Fact]
    public async Task ExpansionResearchVehicleHistoryProtectsReplaysAndArchive()
    {
        await using var db=Open("advocacia");
        await using var tx=await db.Database.BeginTransactionAsync();
        var d=await Expanded(db,"advocacia");
        var desk=Research(d);
        var (client,process)=await VehicleCaseAsync(d,"Veículo "+Fresh());
        var item=TestReturn(process);
        var id=await desk.ConsultAsync(item,ResearchCt);
        Assert.Equal(item.Operation,id);
        Assert.Equal(id,await desk.ConsultAsync(item,ResearchCt));
        await Assert.ThrowsAsync<InvalidData>(()=>desk.ConsultAsync(item with{Reference="Outro"},ResearchCt));
        var matters=await desk.MattersAsync(ResearchCt);
        var records=Assert.Single(await desk.HistoryAsync(matters,client,process,ResearchCt));
        Assert.True(records.Manual);
        Assert.Equal(new[]{"ABC1234","BCD1F23"},records.Vehicles.Select(v=>v.Plate));
        var stored=await db.ExpansionRecords.SingleAsync(r=>r.Id==id);
        Assert.DoesNotContain(TestDocument,stored.Data);
        Assert.DoesNotContain(item.Document,stored.Data);
        Assert.Empty(await desk.HistoryAsync(matters,Guid.NewGuid(),null,ResearchCt));
        await desk.WithdrawAsync(item.Operation,ResearchCt);
        Assert.Empty(await desk.HistoryAsync(matters,client,null,ResearchCt));
        Assert.Equal(2,await db.ExpansionEvents.CountAsync(e=>e.RecordId==id));
        await Assert.ThrowsAsync<InvalidData>(()=>desk.ConsultAsync(item,ResearchCt));
    }

    [Fact]
    public async Task ExpansionResearchRejectsInconsistentVehicleReturnsBeforePersistence()
    {
        await using var db=Open("advocacia");
        await using var tx=await db.Database.BeginTransactionAsync();
        var d=await Expanded(db,"advocacia");
        var desk=Research(d);
        var (client,process)=await VehicleCaseAsync(d,"Veículo "+Fresh());
        var item=TestReturn(process);
        foreach(var bad in new[]{item with{Document="04.252.011/0001-10"},item with{Origin=""},item with{Date="2999-01-01"},
            item with{Confirmed=false},item with{Vehicles="ABC1234;Modelo\nabc-1234;Modelo"},item with{Empty=true},
            item with{Vehicles="XYZ;Modelo"},item with{Vehicles=""}})
            await Assert.ThrowsAsync<InvalidData>(()=>desk.ConsultAsync(bad,ResearchCt));
        Assert.Null(await desk.ConsultAsync(item with{Mode="historico"},ResearchCt));
        Assert.Empty(await desk.HistoryAsync(await desk.MattersAsync(ResearchCt),client,null,ResearchCt));
        await desk.ConsultAsync(item with{Empty=true,Vehicles=""},ResearchCt);
        Assert.Empty(Assert.Single(await desk.HistoryAsync(await desk.MattersAsync(ResearchCt),client,null,ResearchCt)).Vehicles);
        await UpdatePracticeAsync(d,"clientes",client,("documento","04.252.011/0001-10"));
        Assert.Empty(await desk.HistoryAsync(await desk.MattersAsync(ResearchCt),client,null,ResearchCt));
    }

    [Fact]
    public async Task ExpansionResearchRejectsOtherBranchAndNonAdministrativeVehicleAccess()
    {
        await using var db=Open("advocacia");
        await using var tx=await db.Database.BeginTransactionAsync();
        var staff=await SignIn(db,"tecnico");
        var owner=await SignIn(db,"admin",staff.CompanyId,staff.BranchId);
        var other=owner.Units.First(u=>u.CompanyId==owner.CompanyId && u.BranchId!=owner.BranchId);
        ExpansionDirectory Unit(Access a)=>new(db,a,Products.Find("advocacia")!,new(null,0,false));
        var d=Unit(owner);
        var tag="Filial "+Fresh();
        var (client,process)=await VehicleCaseAsync(d,tag);
        var item=TestReturn(process);
        var desk=Research(d);
        await desk.ConsultAsync(item,ResearchCt);
        var branch=Research(Unit(await SignIn(db,"admin",other.CompanyId,other.BranchId)));
        Assert.Empty(await branch.SearchAsync("nome",tag,"",ResearchCt));
        Assert.Empty(await branch.HistoryAsync(await desk.MattersAsync(ResearchCt),client,null,ResearchCt));
        await Assert.ThrowsAsync<MissingRecord>(()=>branch.ConsultAsync(item,ResearchCt));
        await Assert.ThrowsAsync<MissingRecord>(()=>branch.WithdrawAsync(item.Operation,ResearchCt));
        var worker=Research(Unit(staff));
        await Assert.ThrowsAsync<AccessDenied>(()=>worker.ConsultAsync(item,ResearchCt));
        await Assert.ThrowsAsync<AccessDenied>(()=>worker.HistoryAsync([],null,null,ResearchCt));
        Assert.False(LegalResearch.CanRead(owner.Unit with{Permissions=[Permission.Clients]}));
        Assert.False(LegalResearch.CanRead(owner.Unit with{Permissions=[Permission.Operations]}));
    }

    [Fact]
    public async Task ExpansionResearchValidatesConsentAndForwardsMinimalCriteria()
    {
        await using var db=Open("advocacia");
        await using var tx=await db.Database.BeginTransactionAsync();
        var access=await SignIn(db,"admin");
        var d=new ExpansionDirectory(db,access,Products.Find("advocacia")!,new(null,0,false));
        var handler=new SourceHandler(id=>new(id,"busca",[new("33","Tribunal","Parte"),new("33","Tribunal","Parte")],null));
        using var client=new HttpClient(handler);
        var desk=Research(d,access.BranchId,client);
        var request=Guid.NewGuid();
        await Assert.ThrowsAsync<InvalidData>(()=>desk.ExternalAsync(request,"nome","Nome teste","",false,ResearchCt));
        await Assert.ThrowsAsync<AccessDenied>(()=>Research(d,Guid.NewGuid(),client).ExternalAsync(request,"nome","Nome teste","",true,ResearchCt));
        Assert.Empty(handler.Sent);
        var reply=await desk.ExternalAsync(request,"oab","12.345","mg",true,ResearchCt);
        Assert.Single(reply.Cases!);
        var sent=Assert.Single(handler.Sent);
        Assert.Equal("12345",sent.GetProperty("term").GetString());
        Assert.Equal("MG",sent.GetProperty("state").GetString());
        Assert.Equal(4,sent.EnumerateObject().Count());
    }

    [Fact]
    public async Task ExpansionResearchRefusesBadProtocolAndNeverTreatsOutageAsEmpty()
    {
        await using var db=Open("advocacia");
        await using var tx=await db.Database.BeginTransactionAsync();
        var access=await SignIn(db,"admin");
        var d=new ExpansionDirectory(db,access,Products.Find("advocacia")!,new(null,0,false));
        var (customer,process)=await VehicleCaseAsync(d,"Veículo "+Fresh());
        var entry=TestReturn(process) with{Mode="fonte"};
        foreach(var wrong in new ResearchReply?[]{null,new(Guid.NewGuid(),"ref",null,[]),new(entry.Operation,"ref",[],null),
            new(entry.Operation,"ref",null,[new("incorreta","Veículo")])})
        {
            using var client=new HttpClient(new SourceHandler(_=>wrong));
            var desk=Research(d,access.BranchId,client);
            await Assert.ThrowsAsync<ExternalUnavailable>(()=>desk.ConsultAsync(entry,ResearchCt));
            Assert.Empty(await desk.HistoryAsync(await desk.MattersAsync(ResearchCt),customer,null,ResearchCt));
        }
        var handler=new SourceHandler(id=>new(id,"ref",null,[new("AAA1B23","Veículo")]));
        using var ok=new HttpClient(handler);
        var source=Research(d,access.BranchId,ok);
        await source.ConsultAsync(entry,ResearchCt);
        await source.ConsultAsync(entry,ResearchCt);
        Assert.Equal(TestDocument,Assert.Single(handler.Sent).GetProperty("term").GetString());
        Assert.False(Assert.Single(await source.HistoryAsync(await source.MattersAsync(ResearchCt),customer,null,ResearchCt)).Manual);
    }

    [Fact]
    public void ExpansionResearchBridgeIsDisabledWithoutScopedCredentialsAndSafeEndpoint()
    {
        using var http=new HttpClient();
        var branch=Guid.NewGuid();
        foreach(var uri in new[]{"http://example.test","https://a@example.test/","https://example.test/?x=1","https://localhost/"})
            Assert.Null(new LegalResearchSource(http,branch,uri,"token","Fonte").Name);
        Assert.Null(new LegalResearchSource(http,branch,"https://example.test/",null,"Fonte").Name);
        Assert.Null(new LegalResearchSource(http,branch,"https://example.test/","token","Fonte",true).Name);
    }
}
