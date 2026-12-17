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
    public async Task PestExpensesFilterAndSettleInstallmentsWithoutDuplicatingTheFinancialReport()
    {
        var product = Products.Find("dedetizacao")!;
        await using var db = Open(product.Slug);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var access = await SignIn(db, "admin");
        var audit = new AccessService(db, access);
        using var storage = new S3ObjectStore("http://127.0.0.1:1", "teste", "teste", "teste");
        var verification = new FileVerification(null, 0, false);
        var expenses = new PestExpenses(db, access, audit, product, storage, verification);
        var work = new WorkService(db, access, audit, product);
        var reports = new PestReports(db, access, audit, product, new(db, access, audit, product, new(db, access, audit, product, work), work));
        var today = WorkshopPayables.Today;
        var first = today.AddDays(-1);
        var second = today.AddDays(5);
        var tag = "Despesa fictícia " + Guid.NewGuid().ToString("N")[..10];
        var input = new PestExpenseInput(Guid.NewGuid(), "Conta a pagar", "Fornecedor fictício", tag, "Teste de parcelas",
            today.AddDays(-5), first, 150m, null, null, Parts: [new(first, 50m), new(second, 40m), new(second.AddMonths(1), 60m)]);
        await Assert.ThrowsAsync<InvalidData>(() => expenses.SaveAsync(null, input with { Amount = 151m }, null, ct));
        await Assert.ThrowsAsync<InvalidData>(() => expenses.SaveAsync(null, input with { DueOn = second }, null, ct));
        var id = await expenses.SaveAsync(null, input, null, ct);
        Assert.Equal(id, await expenses.SaveAsync(null, input, null, ct));
        var initial = await expenses.DetailAsync(id, ct);
        Assert.Equal(new[] { 50m, 40m, 60m }, initial.Parts.Select(part => part.Amount));
        Assert.Equal(WorkshopPayables.Overdue, initial.Row.Status);
        var filter = new PestExpenseFilter(tag, null, null, second, second, null, null);
        var filtered = await expenses.ListAsync(filter, 1, true, ct);
        Assert.Equal((40m, 0m, 40m), (filtered.Amount, filtered.Paid, filtered.Balance));
        Assert.Equal(2, Assert.Single(filtered.Rows).PartNumber);

        var edited = input with { Version = initial.Row.Version, Parts = [new(first, 50m), new(second, 100m)] };
        await expenses.SaveAsync(id, edited, null, ct);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => expenses.SaveAsync(id, edited, null, ct));
        var current = await expenses.DetailAsync(id, ct);
        Assert.Equal(new[] { 50m, 100m }, current.Parts.Select(part => part.Amount));
        var pay = new PayablePaymentInput(Guid.NewGuid(), current.Row.Version, today, 20m, "Pix", "Pagamento fictício");
        await Assert.ThrowsAsync<InvalidData>(() => expenses.PayAsync(id, pay, ct));
        await Assert.ThrowsAsync<InvalidData>(() => expenses.PayAsync(id, pay with { Amount = 100.01m }, ct, 2));
        var payment = await expenses.PayAsync(id, pay, ct, 2);
        Assert.Equal(payment, await expenses.PayAsync(id, pay, ct, 2));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => expenses.PayAsync(id, pay, ct, 1));
        current = await expenses.DetailAsync(id, ct);
        await expenses.PayAsync(id, pay with { Operation = Guid.NewGuid(), Version = current.Row.Version, Amount = 50m }, ct, 1);
        current = await expenses.DetailAsync(id, ct);
        Assert.Equal(WorkshopPayables.Partial, current.Row.Status);
        Assert.Equal(new[] { 0m, 80m }, current.Parts.Select(part => part.Balance));
        var report = await reports.ReadAsync(new(PestReports.Financial, input.IssuedOn, today, null, null, null, null, null), 1, true, ct);
        var expense = Assert.Single(report.Rows, row => row.Id == id);
        Assert.Equal((150m, 70m, 80m), (expense.Amount!.Value, expense.Paid!.Value, expense.Balance!.Value));
        Assert.Equal(WorkshopPayables.Partial, expense.Status);

        var reversal = new PayableReversalInput(Guid.NewGuid(), current.Row.Version, "Conferência fictícia");
        var reversed = await expenses.ReverseAsync(id, payment, reversal, ct);
        Assert.Equal(reversed, await expenses.ReverseAsync(id, payment, reversal, ct));
        current = await expenses.DetailAsync(id, ct);
        Assert.Equal(new[] { 0m, 100m }, current.Parts.Select(part => part.Balance));
        Assert.Equal(2, current.Payments.Single(row => row.Id == reversed).Number);
        Assert.False(current.CanEdit);
        await Assert.ThrowsAsync<InvalidData>(() => expenses.SetCancelledAsync(id, true, current.Row.Version, "Ainda tem pagamento", ct));
        var afterReversal = await expenses.ListAsync(filter with { Status = WorkshopPayables.Open }, 1, false, ct);
        Assert.Equal((100m, 0m, 100m), (afterReversal.Amount, afterReversal.Paid, afterReversal.Balance));

        var other = access.Units.First(unit => unit.CompanyId == access.CompanyId && unit.BranchId != access.BranchId && unit.Active);
        var outside = await SignIn(db, "admin", other.CompanyId, other.BranchId);
        var restricted = new PestExpenses(db, outside, new(db, outside), product, storage, verification);
        Assert.Empty((await restricted.ListAsync(filter, 1, true, ct)).Rows);
        await Assert.ThrowsAsync<MissingRecord>(() => restricted.PayAsync(id, pay, ct, 2));
        await transaction.RollbackAsync(ct);
    }
}
