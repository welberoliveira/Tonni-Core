using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Infrastructure;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    private static async Task<(Guid Client, Guid Case)> LawCase(ExpansionDirectory law, string reference)
    {
        var client = await AddExpanded(law, "clientes", ("nome", "Cliente " + reference));
        var process = await AddExpanded(law, "processos", ("nome", "Processo " + reference), ("cliente", client.ToString()),
            ("area","Cível"), ("classe","Procedimento comum"), ("fase","Inicial"), ("tribunal","Tribunal de teste"), ("responsavel","Equipe local"));
        return (client, process);
    }

    private static decimal LawMoney(ExpansionDetail record, string field) => decimal.Parse(record.Fields[field], CultureInfo.InvariantCulture);

    [Fact]
    public async Task ExpansionLawCalendarPreservesPublishedDeadlineWhenEditingAndHidesFinalEntries()
    {
        await using var db = Open("advocacia");
        await using var transaction = await db.Database.BeginTransactionAsync();
        var law = await Expanded(db, "advocacia");
        var stamp = Fresh();
        var (client, process) = await LawCase(law, stamp);
        var publication = await AddExpanded(law,"publicacoes", ("nome","Análise " + stamp), ("processo",process.ToString()),
            ("data","2026-02-01"), ("texto","Texto fictício"));
        await Assert.ThrowsAsync<InvalidData>(() => ActExpanded(law,"publicacoes",publication,"prazo",
            ("data","2026-01-31"), ("responsavel","Equipe")));
        await ActExpanded(law, "publicacoes", publication, "prazo", ("data","2026-02-19"), ("responsavel","Equipe"),
            ("tipo","Audiência"), ("hora","14:25"), ("local","Sala 5"), ("dias","10"), ("contagem","Dias úteis"));
        var source = await law.ReadAsync("publicacoes",publication,ExpansionCt);
        var id = Guid.Parse(source.Fields["prazoVinculado"]);
        var meeting = await law.ReadAsync("agenda",id,ExpansionCt);
        var edit = new ExpansionInput(Guid.NewGuid(),meeting.Record.Version,new(meeting.Fields));
        edit.Fields!["local"] = "Sala 7";
        edit.Fields.Remove("publicacao");
        await law.SaveAsync("agenda",id,edit,[],ExpansionCt);
        var filter = new LawCalendarFilter("agenda","Equipe",process.ToString(),"Audiência",client.ToString(),stamp,Month:"2026-02",Day:"2026-02-19");
        var view = await ExpansionLawCalendar.ReadAsync(law, filter, ExpansionCt);
        Assert.Equal("Sala 7",Assert.Single(view.Results).Place);
        Assert.Equal(id,Assert.Single(view.Schedule).Id);
        var revised = await law.ReadAsync("agenda",id,ExpansionCt);
        Assert.Equal(publication,Assert.Single(await ExpansionLawCalendar.LinksAsync(law,"agenda",revised,ExpansionCt)).Id);
        edit.Fields["publicado"] = "2026-02-03";
        await Assert.ThrowsAsync<InvalidData>(() => law.SaveAsync("agenda",id,
            edit with {Operation = Guid.NewGuid(),Version = revised.Record.Version},[],ExpansionCt));
        await ActExpanded(law,"agenda",id,"concluir-prazo");
        Assert.Empty((await ExpansionLawCalendar.ReadAsync(law,filter,ExpansionCt)).Results);
        await Assert.ThrowsAsync<InvalidData>(() => ActExpanded(law,"agenda",id,"arquivar"));
        await Assert.ThrowsAsync<InvalidData>(() => ActExpanded(law,"publicacoes",publication,"prazo", ("data","2026-02-19"), ("responsavel","Equipe")));
    }

    [Fact]
    public async Task ExpansionLawCalendarBucketsFollowBranchPermissionsAndAttendanceTransitions()
    {
        await using var db = Open("advocacia");
        await using var transaction = await db.Database.BeginTransactionAsync();
        var staff = await SignIn(db,"tecnico");
        var admin = await SignIn(db,"admin",staff.CompanyId,staff.BranchId);
        var law = new ExpansionDirectory(db,admin,Products.Find("advocacia")!,new FileVerification(null,0,false));
        var restricted = new ExpansionDirectory(db,staff,Products.Find("advocacia")!,new FileVerification(null,0,false));
        var stamp = Fresh();
        var date = ClimateAgenda.LocalDay(DateTimeOffset.UtcNow);
        string Day(int i) => date.AddDays(i).ToString("yyyy-MM-dd",CultureInfo.InvariantCulture);
        foreach (var offset in new[] { -1, 0, 1, 7, 8, 30, 31 })
            await AddExpanded(law,"agenda", ("nome",stamp + " " + offset), ("responsavel","Equipe"), ("data", Day(offset)));
        var os = await AddExpanded(law,"ordens-atendimento", ("nome","Visita " + stamp), ("data",Day(0)), ("hora","15:00"), ("valor","500"));
        await ActExpanded(law,"ordens-atendimento",os,"iniciar-atendimento");
        await ActExpanded(law,"ordens-atendimento",os,"concluir-atendimento");
        var identifier = await AddExpanded(law,"receber", ("nome","Entrada " + stamp), ("data",Day(0)), ("valor","170"));
        var original = await ExpansionLawCalendar.ReadAsync(law,new(Search:stamp),ExpansionCt);
        Assert.Equal([1,2,2,2,1,8],original.Periods.Select(x => x.Count).ToArray());
        Assert.Equal(170m,original.Periods.Last().Total);
        Assert.DoesNotContain(original.Results,x => x.Id == os);
        Assert.Throws<AccessDenied>(() => restricted.Resolve("custo-hora"));
        Assert.Throws<AccessDenied>(() => restricted.Resolve("fornecedores"));
        Assert.Throws<AccessDenied>(() => restricted.Resolve("caixa"));
        await Assert.ThrowsAsync<AccessDenied>(() => restricted.ReadAsync("receber",identifier,ExpansionCt));
        var limited = await ExpansionLawCalendar.ReadAsync(restricted,new(Search:stamp),ExpansionCt);
        Assert.Equal(7,limited.Results.Length);
        Assert.All(limited.Results, x => Assert.Null(x.OpenAmount));
        await Assert.ThrowsAsync<AccessDenied>(() => ExpansionLawCalendar.ReadAsync(restricted,new(Category:"honorarios"),ExpansionCt));
        var other = admin.Units.First(x => x.BranchId != staff.BranchId && x.Active && x.Can(Permission.Operations));
        var otherOffice = new ExpansionDirectory(db,await SignIn(db,"admin",other.CompanyId,other.BranchId), Products.Find("advocacia")!,new FileVerification(null,0,false));
        Assert.Empty((await ExpansionLawCalendar.ReadAsync(otherOffice,new(Search:stamp),ExpansionCt)).Results);
        await Assert.ThrowsAsync<MissingRecord>(() => otherOffice.ReadAsync("agenda",limited.Results.First().Id,ExpansionCt));
    }

    [Fact]
    public async Task ExpansionLawFeePlanMaintainsCentsAndCalendarWithoutDoubleCounting()
    {
        await using var db = Open("advocacia");
        await using var transaction = await db.Database.BeginTransactionAsync();
        var law = await Expanded(db, "advocacia");
        var stamp = Fresh();
        var (client, process) = await LawCase(law, stamp);
        var fee = await AddExpanded(law,"honorarios", ("nome","Contrato " + stamp), ("processo",process.ToString()),
            ("valor","100.00"), ("parcelas","3"), ("data","2028-01-31"));
        var plan = ExpansionValues() with {Version=(await law.ReadAsync("honorarios",fee,ExpansionCt)).Record.Version};
        await law.ActAsync("honorarios",fee,"gerar-parcelas",plan,[],ExpansionCt);
        await law.ActAsync("honorarios",fee,"gerar-parcelas",plan,[],ExpansionCt);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => law.ActAsync("honorarios",fee,"gerar-parcelas",plan with {Operation=Guid.NewGuid()},[],ExpansionCt));
        var filter = new LawCalendarFilter("honorarios",Process:process.ToString(),Client:client.ToString(),Month:"2028-02");
        var view = await ExpansionLawCalendar.ReadAsync(law,filter,ExpansionCt);
        Assert.Equal(["2028-01-31","2028-02-29","2028-03-31"],view.Results.Select(x => x.Due.ToString("yyyy-MM-dd")).ToArray());
        Assert.Equal([33.34m,33.33m,33.33m],view.Results.Select(x=>x.OpenAmount!.Value).ToArray());
        Assert.Single(view.Schedule);
        var first = view.Results[0].Id;
        await Assert.ThrowsAsync<InvalidData>(() => ActExpanded(law,"receber",first,"cancelar-titulo",("motivo","Incorreto")));
        await Assert.ThrowsAsync<InvalidData>(() => ActExpanded(law,"receber",first,"arquivar"));
        await ActExpanded(law,"receber",first,"liquidar",("baixa","10"),("liquidacao","2028-02-01"),("meio","Pix"));
        Assert.Equal(90m,(await ExpansionLawCalendar.ReadAsync(law,filter,ExpansionCt)).Periods.Last().Total);
        await Assert.ThrowsAsync<InvalidData>(() => ActExpanded(law,"receber",first,"liquidar",("baixa","23.35"),("liquidacao","2028-02-01"),("meio","Pix")));
        await Assert.ThrowsAsync<InvalidData>(() => ActExpanded(law,"honorarios",fee,"cancelar-honorario",("motivo","Teste")));
        var movement = Guid.Parse((await law.ReadAsync("receber",first,ExpansionCt)).Fields["ultimaBaixa"]);
        await ActExpanded(law,"caixa",movement,"estornar",("data","2028-02-02"),("motivo","Ajuste"));
        var reverted = await law.ReadAsync("honorarios",fee,ExpansionCt);
        Assert.Equal(100m,LawMoney(reverted,"saldo"));
        Assert.Equal("Parcelado",reverted.Record.State);
        await ActExpanded(law,"honorarios",fee,"cancelar-honorario",("motivo","Rescisão"));
        Assert.Empty((await ExpansionLawCalendar.ReadAsync(law,filter,ExpansionCt)).Results);
        foreach (var entry in view.Results)
            Assert.Equal("Cancelado",(await law.ReadAsync("receber",entry.Id,ExpansionCt)).Record.State);
    }

    [Fact]
    public async Task ExpansionLawPayoutPreventsOvercommitmentAndReversesBothMovements()
    {
        await using var db = Open("advocacia");
        await using var transaction = await db.Database.BeginTransactionAsync();
        var law = await Expanded(db, "advocacia");
        var stamp = Fresh();
        var start = (await ExpansionLawCalendar.CashAsync(law,ExpansionCt)).LastOrDefault()?.Balance ?? 0m;
        var supplier = await AddExpanded(law,"fornecedores", ("nome","Parceiro " + stamp));
        var (client, _) = await LawCase(law,stamp);
        var fee = await AddExpanded(law,"honorarios", ("nome","Contrato " + stamp), ("cliente",client.ToString()),
            ("valor","120.00"), ("parcelas","2"), ("data","2026-11-30"), ("periodicidade","Trimestral"));
        await ActExpanded(law,"honorarios",fee,"receber-honorario", ("liquidacao","2026-12-12"), ("meio","Pix"));
        var paid = await law.ReadAsync("honorarios",fee,ExpansionCt);
        Assert.Equal("Recebido",paid.Record.State);
        var bills = await ExpansionLawCalendar.LinksAsync(law,"honorarios",paid,ExpansionCt);
        Assert.Equal(["2026-11-30","2027-02-28"],bills.Select(b=>b.Date).ToArray());
        var movement = Guid.Parse((await law.ReadAsync("receber",bills[0].Id,ExpansionCt)).Fields["ultimaBaixa"]);
        Task<Guid> Allocate(string amount) => ActExpanded(law,"honorarios",fee,"gerar-repasse",
            ("fornecedor",supplier.ToString()), ("valor",amount), ("data","2026-12-14"));
        await Allocate("90");
        await Assert.ThrowsAsync<InvalidData>(() => Allocate("30.01"));
        var payable = Assert.Single((await law.ListAsync("pagar",stamp,1,ExpansionCt)).Items);
        await ActExpanded(law,"pagar",payable.Id,"liquidar", ("liquidacao","2026-12-14"), ("baixa","90"), ("meio","Pix"));
        var debit = Guid.Parse((await law.ReadAsync("pagar",payable.Id,ExpansionCt)).Fields["ultimaBaixa"]);
        Task<Guid> Undo(Guid id) => ActExpanded(law,"caixa",id,"estornar", ("data","2026-12-15"), ("motivo","Revisão"));
        Assert.Equal(start + 30, (await ExpansionLawCalendar.CashAsync(law,ExpansionCt)).Last().Balance);
        await Assert.ThrowsAsync<InvalidData>(() => Undo(movement));
        await Undo(debit);
        await Assert.ThrowsAsync<InvalidData>(() => Undo(debit));
        await ActExpanded(law,"pagar",payable.Id,"cancelar-titulo",("motivo","Cancelado pelo parceiro"));
        await Undo(movement);
        var revised = await law.ReadAsync("honorarios",fee,ExpansionCt);
        Assert.Equal(60m, LawMoney(revised,"saldo"));
        Assert.Equal(0m, LawMoney(revised,"repasses"));
        Assert.Equal(start + 60, (await ExpansionLawCalendar.CashAsync(law,ExpansionCt)).Last().Balance);
        await Assert.ThrowsAsync<InvalidData>(() => ActExpanded(law,"fornecedores",supplier,"arquivar"));
    }

    [Fact]
    public async Task ExpansionLawFinanceSeparatesMonthlyReversalsAndOpenClientAmounts()
    {
        await using var db = Open("advocacia");
        await using var transaction = await db.Database.BeginTransactionAsync();
        var law = await Expanded(db, "advocacia");
        var stamp = Fresh();
        var (client, process) = await LawCase(law,stamp);
        var fee = await AddExpanded(law,"honorarios", ("nome","Serviço " + stamp), ("processo",process.ToString()),
            ("responsavel",stamp), ("valor","160"), ("parcelas","2"), ("data","2026-11-30"));
        await ActExpanded(law,"honorarios",fee,"receber-honorario", ("liquidacao","2026-11-30"), ("meio","Pix"));
        var first = (await ExpansionLawCalendar.LinksAsync(law,"honorarios",await law.ReadAsync("honorarios",fee,ExpansionCt),ExpansionCt))[0];
        var movement = Guid.Parse((await law.ReadAsync("receber",first.Id,ExpansionCt)).Fields["ultimaBaixa"]);
        await ActExpanded(law,"caixa",movement,"estornar",("data","2026-12-01"),("motivo","Conferência"));
        await AddExpanded(law,"cobrancas", ("cliente",client.ToString()), ("valor","50"), ("meio","Boleto"),
            ("data","2026-11-28"), ("nome","Cobrança " + stamp));
        var november = await ExpansionLawCalendar.FinanceAsync(law,"2026-11",ExpansionCt);
        var december = await ExpansionLawCalendar.FinanceAsync(law,"2026-12",ExpansionCt);
        Assert.Equal(160m,Assert.Single(november.Owners,x=>x.Label == stamp).Receipts);
        Assert.Equal(-80m,Assert.Single(december.Owners,x=>x.Label == stamp).Receipts);
        var pending = Assert.Single(december.Pending,x=>x.Client == "Cliente " + stamp);
        Assert.Equal(130m,pending.Due);
        Assert.Equal(2,pending.Count);
        Assert.Equal(12,december.History.Length);
        Assert.Equal(november.History.First(),december.History[1]);
        await Assert.ThrowsAsync<InvalidData>(()=>ExpansionLawCalendar.FinanceAsync(law,"2026-13",ExpansionCt));
    }

    [Fact]
    public async Task ExpansionLawCashHandlingProtectsDraftsAndTracksReceipts()
    {
        await using var db = Open("advocacia");
        await using var transaction = await db.Database.BeginTransactionAsync();
        var law = await Expanded(db,"advocacia");
        var stamp = Fresh();
        var billing = await AddExpanded(law,"cobrancas", ("nome","Mensalidade " + stamp), ("valor","90"),
            ("data","2026-12-01"), ("meio","Boleto"));
        var payment = ExpansionValues(("baixa","90"), ("liquidacao","2026-12-12"), ("meio","Pix"))
            with {Version=(await law.ReadAsync("cobrancas",billing,ExpansionCt)).Record.Version};
        await law.ActAsync("cobrancas",billing,"liquidar",payment,[],ExpansionCt);
        await law.ActAsync("cobrancas",billing,"liquidar",payment,[],ExpansionCt);
        var posted = Assert.Single((await law.ListAsync("caixa",stamp,1,ExpansionCt)).Items);
        Assert.Equal("Pago",(await law.ReadAsync("cobrancas",billing,ExpansionCt)).Record.State);
        await Assert.ThrowsAsync<InvalidData>(() => ActExpanded(law,"caixa",posted.Id,"estornar",("motivo","Teste"),("data","2026-12-10")));
        var manual = await AddExpanded(law,"caixa", ("nome","Retirada " + stamp), ("valor","30"), ("tipo","Sangria"), ("data","2026-12-12"));
        Assert.DoesNotContain(await ExpansionLawCalendar.CashAsync(law,ExpansionCt),x => x.Id == manual);
        await ActExpanded(law,"caixa",manual,"confirmar");
        await Assert.ThrowsAsync<InvalidData>(() => ActExpanded(law,"caixa",manual,"arquivar"));
        var lines = (await ExpansionLawCalendar.CashAsync(law,ExpansionCt)).Where(x => x.Name.Contains(stamp)).ToArray();
        Assert.Equal(60m,lines.Sum(x => x.Amount));
        Assert.Equal(2, lines.Length);
    }

    [Fact]
    public async Task ExpansionLawCostAndCalendarRejectInvalidValuesAndUnrelatedClients()
    {
        await using var db = Open("advocacia");
        await using var transaction = await db.Database.BeginTransactionAsync();
        var law = await Expanded(db,"advocacia");
        var stamp = Fresh();
        var (client, process) = await LawCase(law,stamp);
        var other = await AddExpanded(law,"clientes", ("nome","Outro " + stamp));
        var calculation = ExpansionValues(("nome","Custo " + stamp), ("advogados","2"), ("horasDia","5"), ("dias","20"),
            ("horasCaso","8"), ("inad","10"), ("equipe","6000"), ("aluguel","2000"), ("sistemas","1000"),
            ("retirada","1000"), ("tabela","90"), ("imposto","10"), ("margem","20"));
        var cost = await law.SaveAsync("custo-hora",null,calculation,[],ExpansionCt);
        var result = await law.ReadAsync("custo-hora",cost,ExpansionCt);
        Assert.Equal(50m,LawMoney(result,"custoHora"));
        Assert.Equal(79.37m,LawMoney(result,"horaAlvo"));
        Assert.Equal(634.96m,LawMoney(result,"totalCaso"));
        Assert.Equal(720m,LawMoney(result,"totalTabela"));
        calculation.Fields!["margem"] = "90";
        await Assert.ThrowsAsync<InvalidData>(() => law.SaveAsync("custo-hora",null,calculation with {Operation=Guid.NewGuid()},[],ExpansionCt));
        db.ChangeTracker.Clear();
        await Assert.ThrowsAsync<InvalidData>(() => AddExpanded(law,"agenda", ("nome",stamp), ("cliente",other.ToString()),
            ("processo",process.ToString()), ("responsavel","Equipe"), ("data","2026-12-19")));
        db.ChangeTracker.Clear();
        await Assert.ThrowsAsync<InvalidData>(() => AddExpanded(law,"agenda", ("nome",stamp), ("tipo","Audiência"),
            ("responsavel","Equipe"), ("data","2026-12-19")));
        db.ChangeTracker.Clear();
        await Assert.ThrowsAsync<InvalidData>(() => AddExpanded(law,"honorarios", ("nome",stamp), ("cliente",client.ToString()),
            ("data","2026-12-19"), ("parcelas","4"), ("valor","0.03")));
    }
}
