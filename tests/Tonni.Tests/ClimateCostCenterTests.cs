using System.Data;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task ClimateCostCentersReconcileCashByMovementDateAndKeepHistoricalLinks()
    {
        var product = Products.Find("climatizacao")!;
        await using var db = Open(product.Slug);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var technician = await SignIn(db, "tecnico");
        var admin = await SignIn(db, "admin", technician.CompanyId, technician.BranchId);
        var audit = new AccessService(db, admin);
        var centers = new ClimateCostCenters(db, admin, audit, product);
        var bills = new ClimateBilling(db, admin, audit, product);
        var costs = new ClimateCosts(db, admin, audit, product);
        var stamp = Guid.NewGuid().ToString("N")[..8];
        var name = "Centro fictício " + stamp;
        var updated = "Centro renomeado " + stamp;
        var today = ClimateAgenda.LocalDay(DateTimeOffset.UtcNow);
        var yesterday = today.AddDays(-1);
        var client = await new CompanyService(db, admin, audit).AddClientAsync(new("Cliente centro " + stamp, null, "Rua fictícia", "", ""), ct);
        var input = new ClimateCostCenterInput(Guid.NewGuid(), 0, name);
        var center = await centers.SaveAsync(null, input, ct);
        Assert.Equal(center, await centers.SaveAsync(null, input, ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => centers.SaveAsync(null, input with { Name = updated }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => centers.SaveAsync(null, input with { Operation = Guid.NewGuid(), Name = name.ToUpperInvariant() }, ct));
        var other = await centers.SaveAsync(null, new(Guid.NewGuid(), 0, "Outro centro " + stamp), ct);

        var outside = admin.Units.First(unit => unit.Administrator && unit.BranchId != admin.BranchId);
        var foreignAccess = await SignIn(db, "admin", outside.CompanyId, outside.BranchId);
        var foreign = new ClimateCostCenters(db, foreignAccess, new(db, foreignAccess), product);
        var foreignId = await foreign.SaveAsync(null, input with { Operation = Guid.NewGuid() }, ct);
        await Assert.ThrowsAsync<MissingRecord>(() => foreign.ReportAsync(new(yesterday, today, center), true, ct));
        await Assert.ThrowsAsync<MissingRecord>(() => foreign.ReadAsync(center, ct));
        var denied = new ClimateCostCenters(db, technician, new(db, technician), product);
        await Assert.ThrowsAsync<AccessDenied>(() => denied.ReportAsync(new(yesterday, today, center), false, ct));

        var credit = new ClimateBillInput(Guid.NewGuid(), client, null, null, ClimateBilling.Income, "Receita fictícia " + stamp,
            today.AddDays(-2), 100m, CostCenterId: center);
        await Assert.ThrowsAsync<InvalidData>(() => bills.SaveAsync(null, credit with { CostCenterId = foreignId }, ct));
        var receipt = await bills.SaveAsync(null, credit, ct);
        Assert.Equal(receipt, await bills.SaveAsync(null, credit, ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => bills.SaveAsync(null, credit with { CostCenterId = other }, ct));
        var expense = await bills.SaveAsync(null, credit with { Operation = Guid.NewGuid(), Kind = ClimateBilling.Expense, Amount = 60m }, ct);
        var unrelated = await bills.SaveAsync(null, credit with { Operation = Guid.NewGuid(), Amount = 10m, CostCenterId = other }, ct);
        var unmapped = await bills.SaveAsync(null, credit with { Operation = Guid.NewGuid(), Amount = 5m, CostCenterId = null }, ct);

        var creditPayment = await Pay(receipt, yesterday, 80m);
        var expensePayment = await Pay(expense, yesterday, 35m);
        var noCenter = await Pay(unmapped, yesterday, 5m);
        await Pay(unrelated, today, 10m);
        var prior = await centers.ReportAsync(new(yesterday, yesterday, center), false, ct);
        Assert.Equal((80m, 35m, 45m, 2), (prior.Receipts, prior.Payments, prior.Net, prior.Count));
        Assert.Contains((await centers.ReportAsync(new(yesterday, yesterday, Guid.Empty), true, ct)).Movements, row => row.Id == noCenter);

        var operational = new ClimateCostInput(Guid.NewGuid(), null, today, ClimateCosts.CostCenter, "Custo operacional fictício " + stamp,
            null, null, null, null, null, 999m, CostCenterId: center);
        Assert.Equal(999m, (await costs.PreviewAsync(operational, ct)).Amount);
        var costId = await costs.SaveAsync(null, operational, ct);
        Assert.Equal(center, (await costs.DetailAsync(costId, ct)).Line.CostCenterId);
        Assert.Equal(name, (await costs.DetailAsync(costId, ct)).Line.Center);

        var first = new DateOnly(today.Year - 1, 1, 15);
        var plan = await bills.SaveRecurrenceAsync(null, new(Guid.NewGuid(), client, ClimateBilling.Expense, "Recorrência " + stamp,
            null, 12m, "Mês", 15, first, first.AddMonths(2), true, CostCenterId: center), ct);

        await centers.SaveAsync(center, input with { Name = updated, Version = 1 }, ct);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => centers.SetActiveAsync(center, 1, false, ct));
        await centers.SetActiveAsync(center, 2, false, ct);
        Assert.DoesNotContain(await centers.EntryChoicesAsync(null, ct), row => row.Id == center);
        Assert.Contains(await centers.EntryChoicesAsync(center, ct), row => row.Id == center && !row.Active);
        await Assert.ThrowsAsync<InvalidData>(() => bills.SaveAsync(null, credit with { Operation = Guid.NewGuid() }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => bills.SetCostCenterAsync(receipt, 2, other, ct));
        await bills.ReverseAsync(receipt, creditPayment, Guid.NewGuid(), 2, "Estorno de receita fictício", ct);
        await bills.ReverseAsync(expense, expensePayment, Guid.NewGuid(), 2, "Estorno de despesa fictício", ct);
        await Pay(expense, today, 20m);

        var schedule = (await bills.RecurrenceAsync(plan, ct)).Plan;
        var job = await db.Jobs.AsNoTracking().SingleAsync(row => row.Id == schedule.JobId, ct);
        var generatedId = Assert.IsType<Guid>(await bills.ProcessRecurrenceAsync(job, ct));
        var generated = (await bills.GetAsync(generatedId, ct)).Bill;
        Assert.Equal(center, generated.CostCenterId);
        Assert.Equal(name, generated.CostCenterName);
        Assert.True(generated.Automatic);

        var current = await centers.ReportAsync(new(today, today, center), false, ct);
        Assert.Equal((-80m, -15m, -65m, 3), (current.Receipts, current.Payments, current.Net, current.Count));
        Assert.Contains(current.Movements, row => row.ReversesId == creditPayment && row.Effect == -80m);
        Assert.Contains(current.Movements, row => row.ReversesId == expensePayment && row.Effect == 35m);
        var range = await centers.ReportAsync(new(yesterday, today, center), false, ct);
        var export = await centers.ReportAsync(new(yesterday, today, center, 2), true, ct);
        Assert.Equal((0m, 20m, -20m, 5), (range.Receipts, range.Payments, range.Net, range.Count));
        Assert.Equal(range.Movements.Select(row => row.Id), export.Movements.Select(row => row.Id));
        Assert.All(export.Movements, row => Assert.Equal(name, row.Center));
        Assert.Equal(updated + " (arquivado)", Assert.Single(range.Results).Center);
        Assert.Equal(3, (await bills.DirectoryAsync(new(CostCenter: center), ct)).Total);
        Assert.Contains((await bills.ReadListAsync(new(CostCenter: Guid.Empty), true, ct)), row => row.Id == unmapped);
        await centers.SetActiveAsync(center, 3, true, ct);
        Assert.Contains(await centers.EntryChoicesAsync(null, ct), row => row.Id == center && row.Name == updated);
        Assert.True(await db.Audit.AnyAsync(row => row.EntityId == center && row.ActorId == admin.User.Id
            && row.Action == "clima.centro_custo_exportar", ct));
        await transaction.RollbackAsync(ct);

        async Task<Guid> Pay(Guid id, DateOnly day, decimal amount)
        {
            var row = (await bills.GetAsync(id, ct)).Bill;
            return await bills.PayAsync(id, new(Guid.NewGuid(), row.Version, day, amount, "Pix", null), ct);
        }
    }
}
