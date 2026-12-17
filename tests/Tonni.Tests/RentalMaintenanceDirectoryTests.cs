using System.Data;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task RentalMaintenanceIndicatorsUseEntryDatesAndFollowReleaseAndCancellation()
    {
        var product = Products.Find("locacao")!;
        await using var db = Open(product.Slug);
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var admin = await SignIn(db, "admin");
        var audit = new AccessService(db, admin);
        var work = new WorkService(db, admin, audit, product);
        var company = new CompanyService(db, admin, audit);
        var catalog = new CatalogService(db, admin, audit, product);
        var service = new RentalMaintenanceService(db, admin, audit, work, product);
        var today = RentalAvailability.Today;
        var marker = "MAN-TST-" + Guid.NewGuid().ToString("N")[..8];
        var runningAsset = await CreateAssetAsync("A");
        var futureAsset = await CreateAssetAsync("B");
        var cancelledAsset = await CreateAssetAsync("C");
        var running = await service.SaveAsync(null, Input(runningAsset, today, today.AddDays(4)), ct);
        var planned = await service.SaveAsync(null, Input(futureAsset, today.AddDays(1), null), ct);
        var cancelled = await service.SaveAsync(null, Input(cancelledAsset, today.AddDays(1), null), ct);
        await service.ChangeAsync(cancelled, 1, "cancelar", "Cancelamento da demonstração.", ct);

        var filter = new RentalMaintenanceFilter(null, marker, null, From: today, To: today.AddDays(1));
        var initial = await service.DirectoryAsync(filter, ct);
        Assert.Equal(new(3, 1, 1, 0), initial.Counts);
        Assert.Equal(3, initial.Rows.Count);
        var dateOnly = await service.DirectoryAsync(filter with { To = today }, ct);
        Assert.Equal(new(1, 0, 1, 0), dateOnly.Counts);
        Assert.Equal(running, Assert.Single(dateOnly.Rows).Record.Id);
        var justPlanned = await service.DirectoryAsync(filter with { Status = RentalMaintenanceService.Planned }, ct);
        Assert.Equal(initial.Counts, justPlanned.Counts);
        var plannedRow = Assert.Single(justPlanned.Rows);
        Assert.Equal(planned, plannedRow.Record.Id);
        Assert.Equal(RentalMaintenanceService.Planned, plannedRow.Status);
        Assert.Equal(cancelled, Assert.Single((await service.DirectoryAsync(filter with { Status = RentalMaintenanceService.Cancelled }, ct)).Rows).Record.Id);
        var oneAsset = await service.DirectoryAsync(filter with { Asset = runningAsset }, ct);
        Assert.Equal(dateOnly.Counts, oneAsset.Counts);
        Assert.Equal(running, Assert.Single((await service.ListAsync(filter with { Search = oneAsset.Rows[0].Code.ToLowerInvariant() }, ct)).Rows).Record.Id);
        await Assert.ThrowsAsync<InvalidData>(() => service.DirectoryAsync(filter with { To = today.AddDays(-1) }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => service.ListAsync(filter with { Status = "inválida" }, ct));

        await service.ChangeAsync(running, 1, "liberar", "Reparo conferido no teste.", ct);
        var released = await service.DirectoryAsync(filter with { Status = RentalMaintenanceService.Released }, ct);
        Assert.Equal(new(3, 1, 0, 1), released.Counts);
        var releasedRow = Assert.Single(released.Rows);
        Assert.Equal(running, releasedRow.Record.Id);
        Assert.Equal(RentalMaintenanceService.Released, releasedRow.Status);

        for (var i = 0; i < RentalAvailability.PageSize; i++)
            db.RentalMaintenance.Add(new() { Id = Guid.NewGuid(), CompanyId = admin.CompanyId, BranchId = admin.BranchId,
                AssetId = runningAsset, ResponsibleId = admin.User.Id, Starts = today.AddDays(-2), ReleasedOn = today,
                Created = DateTimeOffset.UtcNow.AddDays(-2), Finished = DateTimeOffset.UtcNow, Reason = "Manutenção anterior " + marker });
        await db.SaveChangesAsync(ct);
        var history = await service.DirectoryAsync(filter with { From = null, To = null }, ct);
        Assert.Equal(new(RentalAvailability.PageSize + 3, 1, 0, RentalAvailability.PageSize + 1), history.Counts);
        Assert.True(history.More);
        var secondPage = await service.DirectoryAsync(filter with { From = null, To = null, Page = 2 }, ct);
        Assert.Equal(history.Counts, secondPage.Counts);
        Assert.Equal(3, secondPage.Rows.Count);
        Assert.False(secondPage.More);
        Assert.Empty(history.Rows.Select(row => row.Record.Id).Intersect(secondPage.Rows.Select(row => row.Record.Id)));
        Assert.Equal(3, (await service.DirectoryAsync(filter, ct)).Counts.Total);
        Assert.True(await db.Audit.AnyAsync(row => row.CompanyId == admin.CompanyId && row.BranchId == admin.BranchId
            && row.ActorId == admin.User.Id && row.Action == "locacao.manutencao_consultar", ct));

        var other = await company.AddBranchAsync("Filial fictícia das manutenções", "Belo Horizonte", ct);
        var otherAdmin = await SignIn(db, "admin", admin.CompanyId, other);
        var otherAudit = new AccessService(db, otherAdmin);
        var otherService = new RentalMaintenanceService(db, otherAdmin, otherAudit, new(db, otherAdmin, otherAudit, product), product);
        var outside = await otherService.DirectoryAsync(filter, ct);
        Assert.Empty(outside.Rows);
        Assert.Equal(new(0, 0, 0, 0), outside.Counts);

        Task<Guid> CreateAssetAsync(string suffix) => catalog.CreateAsync(new(marker + "-" + suffix, "Motor " + marker,
            "Equipamento fictício para manutenção", null, null), ct);
        RentalMaintenanceInput Input(Guid asset, DateOnly begins, DateOnly? expected) =>
            new(Guid.NewGuid(), asset, null, "Reparo " + marker, begins, expected, admin.User.Id, null);
    }
}
