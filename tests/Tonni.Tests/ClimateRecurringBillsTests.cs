using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task ClimateRecurringBillsPreserveTheirSourceAndOnlyRevenueEntersBranchBilling()
    {
        const string slug = "climatizacao";
        var product = Products.Find(slug)!;
        await using var db = Open(slug);
        await using var transaction = await db.Database.BeginTransactionAsync();
        var ct = CancellationToken.None;
        var admin = await SignIn(db, "admin");
        var audit = new AccessService(db, admin);
        var billing = new ClimateBilling(db, admin, audit, product);
        var company = new CompanyService(db, admin, audit);
        var today = ClimateAgenda.LocalDay(DateTimeOffset.UtcNow);
        var first = new DateOnly(today.Year - 1, 1, 31);
        var february = first.AddMonths(1);
        var march = first.AddMonths(2);
        var stamp = Guid.NewGuid().ToString("N")[..8];
        var input = new ClimateRecurrenceInput(Guid.NewGuid(), null, ClimateBilling.Expense, "Despesa fictícia " + stamp,
            "Ferramentas", 120m, "Mês", 31, first, march, false);
        var baseline = await Revenue();

        await Assert.ThrowsAsync<InvalidData>(() => billing.SaveRecurrenceAsync(null, input with { DueDay = 32 }, ct));
        var plan = await billing.SaveRecurrenceAsync(null, input, ct);
        Assert.Equal(plan, await billing.SaveRecurrenceAsync(null, input, ct));
        Assert.Equal(first, (await billing.RecurrenceAsync(plan, ct)).Next);
        Assert.Equal(plan, Assert.Single(await billing.RecurrencesAsync(stamp, ClimateBilling.Expense, false, 1, ct)).Id);
        await Assert.ThrowsAsync<InvalidData>(() => billing.GenerateRecurrenceAsync(plan, 1, february, ct));
        var bill = await billing.GenerateRecurrenceAsync(plan, 1, first, ct);
        Assert.Equal(bill, await billing.GenerateRecurrenceAsync(plan, 1, first, ct));
        Assert.Equal(february, (await billing.RecurrenceAsync(plan, ct)).Next);
        var entry = (await billing.GetAsync(bill, ct)).Bill;
        Assert.Equal(plan, entry.RecurrenceId);
        Assert.Equal("Ferramentas", entry.Category);
        Assert.Null(entry.ClientId);
        Assert.False(entry.Editable);
        Assert.Equal(baseline, await Revenue());

        var payment = await billing.PayAsync(bill, new(Guid.NewGuid(), entry.Version, today, 50, "Pix", null), ct);
        var paid = (await billing.GetAsync(bill, ct)).Bill;
        Assert.Equal(70m, paid.Balance);
        await billing.ReverseAsync(bill, payment, Guid.NewGuid(), paid.Version, "Conferência fictícia", ct);
        Assert.Equal(120m, (await billing.GetAsync(bill, ct)).Bill.Balance);

        await Assert.ThrowsAsync<InvalidData>(() => billing.SaveRecurrenceAsync(plan, input with { Frequency = "Ano", Version = 1 }, ct));
        await billing.SaveRecurrenceAsync(plan, input with { Amount = 240m, Category = "Materiais", Version = 1 }, ct);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => billing.GenerateRecurrenceAsync(plan, 1, february, ct));
        var second = await billing.GenerateRecurrenceAsync(plan, 2, february, ct);
        Assert.Equal(240m, (await billing.GetAsync(second, ct)).Bill.Amount);
        Assert.Equal(120m, (await billing.GetAsync(bill, ct)).Bill.Amount);
        var matches = await billing.ListAsync("Materiais", null, null, null, null, first, march, 1, true, ct, plan);
        Assert.Equal(second, Assert.Single(matches).Id);
        Assert.Equal(march, (await billing.RecurrenceAsync(plan, ct)).Next);
        await billing.SetRecurrenceActiveAsync(plan, 2, false, ct);
        await Assert.ThrowsAsync<InvalidData>(() => billing.GenerateRecurrenceAsync(plan, 3, march, ct));
        await billing.SetRecurrenceActiveAsync(plan, 3, true, ct);
        _ = await billing.GenerateRecurrenceAsync(plan, 4, march, ct);
        Assert.Null((await billing.RecurrenceAsync(plan, ct)).Next);

        var income = await billing.SaveRecurrenceAsync(null, input with { Operation = Guid.NewGuid(), Description = "Receita fictícia " + stamp,
            Kind = ClimateBilling.Income, Frequency = "Quinzena", Amount = 300m, Automatic = true }, ct);
        var member = await db.Memberships.SingleAsync(row => row.AccountId == admin.User.Id && row.CompanyId == admin.CompanyId
            && row.BranchId == admin.BranchId, ct);
        var originalPermissions = member.Permissions;
        var scheduled = (await billing.RecurrenceAsync(income, ct)).Plan.JobId;
        var job = await db.Jobs.AsNoTracking().SingleAsync(row => row.Id == scheduled, ct);
        member.Permissions = [Permission.Operations];
        await db.SaveChangesAsync(ct);
        await Assert.ThrowsAsync<AccessDenied>(() => billing.ProcessRecurrenceAsync(job, ct));
        Assert.False(await db.ClimateBills.AnyAsync(row => row.RecurrenceId == income, ct));
        member.Permissions = [Permission.Finance];
        await db.SaveChangesAsync(ct);
        var generated = Assert.IsType<Guid>(await billing.ProcessRecurrenceAsync(job, ct));
        Assert.True((await billing.GetAsync(generated, ct)).Bill.Automatic);
        Assert.Null(await billing.ProcessRecurrenceAsync(job, ct));
        var next = await billing.RecurrenceAsync(income, ct);
        Assert.NotEqual(job.Id, next.Plan.JobId);
        Assert.Equal(first.AddDays(15), next.Next);
        member.Permissions = originalPermissions;
        await db.SaveChangesAsync(ct);
        await audit.ResolveLocalAsync(admin.User.Id, true, admin.CompanyId, admin.BranchId, ct);
        Assert.Equal(baseline + 300, await Revenue());

        var alternate = await db.Memberships.AsNoTracking().FirstAsync(row => row.AccountId == admin.User.Id && row.BranchId != admin.BranchId && row.Active, ct);
        var outside = await SignIn(db, "admin", alternate.CompanyId, alternate.BranchId);
        var otherBilling = new ClimateBilling(db, outside, new(db, outside), product);
        await Assert.ThrowsAsync<MissingRecord>(() => otherBilling.RecurrenceAsync(income, ct));
        Assert.Empty(await otherBilling.ListAsync(null, null, null, null, null, first, march, 1, true, ct, plan));
        await transaction.RollbackAsync(ct);

        async Task<decimal> Revenue() => (await company.ReportAsync(first, first, admin.BranchId, false, false, ct)).Single().Revenue.GetValueOrDefault();
    }
}
