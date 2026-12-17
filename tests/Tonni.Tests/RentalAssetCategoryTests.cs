using System.Data;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task RentalCategoriesKeepAssignedEquipmentThroughRenamesAndRejectNewArchivedAssignments()
    {
        var product = Products.Find("locacao")!;
        await using var db = Open(product.Slug);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var admin = await SignIn(db, "admin");
        var audit = new AccessService(db, admin);
        var categories = new RentalAssetCategories(db, admin, audit, product);
        var catalog = new CatalogService(db, admin, audit, product);
        var assets = new RentalAssets(db, admin, audit, product, catalog, new(null, 0, false));
        var tag = Guid.NewGuid().ToString("N")[..8];
        var input = new RentalAssetCategoryInput("Ferramentas " + tag, "Categoria fictícia", Operation: Guid.NewGuid());
        var id = await categories.SaveAsync(null, input, ct);
        Assert.Equal(id, await categories.SaveAsync(null, input, ct));
        await Assert.ThrowsAsync<InvalidData>(() => categories.SaveAsync(null, input with { Operation = Guid.NewGuid() }, ct));
        var equipmentInput = new RentalAssetInput($"AC-{tag.ToUpperInvariant()}", "Equipamento fictício", input.Name, null, 1);
        var equipment = Assert.Single(await assets.SaveAsync(null, equipmentInput, null, ct));
        Assert.Equal(1, (await categories.ReadAsync(id, ct)).Assets);

        var renamed = "Instrumentos " + tag;
        await categories.SaveAsync(id, input with { Name = renamed, Version = 1 }, ct);
        db.ChangeTracker.Clear();
        Assert.Equal(renamed, (await assets.GetAsync(equipment, ct)).Category);
        Assert.Empty(await assets.ListAsync(null, input.Name, null, false, 0, 10, ct));
        Assert.Equal(equipment, Assert.Single(await assets.ListAsync(null, renamed, null, false, 0, 10, ct)).Item.Id);
        var availability = new RentalAvailability(db, admin, product);
        Assert.Equal(1, (await availability.ReadAsync(new(null, renamed, null, null), ct)).Available);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => assets.SaveAsync(equipment, equipmentInput with { Version = 1 }, null, ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => categories.SetActiveAsync(id, 1, false, ct));
        await categories.SetActiveAsync(id, 2, false, ct);
        Assert.DoesNotContain(renamed, await assets.CategoriesAsync(ct));
        Assert.Equal(id, Assert.Single((await categories.ListAsync(tag, true, 1, 10, ct)).Rows).Id);
        await Assert.ThrowsAsync<InvalidData>(() => assets.SaveAsync(null, equipmentInput with { Code = "NOVO-" + tag, Category = renamed }, null, ct));
        await assets.SaveAsync(equipment, equipmentInput with { Category = renamed, Version = 2, Notes = "Mantém a categoria anterior." }, null, ct);
        Assert.Equal(renamed, (await assets.GetAsync(equipment, ct)).Category);
        await categories.SetActiveAsync(id, 3, true, ct);
        Assert.Contains(renamed, await assets.CategoriesAsync(ct));

        var technician = await SignIn(db, "tecnico");
        var restricted = new RentalAssetCategories(db, technician, new(db, technician), product);
        await Assert.ThrowsAsync<AccessDenied>(() => restricted.ReadAsync(id, ct));
        var otherBranch = admin.Units.First(unit => unit.CompanyId == admin.CompanyId && unit.BranchId != admin.BranchId);
        var branchAdmin = await SignIn(db, "admin", otherBranch.CompanyId, otherBranch.BranchId);
        var other = new RentalAssetCategories(db, branchAdmin, new(db, branchAdmin), product);
        await Assert.ThrowsAsync<MissingRecord>(() => other.ReadAsync(id, ct));
        var independent = await other.SaveAsync(null, input with { Name = renamed, Operation = Guid.NewGuid() }, ct);
        Assert.Equal(0, (await other.ReadAsync(independent, ct)).Assets);
        await transaction.RollbackAsync(ct);
    }
}
