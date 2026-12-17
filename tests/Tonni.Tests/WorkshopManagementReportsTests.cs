using System.Data;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task WorkshopReportsUseConfirmedItemsAndAccrualWithReversalsAcrossMonths()
    {
        await using var db = Open("extintores");
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var product = Products.Find("extintores")!;
        var ct = CancellationToken.None;
        var matrix = await SignIn(db, "admin");
        var branch = await new CompanyService(db, matrix, new(db, matrix)).AddBranchAsync("Filial fictícia ABC e DRE", "Contagem", ct);
        var admin = await SignIn(db, "admin", matrix.CompanyId, branch);
        var audit = new AccessService(db, admin);
        var stock = new WorkshopInventory(db, admin, audit, product);
        var counter = new WorkshopCounter(db, admin, audit, product);
        var cash = new WorkshopCash(db, admin, audit, product);
        var pay = new WorkshopPayables(db, admin, audit, product);
        var receive = new WorkshopReceivables(db, admin, audit, product);
        var reports = new WorkshopManagementReports(db, admin, audit, product);
        var year = WorkshopPayables.Today.Year - 1;
        var january = new DateOnly(year, 1, 1);
        var february = january.AddMonths(1);
        var balanceDay = february.AddDays(10);
        var customer = await new CompanyService(db, admin, audit).AddClientAsync(new("Cliente fictício", null, "Rua fictícia", "", ""), ct);
        var supplier = await new WorkshopSuppliers(db, admin, audit, product).SaveAsync(null, new("Fornecedor fictício"), ct);
        var parts = new (string Code, string Name, string Price)[] { ("AA1", "Válvula Alfa", "80"), ("AA2", "Mangueira", "7"),
            ("AA3", "Suporte", "7"), ("AA4", "Pino", "4"), ("AA5", "Etiqueta", "2"), ("AA6", "Adaptador", "25") };
        foreach (var item in parts) await stock.SaveAsync(null, new(item.Code, item.Name, "Peça", "Lote " + item.Code, "un.", "Oficina", null, 20), ct);
        await Draft(null, [new(parts[0].Code, null, "1", "900")]);
        await Post(january.AddDays(9), null, parts.Take(5).Select(row => new WorkshopCounterItemInput(row.Code, null, "1", row.Price)).ToArray());
        var mixed = await Post(january.AddDays(19), "10", [new("AA6", null, "1", "25"), new(null, "Serviço fictício", "1", "25")]);
        await counter.CancelAsync(mixed, 2, "Estorno fictício.", ct);
        await db.WorkshopCounterSales.Where(row => row.Id == mixed)
            .ExecuteUpdateAsync(update => update.SetProperty(row => row.RefundDay, february.AddDays(5)), ct);
        db.ChangeTracker.Clear();

        var early = await reports.AbcAsync(january, january.AddDays(14), null, null, 1, false, ct);
        Assert.Equal((100m, 100m, 5, 1, 3, 1), (early.Net, early.PositiveNet, early.Products, early.ClassA, early.ClassB, early.ClassC));
        Assert.Equal(new[] { "A", "B", "B", "B", "C" }, early.Rows.Select(row => row.Class));
        Assert.Equal(new decimal?[] { .8m, .87m, .94m, .98m, 1m }, early.Rows.Select(row => row.Cumulative));
        var filtered = await reports.AbcAsync(january, january.AddDays(14), "valvula", "A", 1, true, ct);
        Assert.Equal((100m, 5, 1), (filtered.Net, filtered.Products, filtered.Matches));
        Assert.Equal(.8m, Assert.Single(filtered.Rows).Share);
        var monthsApart = await reports.AbcAsync(february, balanceDay, null, null, 1, false, ct);
        var refunded = Assert.Single(monthsApart.Rows);
        Assert.Equal(("AA6", 1m, 20m, -20m, WorkshopManagementReports.Unclassified),
            (refunded.Code, refunded.Returned, refunded.Refund, refunded.Net, refunded.Class));
        Assert.Null(refunded.Share);
        var mixedSlice = await reports.AbcAsync(january.AddDays(19), balanceDay, null, null, 1, false, ct);
        var matched = Assert.Single(mixedSlice.Rows);
        Assert.Equal((25m, 5m, 20m, 0m), (matched.Gross, matched.Discount, matched.Refund, matched.Net));

        var title = await receive.SaveAsync(null, new(customer, "Cobrança fictícia", null, "Pix", january, balanceDay, 120m,
            Parts: [new(balanceDay, 40m), new(balanceDay.AddDays(10), 80m)], Operation: Guid.NewGuid()), ct);
        await receive.ReceiveAsync(title, new(Guid.NewGuid(), 1, balanceDay, 40m, "Pix", null, 1), ct);
        var cancelled = await receive.SaveAsync(null, new(customer, "Cobrança cancelada", null, null, january, balanceDay, 100m,
            Operation: Guid.NewGuid()), ct);
        await receive.SetCancelledAsync(cancelled, 1, true, "Cancelamento fictício", ct);
        var expense = await pay.SaveAsync(null, new(supplier, null, "Despesa fictícia", null, january, [new(balanceDay, 30m)]), ct);
        await pay.PayAsync(expense, 1, new(Guid.NewGuid(), 1, balanceDay, 18m, "Pix", null), ct);
        await cash.SaveAsync(null, new(Guid.NewGuid(), february, WorkshopCash.EntryIn, "Entrada fictícia", null, 8m), ct);
        await cash.SaveAsync(null, new(Guid.NewGuid(), february, WorkshopCash.EntryOut, "Saída fictícia", null, 5m), ct);

        var purchasing = new WorkshopPurchasing(db, admin, audit, stock);
        var purchase = await purchasing.SaveAsync(null, new(supplier, january, null, [new("AA6", 2m)], 65m, 5m, "Pix"), ct);
        await purchasing.ReceiveAsync(purchase, new(Guid.NewGuid(), january.AddDays(2), [new("AA6", 2m)], Version: 1), ct);
        var purchaseSource = await pay.PurchaseSourceAsync(purchase, ct);
        await pay.SaveAsync(null, new(supplier, purchase, "Compra fictícia", null, purchaseSource.IssuedOn, [new(balanceDay, purchaseSource.Amount)]), ct);

        var yearReport = await reports.DreAsync(WorkshopManagementReports.Monthly, year, null, null, false, ct);
        Assert.Equal(12, yearReport.Months.Count);
        var jan = yearReport.Months[0];
        Assert.Equal((150m, 10m, 120m, 30m, 65m, 0), (jan.CounterGross, jan.CounterDiscount, jan.OtherCharges,
            jan.AccountsPayable, jan.InventoryPurchases, jan.StockIssues));
        var feb = yearReport.Months[1];
        Assert.Equal((40m, 8m, 5m, 0m, 0m), (feb.CounterRefund, feb.OtherEntries, feb.OtherExpenses, feb.OtherCharges, feb.AccountsPayable));
        Assert.Equal(193m, yearReport.Total.RecordedResult);
        var period = await reports.DreAsync(WorkshopManagementReports.Period, null, january, balanceDay, true, ct);
        Assert.Equal(yearReport.Total, period.Total);
        Assert.Empty(period.Months);
        var today = WorkshopPayables.Today;
        var stockReport = await reports.DreAsync(WorkshopManagementReports.Period, null, today, today, false, ct);
        Assert.Equal(6, stockReport.Total.StockIssues);

        var technician = await SignIn(db, "tecnico");
        await Assert.ThrowsAsync<AccessDenied>(() => new WorkshopManagementReports(db, technician, new(db, technician), product)
            .DreAsync(null, year, null, null, false, ct));
        var outside = await SignIn(db, "admin", matrix.CompanyId, matrix.BranchId);
        var scoped = new WorkshopManagementReports(db, outside, new(db, outside), product);
        var outsideSearch = await scoped.AbcAsync(january, balanceDay, "Adaptador", null, 1, false, ct);
        Assert.DoesNotContain(outsideSearch.Rows, row => row.Material == refunded.Material);
        await Assert.ThrowsAsync<InvalidData>(() => scoped.DreAsync(WorkshopManagementReports.Monthly, year, january, balanceDay, false, ct));
        await transaction.RollbackAsync(ct);

        Task<Guid> Draft(string? discount, WorkshopCounterItemInput[] items) =>
            counter.SaveAsync(null, new(Guid.NewGuid(), null, null, "Pix", discount, items), ct);
        async Task<Guid> Post(DateOnly day, string? discount, WorkshopCounterItemInput[] items)
        {
            var id = await Draft(discount, items);
            await counter.PostAsync(id, 1, ct);
            await db.WorkshopCounterSales.Where(row => row.Id == id)
                .ExecuteUpdateAsync(update => update.SetProperty(row => row.SaleDay, day), ct);
            db.ChangeTracker.Clear();
            return id;
        }
    }
}
