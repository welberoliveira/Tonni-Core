using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Infrastructure;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    private static TonniDb OpenChargingDatabase() => Open("recarga");

    private static Task<Guid> ChargingDriver(ExpansionDirectory service, string tag) =>
        AddExpanded(service,"motoristas",("nome","Motorista " + tag),("email",tag + "@tonni.test"),("status","Ativo"));

    private static async Task<Guid> ChargingCredit(ExpansionDirectory service, Guid driver, string amount)
    {
        var credit = await AddExpanded(service,"carteira",("nome","Crédito " + Fresh()),("motorista",driver.ToString()),
            ("tipo","Crédito de teste"),("valor",amount));
        await ActExpanded(service,"carteira",credit,"creditar");
        return credit;
    }

    private static Task<ChargingView> Wallet(ExpansionDirectory service, Guid driver) =>
        ExpansionChargingViews.ReadAsync(service,"movimentos-carteira",new(Driver:driver.ToString()),ExpansionCt);

    [Fact]
    public async Task ExpansionChargingWalletReservesOnceAndRestoresOnlyRejectedWithdrawals()
    {
        await using var db = OpenChargingDatabase();
        await using var tx = await db.Database.BeginTransactionAsync();
        var service = await Expanded(db,"recarga");
        var driver = await ChargingDriver(service,Fresh());
        var credit = await ChargingCredit(service,driver,"80.79");
        Task<Guid> Request(string amount) => AddExpanded(service,"saques",("nome",Fresh()),("valor",amount),
            ("motorista",driver.ToString()),("destinoSaque","Favorecido de demonstração"));
        var first = await Request("50.10");
        var reserve = ExpansionValues() with {Version=(await service.ReadAsync("saques",first,ExpansionCt)).Record.Version};
        await service.ActAsync("saques",first,"reservar",reserve,[],ExpansionCt);
        await service.ActAsync("saques",first,"reservar",reserve,[],ExpansionCt);
        Assert.Equal(30.69m,(await Wallet(service,driver)).Available);
        var second = await Request("31");
        await Assert.ThrowsAsync<InvalidData>(()=> ActExpanded(service,"saques",second,"reservar"));
        await Assert.ThrowsAsync<InvalidData>(()=> ActExpanded(service,"carteira",credit,"reverter-credito",("motivo","Em uso")));
        await ActExpanded(service,"saques",first,"rejeitar",("motivo","Cancelar"));
        Assert.Equal(80.79m,(await Wallet(service,driver)).Available);
        await ActExpanded(service,"saques",second,"reservar");
        await ActExpanded(service,"saques",second,"aprovar",("motivo","Aprovação interna"));
        await Assert.ThrowsAsync<InvalidData>(()=> ActExpanded(service,"saques",second,"rejeitar",("motivo","Reenvio")));
        var view = await Wallet(service,driver);
        Assert.Equal(49.79m,view.Available);
        Assert.Equal(5,view.Lines.Length);
        Assert.Equal(0m,view.Lines.First().Gross);
        Assert.Equal(49.79m,(await ExpansionChargingViews.ReadAsync(service,"movimentos-carteira",
            new(Driver:driver.ToString(),From:"2020-01-01",To:"2020-01-31"),ExpansionCt)).Available);
    }

    [Fact]
    public async Task ExpansionChargingCardsChecksOwnerAndWalletOnlyMovesOnConfirmation()
    {
        await using var db = OpenChargingDatabase();
        await using var tx = await db.Database.BeginTransactionAsync();
        var service = await Expanded(db,"recarga");
        var driver = await ChargingDriver(service,Fresh());
        var other = await ChargingDriver(service,Fresh());
        var tag = Fresh();
        var card = await AddExpanded(service,"cartoes-recarga",("nome",tag),("motorista",driver.ToString()),("status","Ativo"));
        await Assert.ThrowsAsync<InvalidData>(()=> AddExpanded(service,"cartoes-recarga",("nome",tag),("motorista",other.ToString()),("status","Ativo")));
        Task<Guid> Draft(Guid id) => AddExpanded(service,"carteira",("nome",Fresh()),("motorista",id.ToString()),
            ("cartaoRede",card.ToString()),("tipo","Crédito de teste"),("valor","42.25"));
        await Assert.ThrowsAsync<InvalidData>(()=> Draft(other));
        var draft = await Draft(driver);
        Assert.Single((await service.ListAsync("cartoes-recarga",tag,1,ExpansionCt)).Items);
        Assert.Equal(0m,(await Wallet(service,driver)).Available);
        await ActExpanded(service,"carteira",draft,"creditar");
        await Assert.ThrowsAsync<InvalidData>(()=>ActExpanded(service,"carteira",draft,"arquivar"));
        await ActExpanded(service,"carteira",draft,"reverter-credito",("motivo","Estorno"));
        Assert.Equal(0m,(await Wallet(service,driver)).Available);
        Assert.Equal(2,(await Wallet(service,driver)).Lines.Length);
        var revision = ExpansionValues(("nome",tag),("motorista",driver.ToString()),("status","Inativo"))
            with {Version=(await service.ReadAsync("cartoes-recarga",card,ExpansionCt)).Record.Version};
        await service.SaveAsync("cartoes-recarga",card,revision,[],ExpansionCt);
        await Assert.ThrowsAsync<InvalidData>(()=>Draft(driver));
    }

    [Fact]
    public async Task ExpansionChargingGrantsAreScopedLimitedAndProtectedFromReuse()
    {
        await using var db = OpenChargingDatabase();
        await using var tx = await db.Database.BeginTransactionAsync();
        var service = await Expanded(db,"recarga");
        var driver = await ChargingDriver(service,Fresh());
        Task<Guid> Coupon(string day) => AddExpanded(service,"cupons",("nome",Fresh()),("validade",day),("valor","10"),("limite","1"));
        await Assert.ThrowsAsync<InvalidData>(() => Coupon("2020-01-01"));
        var coupon = await Coupon("2099-01-01");
        var command = ExpansionValues(("motorista",driver.ToString())) with {Version=1};
        await service.ActAsync("cupons",coupon,"emitir",command,[],ExpansionCt);
        await service.ActAsync("cupons",coupon,"emitir",command,[],ExpansionCt);
        var record = await service.ReadAsync("cupons",coupon,ExpansionCt);
        Assert.Equal("Esgotado",record.Record.State);
        Assert.Equal("1",record.Fields["emitidos"]);
        Assert.Single(await ExpansionChargingViews.LinksAsync(service,"cupons",record,ExpansionCt));
        await Assert.ThrowsAsync<InvalidData>(()=>ActExpanded(service,"cupons",coupon,"emitir",("motorista",driver.ToString())));
        await Assert.ThrowsAsync<InvalidData>(()=>ActExpanded(service,"cupons",coupon,"arquivar"));
    }

    [Fact]
    public async Task ExpansionChargingFinanceAndStationSearchRespectBranchAndPermissions()
    {
        await using var db = OpenChargingDatabase();
        await using var tx = await db.Database.BeginTransactionAsync();
        var staff = await SignIn(db,"tecnico");
        var admin = await SignIn(db,"admin",staff.CompanyId,staff.BranchId);
        var service = new ExpansionDirectory(db,admin,Products.Find("recarga")!,new FileVerification(null,0,false));
        var restricted = new ExpansionDirectory(db,staff,Products.Find("recarga")!,new FileVerification(null,0,false));
        var tag = Fresh();
        var driver = await ChargingDriver(service,tag);
        var credit = await ChargingCredit(service,driver,"20");
        await Assert.ThrowsAsync<AccessDenied>(()=>Wallet(restricted,driver));
        await Assert.ThrowsAsync<AccessDenied>(()=>restricted.ReadAsync("carteira",credit,ExpansionCt));
        Assert.Throws<AccessDenied>(()=>restricted.Resolve("emissoes"));
        Assert.Throws<AccessDenied>(()=>restricted.Resolve("baixas-recarga"));
        var other = admin.Units.First(x=> x.BranchId != admin.BranchId && x.Active && x.Can(Permission.Finance));
        var elsewhere = new ExpansionDirectory(db,await SignIn(db,"admin",other.CompanyId,other.BranchId),
            Products.Find("recarga")!,new FileVerification(null,0,false));
        await Assert.ThrowsAsync<MissingRecord>(()=>elsewhere.ReadAsync("carteira",credit,ExpansionCt));
        await Assert.ThrowsAsync<InvalidData>(()=>Wallet(elsewhere,driver));
        Assert.Empty((await ExpansionChargingViews.ReadAsync(elsewhere,"movimentos-carteira",new(Search:tag),ExpansionCt)).Lines);
    }

    [Fact]
    public async Task ExpansionChargingSessionBillsVerifiedKwhWithDiscountAndReversibleWallet()
    {
        await using var db = OpenChargingDatabase();
        var service = await Expanded(db,"recarga");
        var tag = Fresh();
        Guid driver, session, connector, grant, unrelated;
        string token;
        ChargingDevice device;
        var admin = await SignIn(db,"admin");
        await using (var tx = await db.Database.BeginTransactionAsync())
        {
            driver = await ChargingDriver(service,tag);
            var other = await ChargingDriver(service,Fresh());
            var station = await AddExpanded(service,"estacoes",("nome","Posto " + tag),("cidade","Contagem"),
                ("endereco","Rua de teste"),("latitude","-19.94"),("longitude","-44.05"));
            var rate = await AddExpanded(service,"tarifas",("nome",tag),("valor","2.20"));
            connector = await AddExpanded(service,"conectores",("nome",tag),("estacao",station.ToString()),("tarifa",rate.ToString()),
                ("status","Disponível"),("tipo","Tipo 2"),("potencia","22"));
            var points = await ExpansionChargingViews.ReadAsync(service,"mapa-rede",new(Search:tag,Plug:"Tipo 2"),ExpansionCt);
            Assert.Equal("Disponível",Assert.Single(points.Points).State);
            session = await AddExpanded(service,"sessoes",("nome","Pedido " + tag),("motorista",driver.ToString()),("estacao",station.ToString()),
                ("conector",connector.ToString()),("pagamento","Carteira de teste"));
            token = (await service.ReadAsync("sessoes",session,ExpansionCt)).Fields["identificadorRecarga"];
            var reserved = await ExpansionChargingViews.ReadAsync(service,"operacao",new(Search:tag),ExpansionCt);
            Assert.Equal("Reservado",Assert.Single(reserved.Points).State);
            await Assert.ThrowsAsync<InvalidData>(()=>ActExpanded(service,"conectores",connector,"manutencao",("status","Em manutenção")));
            var coupon = await AddExpanded(service,"cupons",("nome","Cupom " + tag),("validade","2099-01-01"),("valor","1.50"),("limite","2"));
            async Task<Guid> Issue(Guid customer)
            {
                await ActExpanded(service,"cupons",coupon,"emitir",("motorista",customer.ToString()));
                return Guid.Parse((await service.ReadAsync("cupons",coupon,ExpansionCt)).Fields["ultimaEmissao"]);
            }
            unrelated = await Issue(other);
            grant = await Issue(driver);
            device = new(admin.CompanyId,admin.BranchId,connector,1);
            await tx.CommitAsync();
        }
        var gateway = new ExpansionCharging(db);
        async Task<JsonElement> Send(string action, object data) => JsonSerializer.SerializeToElement(
            (await gateway.ReceiveAsync(device,JsonSerializer.Serialize(new object[] {2,Fresh(),action,data}),ExpansionCt)).Result);
        var now = DateTimeOffset.UtcNow;
        var start = await Send("StartTransaction",new {connectorId=1,idTag=token,meterStart=1000,timestamp=now.AddMinutes(-10).ToString("O")});
        var transactionId = start.GetProperty("transactionId").GetInt32();
        var stop = new { transactionId,meterStop=6000,timestamp=now.ToString("O") };
        await Send("StopTransaction",stop);
        await Send("StopTransaction",stop);
        var closed = await service.ReadAsync("sessoes",session,ExpansionCt);
        Assert.Equal(10m,decimal.Parse(closed.Fields["duracao"],CultureInfo.InvariantCulture));
        var bill = Assert.Single(await ExpansionChargingViews.LinksAsync(service,"sessoes",closed,ExpansionCt)).Id;
        await Send("StatusNotification",new {connectorId=1,status="Faulted",timestamp=now.AddSeconds(1).ToString("O")});
        await using var settlement = await db.Database.BeginTransactionAsync();
        await ActExpanded(service,"conectores",connector,"manutencao",("status","Disponível"));
        Assert.Equal("Indisponível",(await service.ReadAsync("conectores",connector,ExpansionCt)).Record.State);
        Task<Guid> Pay(Guid emission) => ActExpanded(service,"transacoes",bill,"baixar",("meio","Carteira"),("emissao",emission.ToString()));
        await Assert.ThrowsAsync<InvalidData>(()=>Pay(unrelated));
        await Assert.ThrowsAsync<InvalidData>(()=>Pay(grant));
        Assert.Equal("Disponível",(await service.ReadAsync("emissoes",grant,ExpansionCt)).Record.State);
        await ChargingCredit(service,driver,"20");
        await Pay(grant);
        await Assert.ThrowsAsync<InvalidData>(()=>Pay(grant));
        var row = Assert.Single((await ExpansionChargingViews.ReadAsync(service,"relatorio",new(Search:tag,Period:"hoje"),ExpansionCt)).Lines);
        Assert.Equal((5m,11m,1.50m,9.50m),(row.Energy,row.Gross,row.Discount,row.Net));
        Assert.Equal(10.50m,(await Wallet(service,driver)).Available);
        await ActExpanded(service,"transacoes",bill,"estornar",("motivo","Revisar lançamento"));
        Assert.Equal(20m,(await Wallet(service,driver)).Available);
        Assert.Equal("Disponível",(await service.ReadAsync("emissoes",grant,ExpansionCt)).Record.State);
        await Assert.ThrowsAsync<InvalidData>(()=>ActExpanded(service,"transacoes",bill,"baixar",("meio","Registro externo")));
        await ActExpanded(service,"transacoes",bill,"baixar",("meio","Registro externo"),("comprovante","Pagamento fictício"));
        var posted = await ExpansionChargingViews.ReadAsync(service,"baixas-recarga",new(Driver:driver.ToString()),ExpansionCt);
        Assert.Equal(3,posted.Lines.Length);
        Assert.Equal(11m,posted.Lines.Sum(x=>x.Net));
        Assert.Equal(0m,posted.Lines.Sum(x=>x.Discount));
        Assert.Equal(20m,(await Wallet(service,driver)).Available);
    }

    [Fact]
    public void ExpansionChargingDashboardPeriodsHandleLeapYearsAndInvalidInputs()
    {
        var day = new DateOnly(2028,3,1);
        var previous = ExpansionChargingViews.Range(new(Period:"anterior"),day);
        Assert.Equal(("2028-02-01","2028-02-29"),(previous.From,previous.To));
        Assert.Equal("2027-04-01",ExpansionChargingViews.Range(new(Period:"12"),day).From);
        Assert.Equal("2028-02-24",ExpansionChargingViews.Range(new(Period:"7"),day).From);
        Assert.Throws<InvalidData>(()=>ExpansionChargingViews.Range(new(From:"2028-01-02",To:"2028-01-01"),day));
        Assert.Throws<InvalidData>(()=>ExpansionChargingViews.Range(new(From:"2028-02-30"),day));
    }
}
