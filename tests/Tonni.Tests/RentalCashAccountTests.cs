using System.Data;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task RentalCashAccountsPartitionOpeningAndSettlementsAndKeepReversalsInTheOriginalAccount()
    {
        var product = Products.Find("locacao")!;
        await using var db = Open(product.Slug);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var matrix = await SignIn(db, "admin");
        var newBranch = await new CompanyService(db, matrix, new(db, matrix)).AddBranchAsync("Filial fictícia de contas", "Contagem", ct);
        var actor = await SignIn(db, "admin", matrix.CompanyId, newBranch);
        var audit = new AccessService(db, actor);
        var accounts = new RentalCashAccounts(db, actor, audit, product);
        var journal = new WorkshopCash(db, actor, audit, product);
        var receivables = new WorkshopReceivables(db, actor, audit, product);
        var payables = new WorkshopPayables(db, actor, audit, product);
        var today = WorkshopPayables.Today;
        var previous = WorkshopCash.ThisMonth.AddDays(-1);

        var request = new RentalCashAccountInput("Banco fictício", "Bancária", Operation: Guid.NewGuid());
        var bank = await accounts.SaveAsync(null, request, ct);
        Assert.Equal(bank, await accounts.SaveAsync(null, request, ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => accounts.SaveAsync(null, request with { Name = "Outra conta" }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => accounts.SaveAsync(null, request with { Operation = Guid.NewGuid() }, ct));
        var till = await accounts.SaveAsync(null, new("Caixa fictício", "Caixa físico"), ct);
        var opening = Entry(previous, 100m, bank, "Depósito anterior");
        Assert.Equal("Banco fictício", (await journal.PreviewEntryAsync(null, opening, ct)).CashAccount);
        await journal.SaveAsync(null, opening, ct);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => journal.SaveAsync(null, opening with { CashAccountId = till }, ct));
        await journal.SaveAsync(null, Entry(today, 20m, null, "Movimento no caixa principal"), ct);
        Assert.Equal(20m, (await Report(Guid.Empty)).Closing);

        var client = await new CompanyService(db, actor, audit).AddClientAsync(new("Cliente fictício de caixa", null, "Rua fictícia", "", ""), ct);
        var vendor = await new WorkshopSuppliers(db, actor, audit, product).SaveAsync(null, new("Fornecedor fictício de caixa"), ct);
        var dueIn = await receivables.SaveAsync(null, new(client, "Receita fictícia", null, null, today, today, 70m, Operation: Guid.NewGuid()), ct);
        var dueOut = await payables.SaveAsync(null, new(vendor, null, "Despesa fictícia", null, today, [new(today, 50m)], Operation: Guid.NewGuid()), ct);
        var incoming = new ReceivablePaymentInput(Guid.NewGuid(), 1, today, 45m, "Dinheiro", null, CashAccountId: till);
        Assert.Equal("Caixa fictício", (await receivables.PreviewPaymentAsync(dueIn, incoming, ct)).CashAccount);
        Assert.False((await receivables.ReceiveAsync(dueIn, incoming, ct)).Repeated);
        Assert.True((await receivables.ReceiveAsync(dueIn, incoming, ct)).Repeated);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => receivables.ReceiveAsync(dueIn, incoming with { CashAccountId = bank }, ct));
        var outgoing = new PayablePaymentInput(Guid.NewGuid(), 1, today, 30m, "Pix", null, bank);
        await payables.PayAsync(dueOut, 1, outgoing, ct);
        Assert.True((await payables.PayAsync(dueOut, 1, outgoing, ct)).Repeated);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => payables.PayAsync(dueOut, 1, outgoing with { CashAccountId = till }, ct));

        Assert.Equal((100m, 0m, 30m, 70m), Totals(await Report(bank)));
        Assert.Equal((0m, 45m, 0m, 45m), Totals(await Report(till)));
        Assert.Equal((100m, 65m, 30m, 135m), Totals(await Report(null)));
        var summary = await accounts.ListAsync(ct);
        Assert.Equal(135m, summary.Sum(row => row.Balance));
        Assert.Equal("Caixa fictício", Assert.Single((await receivables.GetAsync(dueIn, ct)).Payments).CashAccount);
        Assert.Equal("Banco fictício", Assert.Single((await payables.GetAsync(dueOut, ct)).Payments).CashAccount);

        var first = await accounts.ReadAsync(till, ct);
        await accounts.SetActiveAsync(till, first.Version, false, ct);
        Assert.Equal(45m, (await accounts.ReadAsync(till, ct)).Balance);
        Assert.DoesNotContain(await accounts.OptionsAsync(false, ct), row => row.Id == till);
        await Assert.ThrowsAsync<InvalidData>(() => receivables.ReceiveAsync(dueIn,
            incoming with { Operation = Guid.NewGuid(), Amount = 10m, Version = 2 }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => journal.SaveAsync(null, Entry(today, 7m, till, "Lançamento em conta arquivada"), ct));
        await receivables.ReverseAsync(dueIn, incoming.Operation, new(Guid.NewGuid(), 2, "Estorno fictício"), ct);
        await payables.ReverseAsync(dueOut, outgoing.Operation, new(Guid.NewGuid(), 2, "Estorno fictício"), ct);
        var bankReport = await Report(bank);
        Assert.Equal((100m, 30m, 30m, 100m), Totals(bankReport));
        Assert.All(bankReport.Lines, row => Assert.Equal(bank, row.CashAccountId));
        Assert.Equal((0m, 45m, 45m, 0m), Totals(await Report(till)));
        await accounts.SetActiveAsync(till, (await accounts.ReadAsync(till, ct)).Version, true, ct);
        Assert.Contains(await accounts.OptionsAsync(false, ct), row => row.Id == till && row.Active);

        var month = WorkshopCash.MonthOf(previous);
        var preview = await journal.PreviewAsync(month, ct);
        var closed = await journal.CloseAsync(month, Guid.NewGuid(), preview.Fingerprint, ct);
        await accounts.SaveAsync(bank, new("Banco fictício renomeado", "Bancária", 1), ct);
        Assert.Equal("Banco fictício", Assert.Single((await journal.ClosingAsync(closed, false, ct)).Report.Lines).CashAccount);
        Assert.Equal("Banco fictício renomeado", (await Report(bank)).CashAccount);

        var outside = await SignIn(db, "admin", matrix.CompanyId, matrix.BranchId);
        var outsideAudit = new AccessService(db, outside);
        await Assert.ThrowsAsync<MissingRecord>(() => new RentalCashAccounts(db, outside, outsideAudit, product).ReadAsync(bank, ct));
        await Assert.ThrowsAsync<MissingRecord>(() => new WorkshopCash(db, outside, outsideAudit, product)
            .ReportAsync(today, today, null, null, false, ct, cashAccount: bank));

        Task<WorkshopCashReport> Report(Guid? account) => journal.ReportAsync(today, today, null, null, false, ct, cashAccount: account);
        static (decimal, decimal, decimal, decimal) Totals(WorkshopCashReport row) => (row.Opening, row.Incoming, row.Outgoing, row.Closing);
        static WorkshopCashInput Entry(DateOnly day, decimal amount, Guid? account, string description) =>
            new(Guid.NewGuid(), day, WorkshopCash.EntryIn, description, null, amount, CashAccountId: account);
    }
}
