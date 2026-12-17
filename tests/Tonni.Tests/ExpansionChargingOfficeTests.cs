using System.Globalization;
using System.Text.Json;
using Tonni.Application;
using Tonni.Modules;
using Tonni.Infrastructure;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    private static Task<Guid> ChargingRule(ExpansionDirectory service,string tag,bool overdraft) =>
        AddExpanded(service,"parametros-rede",("nome","Operador "+tag),("codigo",tag),("minutos","5"),("fator","0.25"),("taxa","0.10"),
            ("somarTaxa","true"),("permitirDebito",overdraft?"true":"false"),("status","Ativo"));

    private static Task<Guid> ChargingTopics(ExpansionDirectory service,string tag,string code="dois") =>
        service.SaveAsync("dicionarios-rede",null,ExpansionValues(("nome",tag),("tipo",tag),("status","Ativo")) with
        {
            Grids=new(){["termosRede"]=[
                new() {["codigo"]="um",["rotulo"]="Avulso",["ordem"]="2",["status"]="Inativo"},
                new() {["codigo"]=code,["rotulo"]="Periódico",["ordem"]="1",["status"]="Ativo"}
            ]}
        },[],ExpansionCt);

    [Fact]
    public async Task ExpansionChargingOfficeProtectsDraftAndValidatesDictionaryOnPublication()
    {
        await using var db=OpenChargingDatabase();
        await using var tx=await db.Database.BeginTransactionAsync();
        var agent=await SignIn(db,"tecnico");
        var admin=new ExpansionDirectory(db,await SignIn(db,"admin",agent.CompanyId,agent.BranchId),Products.Find("recarga")!,new FileVerification(null,0,false));
        var staff=new ExpansionDirectory(db,agent,Products.Find("recarga")!,new FileVerification(null,0,false));
        var tag=Fresh();
        await Assert.ThrowsAsync<InvalidData>(()=>ChargingTopics(admin,tag,"UM"));
        var terms=await ChargingTopics(admin,tag);
        var lines=await ChargingOffice.DictionaryAsync(admin,tag,new(Type:tag),ExpansionCt);
        Assert.Equal(2,lines.Count);
        Assert.Equal("dois",lines[0][5]);
        await Assert.ThrowsAsync<AccessDenied>(()=>ChargingOffice.DictionaryAsync(staff,tag,new(),ExpansionCt));
        Task<Guid> Draft(string code)=>AddExpanded(admin,"comunicados",("nome",tag),("tipo","Alerta"),("idioma","Português"),
            ("texto","Inspeção da rede"),("dicionario",terms.ToString()),("assunto",code));
        await Assert.ThrowsAsync<InvalidData>(()=>Draft("um"));
        var id=await Draft("DOIS");
        Assert.False(staff.Resolve("comunicados").Create);
        await Assert.ThrowsAsync<MissingRecord>(()=>staff.ReadAsync("comunicados",id,ExpansionCt));
        await Assert.ThrowsAsync<AccessDenied>(()=>staff.ActAsync("comunicados",id,"publicar-comunicado",ExpansionValues(),[],ExpansionCt));
        await ActExpanded(admin,"comunicados",id,"publicar-comunicado");
        var article=await staff.ReadAsync("comunicados",id,ExpansionCt);
        Assert.Equal("Periódico",article.Fields["rotulo"]);
        var input=ExpansionValues() with {Version=article.Record.Version};
        await staff.ActAsync("comunicados",id,"ler-comunicado",input,[],ExpansionCt);
        await staff.ActAsync("comunicados",id,"ler-comunicado",input,[],ExpansionCt);
        Assert.Equal("1",(await admin.ReadAsync("comunicados",id,ExpansionCt)).Fields["leituras"]);
        Assert.Empty((await staff.ListAsync("comunicados",tag,1,ExpansionCt,network:new(Language:"Inglês"))).Items);
        Assert.Single((await staff.ListAsync("comunicados",tag,1,ExpansionCt,network:new("Alerta","Publicado","Português"))).Items);
        await ActExpanded(admin,"comunicados",id,"retirar-comunicado",("motivo","Revisar"));
        Assert.Empty((await staff.ListAsync("comunicados",tag,1,ExpansionCt)).Items);
        var current=await admin.ReadAsync("dicionarios-rede",terms,ExpansionCt);
        await admin.SaveAsync("dicionarios-rede",terms,ExpansionValues(("nome",tag),("tipo",tag),("status","Inativo")) with
            {Version=current.Record.Version,Grids=new(){["termosRede"]=[..ChargingOffice.Rows(current.Fields,"termosRede")] }},[],ExpansionCt);
        await Assert.ThrowsAsync<InvalidData>(()=>ActExpanded(admin,"comunicados",id,"publicar-comunicado"));
    }

    [Fact]
    public async Task ExpansionChargingOfficeFeedbackScopesContactAndKeepsReplyAcrossReopening()
    {
        await using var db=OpenChargingDatabase();
        await using var tx=await db.Database.BeginTransactionAsync();
        var agent=await SignIn(db,"tecnico");
        var staff=new ExpansionDirectory(db,agent,Products.Find("recarga")!,new FileVerification(null,0,false));
        var admin=new ExpansionDirectory(db,await SignIn(db,"admin",agent.CompanyId,agent.BranchId),Products.Find("recarga")!,new FileVerification(null,0,false));
        var tag=Fresh();
        const string kind="retornos-rede";
        Task<Guid> Submit(ExpansionDirectory d)=>AddExpanded(d,kind,("nome",tag),("tipo","Problema"),("contato",tag+"@tonni.test"),("texto","Conector ocupado"));
        var other=await Submit(admin);
        var id=await Submit(staff);
        await Assert.ThrowsAsync<MissingRecord>(()=>staff.ReadAsync(kind,other,ExpansionCt));
        await ActExpanded(staff,kind,id,"enviar-retorno");
        await Assert.ThrowsAsync<AccessDenied>(()=>ActExpanded(staff,kind,id,"responder-retorno",("resposta","Indevida")));
        await ActExpanded(admin,kind,id,"responder-retorno",("resposta","Conector em teste"));
        await ActExpanded(staff,kind,id,"reabrir-retorno",("motivo","Conferir tomada"));
        await ActExpanded(admin,kind,id,"responder-retorno",("resposta","Disponível"));
        var shown=await staff.ReadAsync(kind,id,ExpansionCt);
        Assert.Equal("Disponível",shown.Fields["resposta"]);
        Assert.Contains("Conector em teste",shown.Fields["historicoRetorno"]);
        Assert.Contains("Conferir tomada",shown.Fields["historicoRetorno"]);
        Assert.Single((await staff.ListAsync(kind,shown.Fields["protocolo"],1,ExpansionCt,network:new("Problema","Respondido"))).Items);
        await Assert.ThrowsAsync<InvalidData>(()=>staff.ListAsync(kind,null,1,ExpansionCt,network:new(Start:"2027-01-02",End:"2027-01-01")));
    }

    [Fact]
    public async Task ExpansionChargingOfficeKeepsOneVersionAndMenuPerProfile()
    {
        await using var db=OpenChargingDatabase();
        await using var tx=await db.Database.BeginTransactionAsync();
        var d=await Expanded(db,"recarga");
        var tag=Fresh();
        Task<Guid> Version(string v)=>AddExpanded(d,"versoes-rede",("nome",tag),("tipo","Web"),("versao",v),("texto","Teste"));
        await Assert.ThrowsAsync<InvalidData>(()=>Version("inválida"));
        var first=await Version("1.0");
        var next=await Version("2.0");
        await ActExpanded(d,"versoes-rede",first,"publicar-versao");
        await Assert.ThrowsAsync<InvalidData>(()=>ActExpanded(d,"versoes-rede",next,"publicar-versao"));
        await ActExpanded(d,"versoes-rede",first,"retirar-versao",("motivo","Nova versão"));
        await ActExpanded(d,"versoes-rede",next,"publicar-versao");
        Task<Guid> Menu(string profile,string target,string type="Página")=>AddExpanded(d,"menu-rede",("nome",tag+profile),
            ("perfil",profile),("destino",target),("tipo",type),("ordem","13"),("status","Ativo"));
        await Assert.ThrowsAsync<InvalidData>(()=>Menu("Todos","menu-rede"));
        await Assert.ThrowsAsync<InvalidData>(()=>Menu("Todos","operacao","Diretório"));
        await Menu("Todos","operacao");
        await Menu("Administração","operacao","Atalho");
        await Assert.ThrowsAsync<InvalidData>(()=>Menu("Todos","operacao"));
        var prefs=await ChargingOffice.MenuAsync(d,ExpansionCt);
        Assert.Equal((tag+"Administração","Atalho",13),(prefs["operacao"].Name,prefs["operacao"].Kind,prefs["operacao"].Order));
    }

    [Fact]
    public async Task ExpansionChargingOfficeValidatesPrepaymentAndUniqueExternalReceipt()
    {
        await using var db=OpenChargingDatabase();
        await using var tx=await db.Database.BeginTransactionAsync();
        var d=await Expanded(db,"recarga");
        var tag=Fresh();
        Task<Guid> Channel(string second,string address="https://example.test/pay")=>d.SaveAsync("meios-rede",null,
            ExpansionValues(("nome",tag),("tipo","Pix"),("ordem","10"),("status","Ativo"),("gateway",address)) with {Grids=new(){
                ["opcoesRecarga"]=[new(){["valor"]="20",["status"]="Ativo"},new(){["valor"]=second,["status"]="Inativo"}]}},[],ExpansionCt);
        await Assert.ThrowsAsync<InvalidData>(()=>Channel("20.00"));
        await Assert.ThrowsAsync<InvalidData>(()=>Channel("50","https://example.test/pay?conta=demo"));
        var id=await Channel("50");
        var driver=await ChargingDriver(d,tag);
        Task<Guid> Credit(string amount)=>AddExpanded(d,"carteira",("nome",Fresh()),("tipo","Pré-pagamento confirmado"),("valor",amount),
            ("motorista",driver.ToString()),("canalRede",id.ToString()),("referenciaExterna",tag));
        await Assert.ThrowsAsync<InvalidData>(()=>Credit("50"));
        var credit=await Credit("20");
        await ActExpanded(d,"carteira",credit,"creditar");
        await Assert.ThrowsAsync<InvalidData>(()=>Credit("20"));
        Assert.Equal(20m,(await Wallet(d,driver)).Available);
        var option=Assert.Single((await ChargingOffice.ConsoleAsync(d,ExpansionCt)).Channels,x=>x.Id==id);
        Assert.Equal("20",Assert.Single(option.Amounts));
    }

    [Theory]
    [InlineData("Manual por e-mail",false,20,"Paga",9)]
    [InlineData("Manual por e-mail",false,2,"Aguardando pagamento",2)]
    [InlineData("Manual por e-mail",true,2,"Paga",-9)]
    [InlineData("Manual em dinheiro",false,2,"Sem cobrança",2)]
    public async Task ExpansionChargingOfficeClosesManualOnceWithFrozenTerms(string mode,bool allow,int opening,string expected,int remaining)
    {
        await using var db=OpenChargingDatabase();
        var d=await Expanded(db,"recarga");
        var admin=await SignIn(db,"admin");
        var tag=Fresh();
        Guid driver,session;
        string token;
        ChargingDevice device;
        await using(var tx=await db.Database.BeginTransactionAsync())
        {
            var rules=await ChargingRule(d,tag,allow);
            await Assert.ThrowsAsync<InvalidData>(()=>ChargingRule(d,Fresh(),allow));
            driver=await ChargingDriver(d,tag);
            await ChargingCredit(d,driver,opening.ToString(CultureInfo.InvariantCulture));
            var station=await AddExpanded(d,"estacoes",("nome",tag),("endereco","Rua do teste"),("cidade","Contagem"));
            var rate=await AddExpanded(d,"tarifas",("nome",tag),("valor","2.10"));
            var port=await AddExpanded(d,"conectores",("nome",tag),("estacao",station.ToString()),("tarifa",rate.ToString()),
                ("status","Disponível"),("tipo","Tipo 2"),("potencia","22"));
            var info=await ExpansionChargingViews.ReadAsync(d,"operacao",new(Search:tag),ExpansionCt);
            Assert.True(Assert.Single(info.Points).Stale);
            device=new(admin.CompanyId,admin.BranchId,port,1);
            Task<Guid> Start(string email)=>AddExpanded(d,"sessoes",("nome",tag),("estacao",station.ToString()),("conector",port.ToString()),
                ("pagamento",mode),("emailCarga",email));
            await Assert.ThrowsAsync<InvalidData>(()=>Start("desconhecido-"+tag+"@tonni.test"));
            session=await Start(mode=="Manual por e-mail"?tag+"@tonni.test":"");
            var pending=await d.ReadAsync("sessoes",session,ExpansionCt);
            token=pending.Fields["identificadorRecarga"];
            Assert.Equal(2.2m,decimal.Parse(pending.Fields["tarifaContratada"],CultureInfo.InvariantCulture));
            // O encerramento usa o preço da solicitação mesmo que a configuração deixe de vigorar.
            await ActExpanded(d,"parametros-rede",rules,"arquivar");
            await tx.CommitAsync();
        }
        var gateway=new ExpansionCharging(db);
        async Task<JsonElement> Send(string action,object data)=>JsonSerializer.SerializeToElement(
            (await gateway.ReceiveAsync(device,JsonSerializer.Serialize(new object[]{2,Fresh(),action,data}),ExpansionCt)).Result);
        var now=DateTimeOffset.UtcNow;
        var start=await Send("StartTransaction",new{connectorId=1,idTag=token,meterStart=1000,timestamp=now.AddMinutes(-8).ToString("O")});
        var stop=new{transactionId=start.GetProperty("transactionId").GetInt32(),meterStop=6000,timestamp=now.ToString("O")};
        await Send("StopTransaction",stop);
        await Send("StopTransaction",stop);
        var closed=await d.ReadAsync("sessoes",session,ExpansionCt);
        Assert.Equal("Encerrada",closed.Record.State);
        Assert.Equal(1.25m,decimal.Parse(closed.Fields["carbono"],CultureInfo.InvariantCulture));
        Assert.Equal(0.5m,decimal.Parse(closed.Fields["adicional"],CultureInfo.InvariantCulture));
        var bill=Assert.Single(await ExpansionChargingViews.LinksAsync(d,"sessoes",closed,ExpansionCt)).Id;
        Assert.Equal(expected,(await d.ReadAsync("transacoes",bill,ExpansionCt)).Record.State);
        var statement=await Wallet(d,driver);
        Assert.Equal((decimal)remaining,statement.Available);
        Assert.Equal(expected=="Paga"?2:1,statement.Lines.Length);
        var received=await ExpansionChargingViews.ReadAsync(d,"baixas-recarga",new(Driver:driver.ToString()),ExpansionCt);
        Assert.Equal(expected=="Paga"?1:0,received.Lines.Length);
        if(expected=="Paga")
        {
            await using var tx=await db.Database.BeginTransactionAsync();
            if(remaining<0)
            {
                await ChargingCredit(d,driver,"3");
                Assert.Equal((decimal)remaining+3,(await Wallet(d,driver)).Available);
            }
            await ActExpanded(d,"transacoes",bill,"estornar",("motivo","Revisão"));
            Assert.Equal((decimal)opening+(remaining<0?3:0),(await Wallet(d,driver)).Available);
        }
    }
}
