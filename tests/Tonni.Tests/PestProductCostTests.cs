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
    public async Task PestProductCostsComeFromPurchasedStockAndMeasuredVisitsInTheSameBranch()
    {
        var product = Products.Find("dedetizacao")!;
        await using var db = Open(product.Slug);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var access = await SignIn(db, "admin");
        var audit = new AccessService(db, access);
        var work = new WorkService(db, access, audit, product);
        var monitoring = new PestMonitoring(db, access, audit, product, work);
        var visits = new PestVisits(db, access, audit, product, work, monitoring);
        var reports = new PestReports(db, access, audit, product, new PestCommercial(db, access, audit, product, monitoring, work));
        using var storage = new S3ObjectStore("http://127.0.0.1:1", "teste", "teste", "teste");
        var verification = new FileVerification(null, 0, false);
        var stock = new PestInventory(db, access, audit, product, work, storage, verification);
        var today = PestMonitoring.Today;
        var stamp = Guid.NewGuid().ToString("N")[..10];
        var baseline = await reports.ReadProductCostsAsync(today, today, 1, false, ct);
        var item = await new CatalogService(db, access, audit, product).CreateAsync(new(stamp, "Produto fictício " + stamp, null, null, null), ct);
        var lot = await stock.SaveAsync(null, new(item, stamp, "Depósito fictício", "L", "Fornecedor inicial", today.AddDays(100), 5,
            Operation: Guid.NewGuid()), ct);
        var first = new PestPurchaseInput(Guid.NewGuid(), 1, today, "Fornecedor fictício", "Documento fictício", 6, 12.5m);
        var preview = await stock.PreviewPurchaseAsync(lot, first, ct);
        Assert.Equal((5m, 6m, 11m, 75m), (preview.Balance.Before, preview.Balance.Change, preview.Balance.After, preview.Amount));
        var purchase = await stock.ReceivePurchaseAsync(lot, first, ct);
        Assert.Equal(purchase, await stock.ReceivePurchaseAsync(lot, first, ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => stock.ReceivePurchaseAsync(lot, first with { Quantity = 7 }, ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => stock.ReceivePurchaseAsync(lot, first with { Operation = Guid.NewGuid() }, ct));
        var second = await stock.ReceivePurchaseAsync(lot, first with { Operation = Guid.NewGuid(), Version = 2, Quantity = 2, UnitCost = 10 }, ct);
        await stock.MoveAsync(lot, new(PestInventory.Entrance, 3, "Reposição sem preço", 3, Guid.NewGuid()), ct);
        var reversal = new PestPurchaseReversal(Guid.NewGuid(), 4, "Estorno fictício");
        var reverted = await stock.ReversePurchaseAsync(lot, second, reversal, ct);
        Assert.Equal(reverted, await stock.ReversePurchaseAsync(lot, second, reversal, ct));
        Assert.Equal(14m, (await stock.GetAsync(lot, ct)).Record.Balance);
        Assert.Equal(75m, (await stock.PurchaseAsync(lot, purchase, ct)).Purchase.Amount);
        await stock.MoveAsync(lot, new(PestInventory.Exit, 9, "Consumo de teste", 5, Guid.NewGuid()), ct);
        await Assert.ThrowsAsync<InvalidData>(() => stock.ReversePurchaseAsync(lot, purchase, new(Guid.NewGuid(), 6, "Saldo insuficiente"), ct));
        Assert.Equal(5m, (await stock.GetAsync(lot, ct)).Record.Balance);

        var company = new CompanyService(db, access, audit);
        var client = await company.AddClientAsync(new("Cliente fictício " + stamp, null, "Rua fictícia", "", ""), ct);
        var completed = await CompleteVisitAsync(9, 120m);
        await CompleteVisitAsync(10, null);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => visits.SetTreatedAreaAsync(completed, 1, 130m, ct));
        await visits.SetTreatedAreaAsync(completed, 2, 125m, ct);
        await Assert.ThrowsAsync<InvalidData>(() => visits.SetTreatedAreaAsync(completed, 3, -1, ct));

        var reference = await reports.SaveServiceCostAsync(null, new("Serviço fictício " + stamp, 50, .4m), ct);
        await reports.SaveServiceCostAsync(reference, new("Serviço fictício " + stamp, 55, .5m, 1), ct);
        await reports.SetServiceCostActiveAsync(reference, 2, false, ct);
        Assert.Contains(await reports.ServiceCostsAsync(true, ct), row => row.Id == reference);
        await reports.SetServiceCostActiveAsync(reference, 3, true, ct);

        var result = await reports.ReadProductCostsAsync(today, today, 2, true, ct);
        Assert.Equal(baseline.Purchases + 75m, result.Purchases);
        Assert.Equal(baseline.Area + 125m, result.Area);
        Assert.Equal((baseline.Visits + 2, baseline.Measured + 1), (result.Visits, result.Measured));
        Assert.Equal(decimal.Round(result.Purchases / result.Area, 4, MidpointRounding.AwayFromZero), result.PerArea);
        Assert.Equal(decimal.Round(result.Purchases / result.Visits, 2, MidpointRounding.AwayFromZero), result.PerVisit);
        var comparison = result.Services.Single(row => row.Name.EndsWith(stamp, StringComparison.Ordinal));
        Assert.Equal((55m, .5m, result.PerArea - .5m), (comparison.Minimum, comparison.PerArea, comparison.Difference));
        Assert.Equal(new[] { (20m, true), (75m, false) }, result.Rows.Where(row => row.Lot == lot).OrderBy(row => row.Amount)
            .Select(row => (row.Amount, row.Reversed)));
        Assert.DoesNotContain((await reports.ReadProductCostsAsync(today.AddDays(-1), today.AddDays(-1), 1, true, ct)).Rows, row => row.Lot == lot);
        var stockReport = await reports.ReadAsync(new(PestReports.Stock, today, today, null, null, null, null, null), 1, true, ct);
        Assert.Equal(9m, stockReport.Rows.Where(row => row.Lot == lot).Sum(row => row.Quantity));
        Assert.Contains(stockReport.Rows, row => row.Lot == lot && row.Kind == PestInventory.PurchaseReversal && row.Quantity == -2m);

        var siblingUnit = access.Units.First(row => row.CompanyId == access.CompanyId && row.BranchId != access.BranchId);
        var sibling = await SignIn(db, "admin", siblingUnit.CompanyId, siblingUnit.BranchId);
        var siblingAudit = new AccessService(db, sibling);
        var siblingWork = new WorkService(db, sibling, siblingAudit, product);
        var siblingMonitoring = new PestMonitoring(db, sibling, siblingAudit, product, siblingWork);
        var siblingReports = new PestReports(db, sibling, siblingAudit, product, new PestCommercial(db, sibling, siblingAudit, product, siblingMonitoring, siblingWork));
        Assert.DoesNotContain((await siblingReports.ReadProductCostsAsync(today, today, 1, true, ct)).Rows, row => row.Lot == lot);
        await Assert.ThrowsAsync<MissingRecord>(() => new PestInventory(db, sibling, siblingAudit, product, siblingWork, storage, verification).PurchaseAsync(lot, purchase, ct));

        var admin = await SignIn(db, "admin", access.CompanyId, access.BranchId);
        var grant = await db.Memberships.SingleAsync(row => row.AccountId == admin.User.Id && row.BranchId == admin.BranchId, ct);
        grant.Permissions = grant.Permissions.Where(permission => permission != Permission.Finance).ToArray();
        await db.SaveChangesAsync(ct);
        admin = await SignIn(db, "admin", access.CompanyId, access.BranchId);
        var limitedAudit = new AccessService(db, admin);
        var limitedWork = new WorkService(db, admin, limitedAudit, product);
        var limitedMonitoring = new PestMonitoring(db, admin, limitedAudit, product, limitedWork);
        var limitedReports = new PestReports(db, admin, limitedAudit, product, new PestCommercial(db, admin, limitedAudit, product, limitedMonitoring, limitedWork));
        var limitedStock = new PestInventory(db, admin, limitedAudit, product, limitedWork, storage, verification);
        await Assert.ThrowsAsync<AccessDenied>(() => limitedReports.ReadProductCostsAsync(today, today, 1, true, ct));
        await Assert.ThrowsAsync<AccessDenied>(() => limitedStock.PurchaseAsync(lot, purchase, ct));
        Assert.Contains((await limitedStock.DetailAsync(lot, 1, ct)).History, row => row.Movement.Id == purchase);

        async Task<Guid> CompleteVisitAsync(int hour, decimal? area)
        {
            var order = await work.CreateAsync(new("Ordem fictícia " + stamp, client, access.User.Id, today.AddDays(48)), ct);
            var visit = await visits.SaveAsync(null, new(Guid.NewGuid(), order, client, access.User.Id, PestVisits.Appointment, "Local fictício",
                today.AddDays(48), new(hour, 0), 30, "Tratamento", null, null, null), ct);
            var row = await db.PestVisits.SingleAsync(item => item.Id == visit, ct);
            row.Starts = ClimateAgenda.At(today.AddDays(-2), new(hour, 0));
            row.Ends = row.Starts.AddMinutes(30);
            await db.SaveChangesAsync(ct);
            await visits.ChangeAsync(visit, new(1, "Concluída", area), false, ct);
            return visit;
        }
    }
}
