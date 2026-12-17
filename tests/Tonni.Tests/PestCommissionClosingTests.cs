using System.Data;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Infrastructure;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task PestCommissionClosingPreservesReceivableDependenciesAndSettlementHistory()
    {
        var product = Products.Find("dedetizacao")!;
        await using var db = Open(product.Slug);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var actor = await SignIn(db, "admin");
        var audit = new AccessService(db, actor);
        var keys = new EphemeralDataProtectionProvider();
        using var storage = new S3ObjectStore("http://127.0.0.1:1", "teste", "teste", "teste");
        var scanner = new FileVerification(null, 0, false);
        var expenses = new PestExpenses(db, actor, audit, product, storage, scanner);
        var service = new PestCommissionClosings(db, actor, audit, expenses, keys);
        var receipts = new WorkshopReceivables(db, actor, audit, product);
        var today = WorkshopPayables.Today;
        var issued = today.AddDays(-3);
        var month = new DateOnly(today.Year, today.Month, 1);
        var teamMember = Assert.Single(await expenses.CommissionTeamAsync(null, null, ct), row => row.Id == actor.Account!.Id);
        var linked = await expenses.SaveAsync(null,
            new(Guid.NewGuid(), PestExpenses.Commission, null, "Comissão de vínculo fictício", null, issued, today, 12m, null, null,
                CommissionPersonId: teamMember.Id, CommissionCategory: PestExpenses.Daily, CommissionMonth: month), null, ct);
        var linkedDetail = await expenses.DetailAsync(linked, ct);
        Assert.Equal(teamMember.Id, linkedDetail.Commission!.PersonId);
        Assert.Equal(teamMember.Name, linkedDetail.Row.Payee);
        var filter = new PestCommissionFilter(month.ToString("yyyy-MM"), null, null);
        var payee = "Favorecido fictício " + Guid.NewGuid().ToString("N")[..8];
        var person = "nome:" + payee.ToUpperInvariant();
        filter = filter with { Person = person };
        var client = await new CompanyService(db, actor, audit).AddClientAsync(new("Cliente " + payee, null, "Rua fictícia", "", ""), ct);
        var order = await new WorkService(db, actor, audit, product).CreateAsync(new("Ordem " + payee, client, null, today), ct);
        var receipt = new WorkshopReceivable { CompanyId = actor.CompanyId, BranchId = actor.BranchId, ClientUnitId = client,
            OrderId = order, ClientName = "Cliente fictício", Description = "Venda fictícia", IssuedOn = issued, DueOn = today, Amount = 200m };
        db.WorkshopReceivables.Add(receipt);
        db.WorkshopReceivableParts.Add(new() { CompanyId = actor.CompanyId, BranchId = actor.BranchId, ReceivableId = receipt.Id, Number = 1, DueOn = today, Amount = 200m });
        await db.SaveChangesAsync(ct);
        var execution = await New(PestExpenses.Execution, 90m, order, null, [new(today, 40m), new(today.AddDays(7), 50m)]);
        var daily = await New(PestExpenses.Daily, 30m, order);
        var sale = await New(PestExpenses.Sale, 60m, order, receipt.Id);

        var summary = await service.DashboardAsync(filter, false, ct);
        var totals = Assert.Single(summary.People);
        Assert.Equal((90m, 30m, 60m), (totals.Execution, totals.Daily, totals.Sales));
        Assert.Equal((0m, 0m, 120m, 60m), Amounts(totals.Amounts));
        Assert.Equal(sale, Assert.Single(summary.Waiting).Id);
        var preview = await service.PreviewAsync(filter.Month, person, ct);
        Assert.Equal(1, preview.Waiting);
        Assert.Equal(2, preview.Items.Count);
        await expenses.PayAsync(execution, new(Guid.NewGuid(), 1, today, 10m, "Pix", "Baixa anterior fictícia"), ct, 1);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => service.ConfirmAsync(preview.Token, ct));
        var ready = await service.PreviewAsync(filter.Month, person, ct);
        var closing = await service.ConfirmAsync(ready.Token, ct);
        Assert.Equal(closing, await service.ConfirmAsync(ready.Token, ct));
        var saved = await service.DetailAsync(closing, ct);
        Assert.Equal((120m, 10m, 110m), (saved.Amount, saved.Paid, saved.Balance));
        var dailyDetail = await expenses.DetailAsync(daily, ct);
        Assert.Equal(closing, dailyDetail.Commission!.ClosingId);
        Assert.False(dailyDetail.CanEdit);
        await Assert.ThrowsAsync<InvalidData>(() => expenses.SetCancelledAsync(daily, true, dailyDetail.Row.Version, "Cancelamento fictício", ct));
        await Assert.ThrowsAsync<InvalidData>(() => service.ReopenAsync(closing, saved.Closing.Version, "Conferência fictícia", ct));
        var payout = new PestCommissionPayoutInput(Guid.NewGuid(), saved.Closing.Version, today, "Pix", "Lote fictício", 11000);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => service.PayoutAsync(closing, payout with { ExpectedCents = 11001 }, ct));
        var payoutId = await service.PayoutAsync(closing, payout, ct);
        Assert.Equal(payoutId, await service.PayoutAsync(closing, payout, ct));
        Assert.Equal(3, await db.PestExpensePayments.CountAsync(row => row.CommissionPayoutId == payoutId, ct));
        Assert.Equal(new[] { 40m, 50m }, (await expenses.DetailAsync(execution, ct)).Parts.Select(row => row.Paid));
        Assert.Equal(PestCommissionClosings.ClosedPaid, (await service.DetailAsync(closing, ct)).Status);
        Assert.Equal(120m, (await service.DashboardAsync(filter, false, ct)).PaidInMonth);

        var supplementary = await New(PestExpenses.Daily, 10m, order);
        var paidCustomer = await receipts.ReceiveAsync(receipt.Id, new(Guid.NewGuid(), 1, today, 200m, "Pix", null), ct);
        var salePreview = await service.PreviewAsync(filter.Month, person, ct);
        Assert.Equal(new[] { sale, supplementary }, salePreview.Items.Select(row => row.Id));
        var saleClosing = await service.ConfirmAsync(salePreview.Token, ct);
        var customerReversal = new PayableReversalInput(Guid.NewGuid(), 2, "Estorno de teste da cobrança");
        await receipts.ReverseAsync(receipt.Id, paidCustomer.Id, customerReversal, ct);
        var saleDetail = await service.DetailAsync(saleClosing, ct);
        Assert.Equal(PestExpenses.Waiting, saleDetail.Status);
        var held = Assert.Single((await service.DashboardAsync(filter, false, ct)).Closings, row => row.Header.Id == saleClosing);
        Assert.Equal((60m, 10m), (held.WaitingBalance, held.ReadyBalance));
        Assert.Equal((1, 60m, 10m), (held.Services, held.Sales, held.Daily));
        var salePayout = new PestCommissionPayoutInput(Guid.NewGuid(), saleDetail.Closing.Version, today, "Pix", "Venda fictícia", 7000);
        await Assert.ThrowsAsync<InvalidData>(() => service.PayoutAsync(saleClosing, salePayout, ct));
        await receipts.ReceiveAsync(receipt.Id, new(Guid.NewGuid(), 3, today, 200m, "Pix", null), ct);
        await service.PayoutAsync(saleClosing, salePayout, ct);
        Assert.Equal(190m, (await service.DashboardAsync(filter, false, ct)).PaidInMonth);
        var paidSale = await expenses.DetailAsync(sale, ct);
        await expenses.ReverseAsync(sale, Assert.Single(paidSale.Payments).Id, new(Guid.NewGuid(), paidSale.Row.Version, "Correção fictícia da baixa"), ct);
        var unpaid = await service.DetailAsync(saleClosing, ct);
        Assert.Equal(60m, Assert.Single(unpaid.Payouts).Reversed);
        await Assert.ThrowsAsync<InvalidData>(() => service.ReopenAsync(saleClosing, unpaid.Closing.Version, "Revisar comissão de venda", ct));
        var paidSupplementary = await expenses.DetailAsync(supplementary, ct);
        await expenses.ReverseAsync(supplementary, Assert.Single(paidSupplementary.Payments).Id,
            new(Guid.NewGuid(), paidSupplementary.Row.Version, "Revisar diária do fechamento"), ct);
        await service.ReopenAsync(saleClosing, unpaid.Closing.Version, "Revisar comissão de venda", ct);
        Assert.Equal(PestCommissionClosings.Reopened, (await service.DetailAsync(saleClosing, ct)).Status);
        Assert.Null((await expenses.DetailAsync(sale, ct)).Commission!.ClosingId);
        var final = await service.DashboardAsync(filter, true, ct);
        Assert.Equal((120m, 0m, 70m, 0m), Amounts(Assert.Single(final.People).Amounts));
        Assert.Equal(120m, final.PaidInMonth);
        Assert.Single((await service.DashboardAsync(filter with { Status = PestCommissionClosings.ClosedPaid }, false, ct)).Closings);

        var outsideUnit = actor.Units.First(unit => unit.CompanyId == actor.CompanyId && unit.BranchId != actor.BranchId && unit.Active);
        var outside = await SignIn(db, "admin", outsideUnit.CompanyId, outsideUnit.BranchId);
        var outsideAudit = new AccessService(db, outside);
        var other = new PestCommissionClosings(db, outside, outsideAudit, new(db, outside, outsideAudit, product, storage, scanner), keys);
        Assert.Empty((await other.DashboardAsync(filter, false, ct)).People);
        await Assert.ThrowsAsync<MissingRecord>(() => other.DetailAsync(closing, ct));
        await Assert.ThrowsAsync<MissingRecord>(() => other.ConfirmAsync(ready.Token, ct));

        Task<Guid> New(string kind, decimal amount, Guid source, Guid? charge = null, IReadOnlyList<PayablePartInput>? parts = null) => expenses.SaveAsync(null,
            new(Guid.NewGuid(), PestExpenses.Commission, payee, "Comissão " + kind, null, issued, today, amount, source, charge,
                Parts: parts, CommissionCategory: kind, CommissionMonth: month), null, ct);
        static (decimal, decimal, decimal, decimal) Amounts(PestCommissionAmounts row) => (row.Paid, row.Closed, row.Open, row.Waiting);
    }
}
