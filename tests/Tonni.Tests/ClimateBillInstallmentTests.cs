using System.Data;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task ClimateBillInstallmentsKeepDatesAmountsAndCashMovementsOnReplay()
    {
        var product = Products.Find("climatizacao")!;
        await using var db = Open(product.Slug);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var admin = await SignIn(db, "admin");
        var audit = new AccessService(db, admin);
        var billing = new ClimateBilling(db, admin, audit, product);
        var cash = new ClimateCashAccounts(db, admin, audit, product);
        var today = ClimateAgenda.LocalDay(DateTimeOffset.UtcNow);
        var stamp = Guid.NewGuid().ToString("N")[..8];
        var account = await cash.SaveAsync(null, new(Guid.NewGuid(), 0, "Banco de parcelas " + stamp, "Bancária", today.AddDays(-10), 0), ct);
        var original = new ClimateBillInput(Guid.NewGuid(), null, null, null, ClimateBilling.Income, "Receita parcelada " + stamp,
            new(2028, 1, 31), 100m, Note: "Observação independente", Installments: 3,
            InitialPayment: new(today.AddDays(-2), "Pix", account));
        var first = await billing.SaveAsync(null, original, ct);
        Assert.Equal(original.Operation, first);
        Assert.Equal(first, await billing.SaveAsync(null, original with { Amount = 100.00m }, ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => billing.SaveAsync(null, original with { Amount = 100.01m }, ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => billing.SaveAsync(null, original with { InitialPayment = null }, ct));
        var start = await billing.GetAsync(first, ct);
        var parts = Assert.IsAssignableFrom<IReadOnlyList<ClimateBillInstallment>>(start.Installments);
        Assert.Equal(new[] { new DateOnly(2028, 1, 31), new DateOnly(2028, 2, 29), new DateOnly(2028, 3, 31) }, parts.Select(row => row.Due));
        Assert.Equal(new decimal[] { 33.34m, 33.33m, 33.33m }, parts.Select(row => row.Amount));
        Assert.Equal("Sem cliente", start.Bill.Client);
        Assert.Equal("Observação independente", start.Bill.Note);
        foreach (var item in parts)
        {
            Assert.Equal("Quitado", item.Status);
            var detail = await billing.GetAsync(item.Id, ct);
            Assert.Equal("Observação independente", detail.Bill.Note);
            var payment = Assert.Single(detail.Payments);
            Assert.Equal(original.InitialPayment!.Date, payment.Date);
            Assert.Equal(account, payment.AccountId);
            Assert.Equal(item.Amount, payment.Amount);
        }
        var statement = await cash.StatementAsync(account, new(today.AddDays(-10), today), true, ct);
        Assert.Equal(100m, statement.Closing);
        Assert.Equal(3, statement.Rows.Count);
        var partTwo = await billing.GetAsync(parts[1].Id, ct);
        var movement = Assert.Single(partTwo.Payments);
        await billing.ReverseAsync(partTwo.Bill.Id, movement.Id, Guid.NewGuid(), partTwo.Bill.Version, "Estorno fictício", ct);
        Assert.Equal(66.67m, (await cash.StatementAsync(account, new(null, today), true, ct)).Closing);
        Assert.Equal(first, await billing.SaveAsync(null, original, ct));
        var updated = await billing.GetAsync(first, ct);
        Assert.Equal(33.33m, updated.Installments![1].Balance);
        Assert.Equal(0m, updated.Installments[0].Balance);
        Assert.Equal(0m, updated.Installments[2].Balance);

        var client = await new CompanyService(db, admin, audit).AddClientAsync(new("Cliente das parcelas " + stamp, null, "Rua fictícia", "", ""), ct);
        var unpaid = original with
        {
            Operation = Guid.NewGuid(), ClientId = client, Kind = ClimateBilling.Expense, Description = "Despesa parcelada " + stamp,
            Installments = 24, Amount = 111.11m, InitialPayment = null
        };
        var latest = await billing.GetAsync(await billing.SaveAsync(null, unpaid, ct), ct);
        Assert.Equal(24, latest.Installments!.Count);
        Assert.Equal(111.11m, latest.Installments.Sum(row => row.Amount));
        Assert.Equal(unpaid.DueOn.AddMonths(23), latest.Installments[^1].Due);
        var editable = await billing.GetAsync(latest.Installments[1].Id, ct);
        var change = unpaid with { Installments = 1, Description = "Parcela revisada", DueOn = editable.Bill.DueOn,
            Amount = editable.Bill.Amount, Version = editable.Bill.Version, Note = "Observação da parcela" };
        await Assert.ThrowsAsync<InvalidData>(() => billing.SaveAsync(editable.Bill.Id, change with { Kind = ClimateBilling.Income }, ct));
        await billing.SaveAsync(editable.Bill.Id, change, ct);
        var changed = await billing.GetAsync(editable.Bill.Id, ct);
        Assert.Equal("Observação da parcela", changed.Bill.Note);
        Assert.Equal(2, changed.Bill.InstallmentNumber);
        Assert.Equal(24, changed.Installments!.Count);
        Assert.Equal("Observação independente", (await billing.GetAsync(latest.Bill.Id, ct)).Bill.Note);

        var legacy = original with { Operation = Guid.NewGuid(), Installments = 1, InitialPayment = null, Note = null };
        var single = await billing.GetAsync(await billing.SaveAsync(null, legacy, ct), ct);
        Assert.Null(single.Bill.Note);
        Assert.Null(single.Installments);
        var bad = original with { Operation = Guid.NewGuid() };
        await Assert.ThrowsAsync<InvalidData>(() => billing.SaveAsync(null, bad with { Installments = 25 }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => billing.SaveAsync(null, bad with { Amount = .02m }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => billing.SaveAsync(null, bad with { InitialPayment = original.InitialPayment! with { Date = today.AddDays(1) } }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => billing.SaveAsync(null, bad with { InitialPayment = original.InitialPayment! with { AccountId = Guid.NewGuid() } }, ct));
        Assert.False(await db.ClimateBills.AnyAsync(row => row.Id == bad.Operation || row.InstallmentRootId == bad.Operation, ct));

        var elsewhere = admin.Units.First(unit => unit.Active && unit.Administrator && unit.Can(Permission.Finance) && unit.BranchId != admin.BranchId);
        var other = await SignIn(db, "admin", elsewhere.CompanyId, elsewhere.BranchId);
        await Assert.ThrowsAsync<MissingRecord>(() => new ClimateBilling(db, other, new(db, other), product).GetAsync(first, ct));
        await transaction.RollbackAsync(ct);
    }
}