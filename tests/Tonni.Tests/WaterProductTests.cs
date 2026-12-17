using System.Data;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task WaterProductProfileKeepsStockHistoryAndFollowsBranchScope()
    {
        var product = Products.Find("agua-e-gas")!;
        await using var db = Open(product.Slug);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var access = await SignIn(db, "admin");
        var audit = new AccessService(db, access);
        var catalog = new CatalogService(db, access, audit, product);
        var inventory = new WaterInventory(db, access, audit, product);
        var counter = new WaterCounterSales(db, access, audit, inventory, new(db, access, audit, inventory));
        var code = "QA-PROD-" + Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();
        var name = "Água fictícia";
        var profile = new WaterProductInput("Água", "Galão retornável", "20 L", 5);
        var input = new CatalogInput(code, name, null, 8, 18m);

        await Assert.ThrowsAsync<InvalidData>(() => catalog.CreateAsync(input with { WaterProduct = profile with { Packaging = null } }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => catalog.CreateAsync(input with { WaterProduct = profile with { Category = "Outros" } }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => catalog.CreateAsync(input with { WaterProduct = profile with { MinimumStock = -1 } }, ct));
        Assert.Empty(await catalog.ListAsync(code, false, 0, 20, ct));
        var registered = await catalog.CreateAsync(input with { Code = code + "-N", WaterProduct = profile }, ct);
        Assert.Equal("20 L", (await catalog.GetAsync(registered, ct)).Capacity);

        var id = await catalog.CreateAsync(input, ct);
        var legacy = await catalog.GetAsync(id, ct);
        Assert.Null(legacy.Category);
        Assert.Null(legacy.MinimumStock);
        Assert.Empty(await catalog.ListAsync(code, false, 0, 20, ct, belowMinimum: true));
        await catalog.EditAsync(id, new(name, null, 8, 19.5m, legacy.Version, profile), ct);
        var current = await catalog.GetAsync(id, ct);
        Assert.Equal(id, current.Id);
        Assert.Equal("Água", current.Category);
        Assert.Equal("Galão retornável", current.Packaging);
        Assert.Equal("20 L", current.Capacity);
        Assert.Equal(5, current.MinimumStock);
        Assert.Equal(2, (await catalog.ListAsync("galão retornável", false, 0, 100, ct, "Água"))
            .Count(item => item.Id == id || item.Id == registered));
        Assert.Equal(19.5m, (await counter.PreviewAsync(new(Guid.NewGuid(), id, null, 1, null, "Dinheiro", null), ct)).UnitPrice);

        var adjustment = new WaterAdjustmentInput(Guid.NewGuid(), id, WaterInventory.Decrease, 3, WaterPricing.Today, "Conferência fictícia");
        var preview = await inventory.PreviewAsync(adjustment, ct);
        await inventory.AdjustAsync(adjustment with { Confirmation = preview.Signature }, ct);
        Assert.Empty(await catalog.ListAsync(code, false, 0, 20, ct, "Água", true));
        var stale = new EditCatalog(name, null, 8, 19.5m, current.Version, profile);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => catalog.EditAsync(id, stale, ct));
        adjustment = adjustment with { Operation = Guid.NewGuid(), Quantity = 1 };
        preview = await inventory.PreviewAsync(adjustment, ct);
        await inventory.AdjustAsync(adjustment with { Confirmation = preview.Signature }, ct);
        var lowStock = Assert.Single(await catalog.ListAsync(code, false, 0, 20, ct, "Água", true));
        Assert.Equal(4, lowStock.Balance);
        Assert.Equal(id, lowStock.Id);
        Assert.Single((await inventory.ListAsync(new(id, null, null, null, WaterInventory.Opening, null, null, null), 1, ct)).Items);
        await catalog.EditAsync(id, new(name, null, 4, 20m, lowStock.Version), ct);
        var updated = await catalog.GetAsync(id, ct);
        Assert.Equal(5, updated.MinimumStock);
        await catalog.SetActiveAsync(id, false, updated.Version, ct);
        Assert.Empty(await catalog.ListAsync(code, false, 0, 20, ct, "Água", true));
        var archived = Assert.Single(await catalog.ListAsync(code, true, 0, 20, ct, "Água"));
        await catalog.SetActiveAsync(id, true, archived.Version, ct);
        Assert.Equal(id, Assert.Single(await catalog.ListAsync(code, false, 0, 20, ct, "Água", true)).Id);

        var branch = access.Units.First(unit => unit.CompanyId == access.CompanyId && unit.Active && unit.BranchId != access.BranchId);
        var outside = await SignIn(db, "admin", branch.CompanyId, branch.BranchId);
        var other = new CatalogService(db, outside, new(db, outside), product);
        Assert.Empty(await other.ListAsync(code, false, 0, 20, ct));
        await Assert.ThrowsAsync<MissingRecord>(() => other.GetAsync(id, ct));
        await Assert.ThrowsAsync<MissingRecord>(() => other.EditAsync(id, stale, ct));
    }
}
