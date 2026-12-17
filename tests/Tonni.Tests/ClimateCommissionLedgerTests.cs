using System.Data;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task ClimateCommissionLedgerFiltersBeforePagingAndReconcilesRepayments()
    {
        var product = Products.Find("climatizacao")!;
        await using var db = Open(product.Slug);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var access = await SignIn(db, "admin");
        var audit = new AccessService(db, access);
        var costs = new ClimateCosts(db, access, audit, product);
        var work = new WorkService(db, access, audit, product);
        var clients = new CompanyService(db, access, audit);
        var day = ClimateCosts.Today.AddDays(-2);
        var stamp = Guid.NewGuid().ToString("N");
        var client = await clients.AddClientAsync(new("Cliente da carteira " + stamp, null, "Rua fictícia, 44", "", ""), ct);
        var other = await clients.AddClientAsync(new("Outro cliente da carteira " + stamp, null, "Rua fictícia, 45", "", ""), ct);
        var rule = await db.ClimateCommissionRules.AsNoTracking().Where(row => row.CompanyId == access.CompanyId &&
                row.BranchId == access.BranchId && row.TechnicianId == access.User.Id)
            .Select(row => (Guid?)row.Id).SingleOrDefaultAsync(ct)
            ?? await costs.SaveCommissionRuleAsync(null, new(Guid.NewGuid(), access.User.Id, ClimateCosts.CommissionFixed, 50, true), ct);

        for (var index = 0; index < 11; index++)
            await RecordAsync(client, $"Aguardando {index}", chargeSettled: false);
        var available = await RecordAsync(client, "Disponível", chargeSettled: true);
        var open = await RecordAsync(client, "Em aberto", chargeSettled: true, transferred: 0);
        var partial = await RecordAsync(client, "Parcial", chargeSettled: true, transferred: 20);
        var paid = await RecordAsync(client, "Pago", chargeSettled: false, transferred: 50);
        var cancelled = await RecordAsync(client, "Cancelado", chargeSettled: true, transferred: 0, cancel: true);
        var archived = await RecordAsync(client, "Arquivado", chargeSettled: true, archive: true);
        await RecordAsync(other, "Outro cliente", chargeSettled: true);

        var filter = new ClimateCommissionFilter(day, day, access.User.Id, client, "aguardando-recebimento", 1, 10);
        var ledger = await costs.CommissionLedgerAsync(filter, ct);
        Assert.Equal((17, 11, 10), (ledger.Overall, ledger.Total, ledger.Rows.Count));
        Assert.Equal(new ClimateCommissionTotals(680, 70, 100), ledger.Totals);
        Assert.Equal(7, ledger.Counts.Count);
        Assert.Equal(11, ledger.Counts["aguardando-recebimento"]);
        Assert.All(ledger.Rows, row => Assert.Equal("Aguardando recebimento", row.Status));
        var second = await costs.CommissionLedgerAsync(filter with { Page = 2 }, ct);
        Assert.Equal(11, second.Total);
        var remaining = Assert.Single(second.Rows);
        Assert.DoesNotContain(ledger.Rows, row => row.Id == remaining.Id);

        var entire = await costs.CommissionLedgerAsync(filter with { Status = null, Size = 100 }, ct);
        var expected = new[] { (available, "Disponível para repasse"), (open, "Repasse em aberto"), (partial, "Repasse parcial"),
            (paid, "Repassada"), (cancelled, "Repasse cancelado"), (archived, "Arquivada") };
        foreach (var (cost, status) in expected)
        {
            Assert.Equal(status, Assert.Single(entire.Rows, row => row.Id == cost.Id).Status);
            Assert.Equal(status, (await costs.DetailAsync(cost.Id, ct)).Payment?.Status);
        }
        Assert.Equal(available.CommissionSourceBillId, (await costs.DetailAsync(available.Id, ct)).Payment?.SourceBill);
        Assert.Equal(entire.Rows, await costs.CommissionsAsync(day, day, access.User.Id, client, 1, ct));
        await Assert.ThrowsAsync<InvalidData>(() => costs.CommissionLedgerAsync(filter with { Size = 20 }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => costs.CommissionLedgerAsync(filter with { Status = "inexistente" }, ct));

        var sibling = access.Units.First(row => row.CompanyId == access.CompanyId && row.BranchId != access.BranchId && row.Active
            && row.Administrator && row.Can(Permission.Finance));
        var elsewhere = await SignIn(db, "admin", sibling.CompanyId, sibling.BranchId);
        var foreign = await new ClimateCosts(db, elsewhere, new(db, elsewhere), product).CommissionLedgerAsync(filter, ct);
        Assert.Empty(foreign.Rows);
        Assert.Equal(0, foreign.Overall);
        var field = await SignIn(db, "tecnico");
        await Assert.ThrowsAsync<AccessDenied>(() => new ClimateCosts(db, field, new(db, field), product).CommissionLedgerAsync(filter, ct));
        await transaction.RollbackAsync(ct);

        async Task<ClimateCostEntry> RecordAsync(Guid customer, string title, bool chargeSettled, decimal? transferred = null,
            bool cancel = false, bool archive = false)
        {
            var order = await work.CreateAsync(new(title + " " + stamp, customer, access.User.Id, ClimateCosts.Today), ct);
            var source = new ClimateBill
            {
                CompanyId = access.CompanyId, BranchId = access.BranchId, ClientUnitId = customer, ClientName = title,
                Description = "Cobrança original", Kind = ClimateBilling.Income, Amount = 500, Settled = chargeSettled ? 500 : 0,
                IssuedOn = day, DueOn = day
            };
            var commission = new ClimateCostEntry
            {
                CompanyId = access.CompanyId, BranchId = access.BranchId, AuthorId = access.User.Id, OrderId = order,
                Category = ClimateCosts.Commission, OccurredOn = day, Description = title, Beneficiary = "Técnico fictício",
                CommissionRuleId = rule, CommissionMode = ClimateCosts.CommissionFixed, CommissionRate = 50,
                CommissionBasis = 500, CommissionSourceBillId = source.Id, Amount = 50, Archived = archive ? DateTimeOffset.UtcNow : null
            };
            db.AddRange(commission, source);
            if (transferred is decimal amount)
                db.ClimateBills.Add(new ClimateBill
                {
                    CompanyId = access.CompanyId, BranchId = access.BranchId, OrderId = order, CommissionCostId = commission.Id,
                    Kind = ClimateBilling.Expense, Category = ClimateCosts.Commission, Description = "Repasse fictício",
                    Amount = 50, Settled = amount, Cancelled = cancel ? DateTimeOffset.UtcNow : null, IssuedOn = day, DueOn = day
                });
            await db.SaveChangesAsync(ct);
            return commission;
        }
    }
}