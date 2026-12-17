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
    public async Task WaterDashboardMakesSixMonthComparisonWithReversalsAndWithoutCountingCreditSalesTwice()
    {
        var product = Products.Find("agua-e-gas")!;
        await using var db = Open(product.Slug);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var original = await SignIn(db, "admin");
        var branch = await new CompanyService(db, original, new(db, original))
            .AddBranchAsync("Indicadores fictícios " + Guid.NewGuid().ToString("N")[..8], "Contagem", ct);
        var admin = await SignIn(db, "admin", original.CompanyId, branch);
        var audit = new AccessService(db, admin);
        var company = new CompanyService(db, admin, audit);
        var inventory = new WaterInventory(db, admin, audit, product);
        var counter = new WaterCounterSales(db, admin, audit, inventory, new(db, admin, audit, inventory));
        var receipts = new WorkshopReceivables(db, admin, audit, product);
        var payables = new WorkshopPayables(db, admin, audit, product);
        var cash = new WorkshopCash(db, admin, audit, product);
        var today = WorkshopPayables.Today;
        var first = WorkshopCash.MonthOf(today);
        var previous = first.AddMonths(-1);
        var len = DateTime.DaysInMonth(previous.Year, previous.Month);
        var priorCutoff = previous.AddDays(Math.Min(len, today.Day) - 1);
        var stock = await new CatalogService(db, admin, audit, product).CreateAsync(new("AG-" + Guid.NewGuid().ToString("N")[..8],
            "Galão de teste", null, 20, 18), ct);
        var client = await company.AddClientAsync(new("Cliente fictício", null, "Rua de teste, 10", "", ""), ct);
        var vendor = await new WaterPurchasing(db, admin, audit, inventory).SaveSupplierAsync(null, new("Fornecedor fictício", null), ct);

        var before = await Charge(priorCutoff, 40m);
        await receipts.ReceiveAsync(before, new(Guid.NewGuid(), 1, priorCutoff, 40m, "Pix", null), ct);
        if (priorCutoff.Day < len)
        {
            var late = await Charge(priorCutoff.AddDays(1), 100m);
            await receipts.ReceiveAsync(late, new(Guid.NewGuid(), 1, priorCutoff.AddDays(1), 100m, "Pix", null), ct);
        }
        var current = await Charge(today, 120m);
        await receipts.ReceiveAsync(current, new(Guid.NewGuid(), 1, today, 60m, "Pix", null), ct);
        var reversed = await receipts.ReceiveAsync(current, new(Guid.NewGuid(), 2, today, 20m, "Pix", null), ct);
        await receipts.ReverseAsync(current, reversed.Id, new(Guid.NewGuid(), 3, "Reversão fictícia"), ct);
        var cancelled = await Charge(today, 75m);
        await receipts.SetCancelledAsync(cancelled, 1, true, "Cancelamento fictício", ct);
        await Sale(1, false);
        var returned = await Sale(2, false);
        await counter.CancelAsync(returned, 1, "Estorno fictício", ct);
        var credit = await Sale(2, true);
        var title = (await counter.GetAsync(credit, ct)).ReceivableId!.Value;
        await receipts.ReceiveAsync(title, new(Guid.NewGuid(), 1, today, 10m, "Pix", null), ct);

        var invoice = await payables.SaveAsync(null, new(vendor, null, "Pagamento de teste", null, today,
            [new(today, 80m)], Operation: Guid.NewGuid()), ct);
        await payables.PayAsync(invoice, 1, new(Guid.NewGuid(), 1, today, 25m, "Pix", null), ct);
        await payables.SaveAsync(null, new(vendor, null, "Despesa futura", null, today,
            [new(today.AddMonths(1), 10m)], Operation: Guid.NewGuid()), ct);
        await cash.SaveAsync(null, new(Guid.NewGuid(), today, WorkshopCash.EntryOut, "Despesa avulsa fictícia", null, 12m), ct);

        var clock = new ReconciliationTestClock(new DateTimeOffset(today.ToDateTime(new TimeOnly(15, 0)), TimeSpan.Zero));
        var work = new WorkService(db, admin, audit, product);
        var dashboard = new WaterDashboard(db, admin, audit, product, clock, new(db, admin, audit, product, work), company, cash, payables,
            new(db, admin, audit, product));
        var view = await dashboard.ReadAsync(ct);
        var finance = Assert.IsType<WaterDashboardFinance>(view.Finance);
        Assert.Equal(today, view.Today);
        Assert.Equal(first.AddMonths(-5), finance.Months[0].Month);
        Assert.Equal(6, finance.Months.Count);
        Assert.Equal((156m, 88m), (finance.Months[^1].Billed, finance.Months[^1].Received));
        var priorTotal = (priorCutoff.Day < len ? 140m : 40m);
        Assert.Equal((priorTotal, priorTotal), (finance.Months[^2].Billed, finance.Months[^2].Received));
        Assert.Equal((88m, 65m, 51m), (finance.Received, finance.Payable, finance.CashResult));
        Assert.Equal(51m / 144m, finance.CashMargin);
        Assert.Equal(88m / 5m, finance.AverageReceipt);
        Assert.Equal(1.2m, finance.Growth);
        Assert.Equal(priorCutoff, finance.PreviousCutoff);
        Assert.True(await db.Audit.AnyAsync(row => row.BranchId == branch && row.Action == "agua.painel_consultar", ct));
        await transaction.RollbackAsync(ct);

        Task<Guid> Charge(DateOnly day, decimal amount) => receipts.SaveAsync(null, new(client, "Cobrança fictícia", null, "Pix", day,
            day, amount, Operation: Guid.NewGuid()), ct);

        async Task<Guid> Sale(int amount, bool onCredit)
        {
            var input = new WaterCounterInput(Guid.NewGuid(), stock, onCredit ? client : null, amount, "18",
                onCredit ? WaterCounterSales.Credit : "Pix", onCredit ? today.AddDays(4) : null);
            var quote = await counter.PreviewAsync(input, ct);
            return await counter.ConfirmAsync(input with { Confirmation = quote.Signature }, ct);
        }
    }

    [Fact]
    public async Task WaterDashboardCountsEachWaitingCustomerOnceAndAppliesBranchAndAssignmentScope()
    {
        var product = Products.Find("agua-e-gas")!;
        await using var db = Open(product.Slug);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var technician = await SignIn(db, "tecnico");
        var admin = await SignIn(db, "admin", technician.CompanyId, technician.BranchId);
        var audit = new AccessService(db, admin);
        var company = new CompanyService(db, admin, audit);
        var work = new WorkService(db, admin, audit, product);
        var agenda = new WaterOrderAgenda(db, admin, audit, product, work);
        var before = (await Dashboard(admin).ReadAsync(ct)).Customers!;
        var today = WorkshopPayables.Today;
        var tag = Guid.NewGuid().ToString("N")[..8];
        var waiting = await Client("Em espera");
        var another = await Client("Aguardando");
        var delayed = await Client("Aprovacao");
        var delivered = await Client("Entregue");
        var inactive = await Client("Inativo");
        await company.SetClientActiveAsync(inactive, false, 1, ct);

        var assigned = await work.CreateAsync(new("Pedido técnico " + tag, waiting, technician.User.Id, today), ct);
        await work.CreateAsync(new("Outro pedido " + tag, waiting, null, today), ct);
        await work.CreateAsync(new("Pedido sem atribuição " + tag, another, null, today), ct);
        var held = await work.CreateAsync(new("Pedido com aprovação " + tag, delayed, null, today), ct);
        var confirmed = await work.CreateAsync(new("Pedido entregue " + tag, delivered, null, today), ct);
        db.WorkEvents.AddRange(Delivery(held, held: true), Delivery(confirmed, held: false));
        await db.SaveChangesAsync(ct);

        var panel = (await Dashboard(admin).ReadAsync(ct)).Customers!;
        Assert.Equal((1, 3, 1, 5), (panel.Active - before.Active, panel.Waiting - before.Waiting,
            panel.Inactive - before.Inactive, panel.Total - before.Total));
        var filter = new WaterAgendaFilter(tag, null, null, null, false, AwaitingDelivery: true);
        var pending = await agenda.ReadAsync(filter, ct);
        Assert.Equal(4, pending.Total);
        Assert.Contains(pending.Rows, row => row.Id == held);
        Assert.DoesNotContain(pending.Rows, row => row.Id == confirmed);

        var membership = await db.Memberships.SingleAsync(row => row.CompanyId == admin.CompanyId && row.BranchId == admin.BranchId
            && row.AccountId == technician.User.Id, ct);
        membership.Permissions = [Permission.Clients, Permission.Operations, Permission.Reports];
        membership.Version++;
        await db.SaveChangesAsync(ct);
        technician = await SignIn(db, "tecnico", admin.CompanyId, admin.BranchId);
        var restricted = await Dashboard(technician).ReadAsync(ct);
        Assert.Null(restricted.Finance);
        Assert.NotNull(restricted.Customers);
        var techAudit = new AccessService(db, technician);
        var scopedAgenda = new WaterOrderAgenda(db, technician, techAudit, product, new(db, technician, techAudit, product));
        Assert.Equal(assigned, Assert.Single((await scopedAgenda.ReadAsync(filter, ct)).Rows).Id);

        var alternate = admin.Units.First(unit => unit.CompanyId == admin.CompanyId && unit.BranchId != admin.BranchId);
        var other = await SignIn(db, "admin", alternate.CompanyId, alternate.BranchId);
        var otherAudit = new AccessService(db, other);
        var otherAgenda = new WaterOrderAgenda(db, other, otherAudit, product, new(db, other, otherAudit, product));
        Assert.Empty((await otherAgenda.ReadAsync(filter, ct)).Rows);
        await transaction.RollbackAsync(ct);

        Task<Guid> Client(string label) => company.AddClientAsync(new(label + " " + tag, null, "Rua de teste, 22", "", ""), ct);

        WorkEvent Delivery(Guid order, bool held) => new()
        {
            CompanyId = admin.CompanyId, BranchId = admin.BranchId, OrderId = order, ActorId = admin.User.Id,
            OperationId = Guid.NewGuid(), ResultVersion = 2, Stage = "entregas", Held = held, Created = DateTimeOffset.UtcNow
        };

        WaterDashboard Dashboard(Access scoped)
        {
            var logger = new AccessService(db, scoped);
            return new(db, scoped, logger, product, TimeProvider.System, new(db, scoped, logger, product, new(db, scoped, logger, product)),
                new(db, scoped, logger), new(db, scoped, logger, product), new(db, scoped, logger, product),
                new(db, scoped, logger, product));
        }
    }
}
