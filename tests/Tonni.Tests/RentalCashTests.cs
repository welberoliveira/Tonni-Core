using System.Data;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task RentalCashReconcilesPaidAndOpenAmountsAndProtectsMonthlyClosings()
    {
        var product = Products.Find("locacao")!;
        await using var db = Open(product.Slug);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var matrix = await SignIn(db, "admin");
        var branch = await new CompanyService(db, matrix, new(db, matrix)).AddBranchAsync("Filial fictícia de caixa", "Contagem", ct);
        var allowed = await SignIn(db, "admin", matrix.CompanyId, branch);
        var audit = new AccessService(db, allowed);
        var company = new CompanyService(db, allowed, audit);
        var suppliers = new WorkshopSuppliers(db, allowed, audit, product);
        var cash = new WorkshopCash(db, allowed, audit, product);
        var payables = new WorkshopPayables(db, allowed, audit, product);
        var receivables = new WorkshopReceivables(db, allowed, audit, product);
        var today = WorkshopPayables.Today;
        var vendor = await suppliers.SaveAsync(null, new("Fornecedor fictício", Category: "Manutenção"), ct);
        var client = await company.AddClientAsync(new("Cliente fictício do caixa", null, "Av. de Teste", "Equipe fictícia", ""), ct);

        var expense = new WorkshopCashInput(Guid.NewGuid(), today, WorkshopCash.EntryOut, "Manutenção paga à vista", "NF fictícia", 25m,
            Category: "Manutenção do acervo", SupplierId: vendor);
        var preview = await cash.PreviewEntryAsync(null, expense, ct);
        Assert.Equal(-25m, preview.Amount);
        Assert.Equal("Fornecedor fictício", preview.Supplier);
        Assert.Empty((await cash.ReportAsync(today, today, null, null, false, ct)).Lines);
        Assert.Equal(expense.Operation, await cash.SaveAsync(null, expense, ct));
        Assert.Equal(expense.Operation, await cash.SaveAsync(null, expense, ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => cash.SaveAsync(null, expense with { Amount = 26m }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => cash.PreviewEntryAsync(null, expense with { Category = WorkshopCash.RentalIncome }, ct));

        var incoming = await receivables.SaveAsync(null, new(client, "Locação fictícia", "FI-1", "Pix", today, today.AddDays(40), 120m,
            Operation: Guid.NewGuid()), ct);
        var outgoingData = new PayableInput(vendor, null, "Despesa faturada", "FI-2", today, [new(today.AddDays(25), 125m)], Operation: Guid.NewGuid());
        var outgoing = await payables.SaveAsync(null, outgoingData, ct);
        Assert.Equal(outgoing, await payables.SaveAsync(null, outgoingData, ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => payables.SaveAsync(null, outgoingData with { Description = "Conta diferente" }, ct));
        var accruals = await cash.RentalOverviewAsync(today, today, ct);
        Assert.Equal(120m, accruals.Revenue);
        Assert.Equal(150m, accruals.Expenses);
        Assert.Equal(-30m, accruals.Result);
        Assert.Equal(125m, accruals.Forecast.Single(row => row.Window == "Hoje até 30 dias").Payables);
        Assert.Equal(120m, accruals.Forecast.Single(row => row.Window == "31 a 60 dias").Receivables);
        Assert.NotNull(accruals.Day);

        var received = await receivables.ReceiveAsync(incoming, new(Guid.NewGuid(), 1, today, 60m, "Pix", null), ct);
        var paid = await payables.PayAsync(outgoing, 1, new(Guid.NewGuid(), 1, today, 45m, "Pix", null), ct);
        var paidReport = await cash.ReportAsync(today, today, null, null, false, ct);
        Assert.Equal(60m, paidReport.Incoming);
        Assert.Equal(70m, paidReport.Outgoing);
        Assert.Equal(-10m, paidReport.Closing);
        Assert.Equal(3, paidReport.Lines.Count);
        Assert.Equal(-45m, Assert.Single((await cash.ReportAsync(today, today, WorkshopCash.Payment, "faturada", true, ct,
            "Conta a pagar")).Lines).Amount);
        Assert.Equal(80m, (await cash.RentalOverviewAsync(today, today, ct)).Forecast.Single(row => row.Window == "Hoje até 30 dias").Payables);
        await receivables.ReverseAsync(incoming, received.Id, new(Guid.NewGuid(), 2, "Recebimento fictício"), ct);
        await payables.ReverseAsync(outgoing, paid.Id, new(Guid.NewGuid(), 2, "Pagamento fictício"), ct);
        var reversed = await cash.ReportAsync(today, today, null, null, false, ct);
        Assert.Equal(-25m, reversed.Closing);
        Assert.Equal(5, reversed.Lines.Count);
        Assert.Equal(-30m, (await cash.RentalOverviewAsync(today, today, ct)).Result);
        var filters = await cash.ReportAsync(today, today, WorkshopCash.EntryOut, "fornecedor", false, ct, "Manutenção do acervo");
        Assert.Equal(expense.Operation, Assert.Single(filters.Lines).Id);
        Assert.Equal(25m, filters.Outgoing);

        var previousMonth = WorkshopCash.ThisMonth.AddMonths(-1);
        var previousDay = WorkshopCash.ThisMonth.AddDays(-1);
        await receivables.SaveAsync(null, new(client, "Locação vencida fictícia", "FI-3", null,
            today.AddDays(-12), today.AddDays(-1), 20m, Operation: Guid.NewGuid()), ct);
        Assert.Equal(20m, (await receivables.AgingAsync("vencida", null, null, null, ct)).Sum(row => row.Balance));
        var closing = await cash.PreviewAsync(previousMonth, ct);
        var priorExpense = expense with { Operation = Guid.NewGuid(), Day = previousDay, Amount = 15 };
        await cash.SaveAsync(null, priorExpense, ct);
        var closeOperation = Guid.NewGuid();
        await Assert.ThrowsAsync<ConcurrentEdit>(() => cash.CloseAsync(previousMonth, closeOperation, closing.Fingerprint, ct));
        closing = await cash.PreviewAsync(previousMonth, ct);
        await cash.CloseAsync(previousMonth, closeOperation, closing.Fingerprint, ct);
        Assert.Equal(closeOperation, await cash.CloseAsync(previousMonth, closeOperation, closing.Fingerprint, ct));
        Assert.Equal(-15m, (await cash.ClosingAsync(closeOperation, false, ct)).Report.Closing);
        await Assert.ThrowsAsync<InvalidData>(() => cash.PreviewEntryAsync(priorExpense.Operation, priorExpense with { Version = 1 }, ct));
        await cash.ReopenAsync(closeOperation, "Revisão fictícia", ct);
        await cash.CancelAsync(priorExpense.Operation, 1, true, "Fora do período de teste", ct);
        Assert.Equal(-15m, (await cash.ClosingAsync(closeOperation, false, ct)).Report.Closing);
        Assert.Equal(0m, (await cash.ReportAsync(previousDay, previousDay, null, null, false, ct)).Closing);

        var outside = await SignIn(db, "admin", matrix.CompanyId, matrix.BranchId);
        var outsideCash = new WorkshopCash(db, outside, new(db, outside), product);
        await Assert.ThrowsAsync<MissingRecord>(() => outsideCash.EntryAsync(expense.Operation, ct));
        await Assert.ThrowsAsync<InvalidData>(() => outsideCash.PreviewEntryAsync(null, expense with { Operation = Guid.NewGuid() }, ct));
    }
}
