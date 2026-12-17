using System.Data;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Infrastructure;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task ExtinguisherDashboardCombinesScopedBalancesAppointmentsAndReversals()
    {
        var product = Products.Find("extintores")!;
        var options = TonniDb.UseTonniMySql(new DbContextOptionsBuilder<TonniDb>(),
            Environment.GetEnvironmentVariable("TONNI_TEST_BILLING_DATABASE")!).Options;
        await using var db = new TonniDb((DbContextOptions<TonniDb>)options, product);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var adminId = (await SignIn(db, "admin")).User.Id;
        var technicianId = (await SignIn(db, "tecnico")).User.Id;
        var company = new Company { Name = "Painel fictício " + Guid.NewGuid().ToString("N")[..8] };
        var branch = new Branch { CompanyId = company.Id, Name = "Matriz de teste", Headquarters = true };
        var other = new Branch { CompanyId = company.Id, Name = "Filial sem os lançamentos" };
        db.AddRange(company, branch, other, Link(branch, adminId, Roles.Administrator, Permission.Standard),
            Link(branch, technicianId, Roles.Technician, [Permission.Clients, Permission.Reports, Permission.Operations]),
            Link(other, adminId, Roles.Administrator, Permission.Standard));
        await db.SaveChangesAsync(ct);

        var current = new DateOnly(2024, 3, 31);
        var clock = new ReconciliationTestClock(new(2024, 3, 31, 16, 0, 0, TimeSpan.Zero));
        var admin = await SignIn(db, "admin", company.Id, branch.Id);
        var audit = new AccessService(db, admin);
        var customers = new CompanyService(db, admin, audit);
        var work = new WorkService(db, admin, audit, product);
        var board = new ExtinguisherBoard(db, admin, audit, work, product);
        var agenda = new ExtinguisherSchedule(db, admin, audit, work, product);
        var charge = new WorkshopReceivables(db, admin, audit, product);
        var payable = new WorkshopPayables(db, admin, audit, product);
        var counter = new WorkshopCounter(db, admin, audit, product);
        var customer = await Client("Cliente em espera");
        var scheduledClient = await Client("Cliente agendado");
        await Client("Cliente ativo");
        var archived = await Client("Cliente inativo");
        await customers.SetClientActiveAsync(archived, false, 1, ct);
        var due = ExtinguisherBoard.Today.AddDays(4);
        var waiting = await work.CreateAsync(new("Ordem aguardando retorno", customer, adminId, due), ct);
        var scheduled = await work.CreateAsync(new("Ordem já agendada", scheduledClient, technicianId, due), ct);
        var attempt = new ExtinguisherAttemptInput(Guid.NewGuid(), "Aguardando retorno", "Telefone", "Tentativa fictícia");
        await board.AddAttemptAsync(waiting, attempt, ct);
        await board.AddAttemptAsync(scheduled, attempt with { Operation = Guid.NewGuid() }, ct);
        await agenda.SaveAsync(null, new(Guid.NewGuid(), "Coleta", scheduledClient, scheduled, null, null, null, technicianId,
            due, new TimeOnly(10, 0), 15, null), ct);

        var feb = new DateOnly(2024, 2, 29);
        var mar = new DateOnly(2024, 3, 1);
        var april = new DateOnly(2024, 4, 1);
        var old = await Charge(feb, 230m);
        await charge.ReceiveAsync(old, new(Guid.NewGuid(), 1, feb, 200m, "Pix", null), ct);
        var title = await Charge(mar, 300m);
        await charge.ReceiveAsync(title, new(Guid.NewGuid(), 1, mar.AddDays(2), 120m, "Pix", null), ct);
        var second = await charge.ReceiveAsync(title, new(Guid.NewGuid(), 2, mar.AddDays(3), 30m, "Dinheiro", null), ct);
        var reverse = await charge.ReverseAsync(title, second.Id, new(Guid.NewGuid(), 3, "Estorno fictício"), ct);
        await db.WorkshopReceiptPayments.Where(row => row.Id == reverse.Id)
            .ExecuteUpdateAsync(update => update.SetProperty(row => row.ReceivedOn, mar.AddDays(4)), ct);
        var cancelled = await Charge(mar, 900m);
        await charge.SetCancelledAsync(cancelled, 1, true, "Cancelamento fictício", ct);
        await Charge(april, 700m);

        var earlierSale = await Sale(new DateOnly(2024, 1, 20), "60");
        await counter.CancelAsync(earlierSale, 2, "Estorno de venda fictícia.", ct);
        await db.WorkshopCounterSales.Where(row => row.Id == earlierSale)
            .ExecuteUpdateAsync(update => update.SetProperty(row => row.RefundDay, mar.AddDays(6)), ct);
        await Sale(mar.AddDays(7), "100");
        var supplier = await new WorkshopSuppliers(db, admin, audit, product).SaveAsync(null, new("Fornecedor fictício"), ct);
        await payable.SaveAsync(null, new(supplier, null, "Conta vencida", null, feb, [new(feb, 40m)]), ct);
        var payableId = await payable.SaveAsync(null, new(supplier, null, "Conta parcial", null, mar, [new(current, 80m)]), ct);
        await payable.PayAsync(payableId, 1, new(Guid.NewGuid(), 1, current, 30m, "Pix", null), ct);
        await payable.SaveAsync(null, new(supplier, null, "Conta do próximo mês", null, april, [new(april, 100m)]), ct);

        var dashboard = await Dashboard(admin).ReadAsync(ct);
        Assert.Equal(current, dashboard.Today);
        Assert.Equal(new ExtinguisherDashboardClients(2, 1, 1), dashboard.Clients);
        var money = Assert.IsType<ExtinguisherDashboardFinance>(dashboard.Finance);
        Assert.Equal(6, money.Months.Count);
        Assert.Equal(new DateOnly(2023, 10, 1), money.Months[0].Month);
        Assert.Equal((230m, 200m), (money.Months[4].Billed, money.Months[4].Received));
        Assert.Equal((300m, 160m), (money.Months[5].Billed, money.Months[5].Received));
        Assert.Equal(160m, money.Received);
        Assert.Equal(90m, money.DueToPay);
        Assert.Equal(160m / 3m, money.AverageReceipt);
        Assert.Equal(-.2m, money.Growth);
        Assert.Equal(feb, money.ComparisonEnd);
        Assert.Equal(260m, money.Result);
        Assert.Equal(260m / 340m, money.Margin);
        Assert.False(money.HasUncostedMaterial);

        var tech = await SignIn(db, "tecnico", company.Id, branch.Id);
        var restricted = await Dashboard(tech).ReadAsync(ct);
        Assert.Null(restricted.Finance);
        Assert.Equal(new ExtinguisherDashboardClients(3, 0, 1), restricted.Clients);
        var scoped = await Dashboard(await SignIn(db, "admin", company.Id, other.Id)).ReadAsync(ct);
        Assert.Equal(0, scoped.Clients!.Total);
        Assert.Equal(0m, scoped.Finance!.Received);
        Assert.Null(scoped.Finance.Growth);

        var stock = new WorkshopInventory(db, admin, audit, product);
        await stock.SaveAsync(null, new("P01", "Válvula fictícia", "Peça", "Lote A", "un.", "Oficina", null, 10, UnitCost: 5), ct);
        await stock.SaveAsync(null, new("P02", "Anel fictício", "Peça", "Lote B", "un.", "Oficina", null, 10, UnitCost: 1), ct);
        var materialSale = await counter.SaveAsync(null,
            new(Guid.NewGuid(), null, "Cliente avulso fictício", "Dinheiro", "9",
                [new("P01", null, "1", "60"), new("P02", null, "3", "10")]), ct);
        await counter.PostAsync(materialSale, 1, ct);
        await db.WorkshopCounterSales.Where(row => row.Id == materialSale)
            .ExecuteUpdateAsync(update => update.SetProperty(row => row.SaleDay, mar.AddDays(15)), ct);
        await counter.SaveAsync(null, new(Guid.NewGuid(), customer, null, "Pix", null, [new("P02", null, "4", "999")]), ct);
        var lost = await charge.SaveAsync(null,
            new(scheduledClient, "Recebimento anterior", null, "Pix", feb, feb, 40m, Operation: Guid.NewGuid()), ct);
        await charge.ReceiveAsync(lost, new(Guid.NewGuid(), 1, feb, 40m, "Pix", null), ct);
        var serviceTitle = await Charge(mar.AddDays(3), 50m);
        await db.WorkshopReceivables.Where(row => row.Id == serviceTitle)
            .ExecuteUpdateAsync(update => update.SetProperty(row => row.OrderId, waiting), ct);
        await db.Orders.Where(row => row.Id == waiting || row.Id == scheduled)
            .ExecuteUpdateAsync(update => update.SetProperty(row => row.Created, new DateTimeOffset(2024, 3, 2, 16, 0, 0, TimeSpan.Zero)), ct);
        await db.Orders.Where(row => row.Id == scheduled).ExecuteUpdateAsync(update => update.SetProperty(row => row.Step, 2), ct);
        db.ChangeTracker.Clear();

        var periodView = await Dashboard(admin).ReadAsync(mar, current, ct);
        var period = Assert.IsType<ExtinguisherPeriodView>(periodView.Period);
        Assert.Equal((mar, current, 0), (period.From, period.To, period.ScheduledAssistance));
        Assert.Equal(new ExtinguisherOrderFigures(1, 1, 0, 0), period.Orders);
        var periodMoney = Assert.IsType<ExtinguisherPeriodFinance>(period.Finance);
        Assert.Equal((241m, 30m, 211m), (periodMoney.Income, periodMoney.Expenses, periodMoney.CashResult));
        Assert.Equal((121m, 50m, 300m, 471m), (periodMoney.CounterSales, periodMoney.OrderCharges, periodMoney.OtherCharges, periodMoney.Billed));
        Assert.Equal(new[] { new ExtinguisherPaymentFigure("Pix", 160m), new ExtinguisherPaymentFigure("Dinheiro", 81m) }, periodMoney.Payments);
        Assert.Equal(new ExtinguisherCustomerRank("Cliente em espera", 160m), Assert.Single(periodMoney.Customers!));
        var retention = Assert.IsType<ExtinguisherRetention>(periodMoney.Retention);
        Assert.Equal((new DateOnly(2024, 1, 30), feb, 2, 1, .5m),
            (retention.From, retention.To, retention.PreviousCustomers, retention.ReturningCustomers, retention.Rate));
        Assert.Equal(["P01", "P02"], periodMoney.ProductsByValue!.Select(row => row.Code));
        Assert.Equal(new ExtinguisherProductRank("P02", "Anel fictício", 3m, 27m), periodMoney.ProductsByQuantity![0]);
        Assert.Equal([false, true, true, true], periodView.Setup!.Select(row => row.Done));

        var technician = await Dashboard(tech).ReadAsync(mar, current, ct);
        Assert.Equal(new ExtinguisherOrderFigures(0, 1, 0, 0), technician.Period!.Orders);
        Assert.Null(technician.Period.Finance);
        Assert.Null(technician.Setup);
        var otherPeriod = (await Dashboard(await SignIn(db, "admin", company.Id, other.Id)).ReadAsync(mar, current, ct)).Period!;
        Assert.Empty(otherPeriod.Finance!.Customers!);
        Assert.Empty(otherPeriod.Finance.ProductsByQuantity!);
        Assert.Null(otherPeriod.Finance.Retention!.Rate);
        await Assert.ThrowsAsync<InvalidData>(() => Dashboard(admin).ReadAsync(current, mar, ct));
        await Assert.ThrowsAsync<InvalidData>(() => Dashboard(admin).ReadAsync(mar, mar.AddDays(366), ct));
        await transaction.RollbackAsync(ct);

        Task<Guid> Client(string name) => customers.AddClientAsync(new(name, null, "Rua de teste", "", ""), ct);
        Task<Guid> Charge(DateOnly day, decimal amount) => charge.SaveAsync(null,
            new(customer, "Cobrança fictícia " + day, null, "Pix", day, day, amount, Operation: Guid.NewGuid()), ct);
        async Task<Guid> Sale(DateOnly day, string price)
        {
            var id = await counter.SaveAsync(null, new(Guid.NewGuid(), customer, null, "Pix", null,
                [new(null, "Serviço fictício", "1", price)]), ct);
            await counter.PostAsync(id, 1, ct);
            await db.WorkshopCounterSales.Where(row => row.Id == id)
                .ExecuteUpdateAsync(update => update.SetProperty(row => row.SaleDay, day), ct);
            db.ChangeTracker.Clear();
            return id;
        }
        ExtinguisherDashboard Dashboard(Access actor)
        {
            var log = new AccessService(db, actor);
            return new(db, actor, log, new(db, actor, log, new(db, actor, log, product), product),
                new(db, actor, log, product), new(db, actor, log, product), clock, new(db, actor, log, product),
                new(db, actor, log, new(db, actor, log, product)));
        }
        static Membership Link(Branch branch, Guid account, string role, string[] permissions) => new()
        { CompanyId = branch.CompanyId, BranchId = branch.Id, AccountId = account, Role = role, Permissions = permissions };
    }
}
