using System.Data;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task RentalModulesAreVersionedAndApplyOnlyToTheSelectedBranch()
    {
        await using var db = Open("locacao");
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var matrix = await SignIn(db, "admin");
        var branch = await new CompanyService(db, matrix, new(db, matrix)).AddBranchAsync("Filial fictícia de módulos", "Contagem", ct);
        var admin = await SignIn(db, "admin", matrix.CompanyId, branch);
        var modules = new RentalModules(db, admin, new(db, admin));
        var entries = await modules.ListAsync(ct);
        Assert.Equal(5, entries.Count);
        Assert.All(entries, entry => Assert.True(entry.Enabled && entry.Version == 0));

        var disabled = await modules.SetAsync(RentalModules.Imports, new(false, 0), ct);
        Assert.False(disabled.Enabled);
        Assert.Equal(1, disabled.Version);
        Assert.False(RentalModules.CanNavigate(admin, DirectoryCsvImports.RentalPath));
        Assert.True(RentalModules.CanNavigate(admin, "/clientes"));
        Assert.True(RentalModules.CanNavigate(admin, "/contas-a-pagar"));
        Assert.Null(RentalModules.ForPath(DirectoryCsvImports.RentalPath + "-extra"));
        await Assert.ThrowsAsync<RentalModuleDisabled>(() =>
            modules.LoadForRequestAsync("/api/v1" + DirectoryCsvImports.RentalPath.ToUpperInvariant() + "/tipos", false, ct));
        await Assert.ThrowsAsync<RentalModuleDisabled>(() => modules.LoadForRequestAsync(DirectoryCsvImports.RentalPath, true, ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => modules.SetAsync(RentalModules.Imports, new(true, 0), ct));

        var restoredMatrix = await SignIn(db, "admin", matrix.CompanyId, matrix.BranchId);
        var elsewhere = new RentalModules(db, restoredMatrix, new(db, restoredMatrix));
        await elsewhere.LoadForRequestAsync(DirectoryCsvImports.RentalPath, false, ct);
        Assert.True(RentalModules.CanNavigate(restoredMatrix, DirectoryCsvImports.RentalPath));
        var tech = await SignIn(db, "tecnico");
        var restricted = new RentalModules(db, tech, new(db, tech));
        await Assert.ThrowsAsync<AccessDenied>(() => restricted.ListAsync(ct));
        await Assert.ThrowsAsync<AccessDenied>(() => restricted.SetAsync(RentalModules.Imports, new(false, 0), ct));

        admin = await SignIn(db, "admin", matrix.CompanyId, branch);
        modules = new(db, admin, new(db, admin));
        Assert.False(Assert.Single(await modules.ListAsync(ct), entry => entry.Key == RentalModules.Imports).Enabled);
        var restored = await modules.SetAsync(RentalModules.Imports, new(true, 1), ct);
        Assert.True(restored.Enabled);
        Assert.Equal(2, restored.Version);
        await modules.LoadForRequestAsync(DirectoryCsvImports.RentalPath, false, ct);
        Assert.True(RentalModules.CanNavigate(admin, DirectoryCsvImports.RentalPath));
        await transaction.RollbackAsync(ct);
    }

    [Fact]
    public async Task RentalModulesPreservePendingWorkAndItsHistory()
    {
        var product = Products.Find("locacao")!;
        await using var db = Open(product.Slug);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var matrix = await SignIn(db, "admin");
        var branch = await new CompanyService(db, matrix, new(db, matrix)).AddBranchAsync("Filial fictícia de dependências", "Contagem", ct);
        var admin = await SignIn(db, "admin", matrix.CompanyId, branch);
        var audit = new AccessService(db, admin);
        var modules = new RentalModules(db, admin, audit);
        var purchases = new RentalPurchasing(db, admin, audit, product);
        var supplier = await new WorkshopSuppliers(db, admin, audit, product).SaveAsync(null, new("Fornecedor fictício"), ct);
        var today = WorkshopPayables.Today;
        var draft = await purchases.SaveAsync(null, new(Guid.NewGuid(), 0, supplier, today, today.AddDays(2), null,
            [new("Item fictício", 2, 25m, false)]), ct);
        await purchases.ConfirmAsync(draft, 1, ct);
        var purchase = await purchases.GetAsync(draft, ct);
        var line = Assert.Single(purchase.Items);
        await purchases.ReceiveAsync(draft, line.Id, new(Guid.NewGuid(), purchase.Purchase.Version, today, 1, null, []), ct);

        var schedules = new RentalReportSchedules(db, admin, audit, product, RentalReports(db, admin, product),
            new ScheduledReportClock(DateTimeOffset.UtcNow));
        var schedule = await schedules.SaveAsync(null, new("Relatório fictício", RentalManagementReports.Booked,
            RentalReportSchedules.Weekly, 5, new(8, 0), "csv", admin.User.Id), ct);
        var plan = await db.Jobs.SingleAsync(job => job.BranchId == branch && job.Kind == RentalReportSchedules.PlanJob, ct);
        var readiness = await modules.ListAsync(ct);
        Assert.Single(Assert.Single(readiness, entry => entry.Key == RentalModules.Purchasing).Blockers);
        Assert.Single(Assert.Single(readiness, entry => entry.Key == RentalModules.ReportSchedules).Blockers);
        await Assert.ThrowsAsync<InvalidData>(() => modules.SetAsync(RentalModules.Purchasing, new(false, 0), ct));
        await Assert.ThrowsAsync<InvalidData>(() => modules.SetAsync(RentalModules.ReportSchedules, new(false, 0), ct));
        purchase = await purchases.GetAsync(draft, ct);
        await purchases.StopAsync(draft, purchase.Purchase.Version, "Encerramento fictício", ct);
        await schedules.ChangeStatusAsync(schedule, 1, false, ct);

        Assert.False((await modules.SetAsync(RentalModules.Purchasing, new(false, 0), ct)).Enabled);
        Assert.False((await modules.SetAsync(RentalModules.ReportSchedules, new(false, 0), ct)).Enabled);
        Assert.Null(await schedules.PlanAsync(plan, ct));
        Assert.True((await modules.SetAsync(RentalModules.Purchasing, new(true, 1), ct)).Enabled);
        Assert.True((await modules.SetAsync(RentalModules.ReportSchedules, new(true, 1), ct)).Enabled);
        Assert.False((await schedules.ReadAsync(schedule, 1, ct)).Row.Active);
        Assert.Equal(RentalPurchasing.ClosedPartial, (await purchases.GetAsync(draft, ct)).Purchase.Status);
        await transaction.RollbackAsync(ct);
    }
}
