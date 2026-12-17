using System.Data;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task ClimateCashAccountsReconcileSettlementsAndReversalsWithinTheBranch()
    {
        var product = Products.Find("climatizacao")!;
        await using var db = Open(product.Slug);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var field = await SignIn(db, "tecnico");
        var admin = await SignIn(db, "admin", field.CompanyId, field.BranchId);
        var audit = new AccessService(db, admin);
        var billing = new ClimateBilling(db, admin, audit, product);
        var cash = new ClimateCashAccounts(db, admin, audit, product);
        var stamp = Guid.NewGuid().ToString("N")[..8];
        var today = ClimateAgenda.LocalDay(DateTimeOffset.UtcNow);
        var start = today.AddDays(-10);
        var receiptDay = today.AddDays(-4);
        var paymentDay = today.AddDays(-2);
        var customer = await new CompanyService(db, admin, audit).AddClientAsync(new("Cliente caixa " + stamp, null, "Rua fictícia", "", ""), ct);

        var input = new ClimateCashAccountInput(Guid.NewGuid(), 0, "Banco de teste " + stamp, "Bancária", start, 200m);
        var bank = await cash.SaveAsync(null, input, ct);
        Assert.Equal(bank, await cash.SaveAsync(null, input, ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => cash.SaveAsync(null, input with { OpeningBalance = 121m }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => cash.SaveAsync(null, input with { Operation = Guid.NewGuid() }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => cash.SaveAsync(null, input with { Operation = Guid.NewGuid(), Name = stamp, OpeningOn = null }, ct));
        var drawer = await cash.SaveAsync(null, new(Guid.NewGuid(), 0, "Caixa de teste " + stamp, "Caixa físico", null, 0), ct);

        var income = await AddBill(ClimateBilling.Income, 140m);
        var expense = await AddBill(ClimateBilling.Expense, 65m);
        var receipt = new ClimatePaymentInput(Guid.NewGuid(), 1, receiptDay, 100m, "Pix", null, bank);
        await Assert.ThrowsAsync<InvalidData>(() => billing.PayAsync(income, receipt with { Date = start.AddDays(-1) }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => billing.PayAsync(income, receipt with { AccountId = Guid.Empty }, ct));
        var outsideUnit = admin.Units.First(unit => unit.Administrator && unit.BranchId != admin.BranchId);
        var outside = await SignIn(db, "admin", outsideUnit.CompanyId, outsideUnit.BranchId);
        var otherCash = new ClimateCashAccounts(db, outside, new(db, outside), product);
        var foreignAccount = await otherCash.SaveAsync(null, input with { Operation = Guid.NewGuid() }, ct);
        await Assert.ThrowsAsync<InvalidData>(() => billing.PayAsync(income, receipt with { AccountId = foreignAccount }, ct));
        await Assert.ThrowsAsync<MissingRecord>(() => otherCash.StatementAsync(bank, new(null, null), true, ct));
        await Assert.ThrowsAsync<MissingRecord>(() => otherCash.SetActiveAsync(bank, 1, false, ct));
        var denied = new ClimateCashAccounts(db, field, new(db, field), product);
        await Assert.ThrowsAsync<AccessDenied>(() => denied.ListAsync(ct));
        await Assert.ThrowsAsync<AccessDenied>(() => denied.StatementAsync(bank, new(null, null), true, ct));

        Assert.Equal(receipt.Operation, await billing.PayAsync(income, receipt, ct));
        Assert.Equal(receipt.Operation, await billing.PayAsync(income, receipt, ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => billing.PayAsync(income, receipt with { AccountId = drawer }, ct));
        var payment = await billing.PayAsync(expense, new(Guid.NewGuid(), 1, paymentDay, 40m, "Pix", null, bank), ct);
        var paid = await billing.PayAsync(expense, new(Guid.NewGuid(), 2, paymentDay, 15m, "Pix", null, drawer), ct);
        var legacy = await billing.PayAsync(income, new(Guid.NewGuid(), 2, today, 20m, "Dinheiro", null), ct);

        var filtered = await cash.StatementAsync(bank, new(paymentDay, paymentDay), false, ct);
        var exported = await cash.StatementAsync(bank, new(paymentDay, paymentDay, 2), true, ct);
        var entry = Assert.Single(filtered.Rows);
        Assert.Equal(payment, entry.Id);
        Assert.Equal(expense, entry.BillId);
        Assert.Equal(-40m, entry.Amount);
        Assert.Equal(300m, filtered.Previous);
        Assert.Equal(40m, filtered.Outgoing);
        Assert.Equal(260m, filtered.Closing);
        Assert.Equal(entry, Assert.Single(exported.Rows));
        Assert.Equal(filtered.Closing, exported.Closing);
        Assert.Equal(0m, (await cash.StatementAsync(bank, new(null, start.AddDays(-1)), false, ct)).Closing);
        Assert.Equal(200m, (await cash.StatementAsync(bank, new(start, receiptDay), false, ct)).OpeningInPeriod);
        Assert.Equal(-15m, (await cash.StatementAsync(drawer, new(null, null), false, ct)).Closing);
        Assert.Contains((await cash.StatementAsync(Guid.Empty, new(today, today), true, ct)).Rows, row => row.Id == legacy);
        Assert.Equal(ClimateCashAccounts.Unassigned, (await billing.GetAsync(income, ct)).Payments.Single(row => row.Id == legacy).Account);

        await Assert.ThrowsAsync<InvalidData>(() => cash.SaveAsync(bank, input with { Version = 1, OpeningBalance = 250m }, ct));
        await cash.SaveAsync(bank, input with { Version = 1, Name = "Banco editado " + stamp }, ct);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => cash.SetActiveAsync(bank, 1, false, ct));
        await cash.SetActiveAsync(bank, 2, false, ct);
        Assert.DoesNotContain((await billing.GetAsync(income, ct)).Accounts!, row => row.Id == bank);
        await Assert.ThrowsAsync<InvalidData>(() => billing.PayAsync(income,
            receipt with { Operation = Guid.NewGuid(), Version = 3, Amount = 5m }, ct));

        var reverse = Guid.NewGuid();
        Assert.Equal(reverse, await billing.ReverseAsync(expense, payment, reverse, 3, "Estorno de teste", ct));
        Assert.Equal(reverse, await billing.ReverseAsync(expense, payment, reverse, 3, "Estorno de teste", ct));
        var last = await cash.StatementAsync(bank, new(today, today), false, ct);
        Assert.False(last.Account.Active);
        Assert.Equal(260m, last.Previous);
        Assert.Equal(40m, last.Incoming);
        Assert.Equal(300m, last.Closing);
        var returned = Assert.Single(last.Rows);
        Assert.Equal(payment, returned.ReversesId);
        Assert.Equal(40m, returned.Amount);
        var expenseDetail = await billing.GetAsync(expense, ct);
        Assert.Equal(15m, expenseDetail.Bill.Settled);
        Assert.Equal(drawer, expenseDetail.Payments.Single(row => row.Id == paid).AccountId);
        Assert.Equal(bank, expenseDetail.Payments.Single(row => row.Id == reverse).AccountId);
        await cash.SetActiveAsync(bank, 3, true, ct);
        var listing = (await cash.ListAsync(ct)).Rows;
        Assert.Equal(300m, listing.Single(row => row.Id == bank).Balance);
        Assert.Equal(-15m, listing.Single(row => row.Id == drawer).Balance);
        Assert.True(await db.Audit.AnyAsync(row => row.EntityId == bank && row.ActorId == admin.User.Id
            && row.Action == "clima.caixa_extrato_exportar", ct));
        await transaction.RollbackAsync(ct);

        Task<Guid> AddBill(string kind, decimal amount) =>
            billing.SaveAsync(null, new(Guid.NewGuid(), customer, null, null, kind, "Lançamento fictício " + stamp, start.AddDays(-2), amount), ct);
    }
}
