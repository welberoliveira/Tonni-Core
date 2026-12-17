using System.Data;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task ClimateModelFavoritesScopeAndFilterCatalogAndEquipmentChoices()
    {
        var product = Products.Find("climatizacao")!;
        await using var db = Open(product.Slug);
        var ct = CancellationToken.None;
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        var technician = await SignIn(db, "tecnico");
        var admin = await SignIn(db, "admin", technician.CompanyId, technician.BranchId);
        var adminAssets = new ClimateAssets(db, admin, new AccessService(db, admin), product);
        var otherUnit = admin.Units.First(unit => unit.CompanyId == admin.CompanyId && unit.BranchId != admin.BranchId && unit.Active);
        var marker = Guid.NewGuid().ToString("N")[..8];
        const string resource = "modelos-equipamentos";
        var first = await adminAssets.SaveAsync(resource, null, new() { Name = "Modelo Alpha " + marker,
            Manufacturer = "Fabricante A " + marker, Kind = "Split", Capacity = 12000 }, ct);
        var second = await adminAssets.SaveAsync(resource, null, new() { Name = "Modelo Beta " + marker,
            Manufacturer = "Fabricante B " + marker, Kind = "Split", Capacity = 18000 }, ct);
        var firstForm = (await adminAssets.GetAsync(resource, first, ct)).Form;
        var secondForm = (await adminAssets.GetAsync(resource, second, ct)).Form;
        var filter = new ClimateModelQuery(Search: marker, FavoritesOnly: true, Status: "Todos", Size: 10, Page: 2);

        Assert.Empty((await adminAssets.ModelsPageAsync(filter, ct)).Rows);
        await adminAssets.SetModelFavoriteAsync(first, true, ct);
        await adminAssets.SetModelFavoriteAsync(first, true, ct);
        var myPage = await adminAssets.ModelsPageAsync(filter with { Manufacturer = firstForm.ManufacturerId, Type = firstForm.EquipmentTypeId }, ct);
        Assert.Equal((1, 0, 1, 1), (myPage.Active, myPage.Inactive, myPage.Index, myPage.Pages));
        Assert.Equal((first, true), (Assert.Single(myPage.Rows).Id, myPage.Rows[0].Favorite));
        Assert.Empty((await adminAssets.ModelsPageAsync(filter with { Manufacturer = secondForm.ManufacturerId }, ct)).Rows);
        Assert.True(Assert.Single(await adminAssets.ModelsAsync(ct), row => row.Id == first).Favorite);
        Assert.False(Assert.Single(await adminAssets.ModelsAsync(ct), row => row.Id == second).Favorite);
        Assert.Single(await db.Audit.AsNoTracking().Where(row => row.EntityId == first && row.ActorId == admin.User.Id
            && row.Action == "clima.modelo_favoritar").ToArrayAsync(ct));

        await SignIn(db, "tecnico", technician.CompanyId, technician.BranchId);
        var fieldAssets = new ClimateAssets(db, technician, new AccessService(db, technician), product);
        Assert.Empty((await fieldAssets.ModelsPageAsync(filter, ct)).Rows);
        await fieldAssets.SetModelFavoriteAsync(second, true, ct);
        Assert.Equal(second, Assert.Single((await fieldAssets.ModelsPageAsync(filter, ct)).Rows).Id);
        Assert.False((await fieldAssets.GetAsync(resource, first, ct)).Favorite);

        var outside = await SignIn(db, "admin", otherUnit.CompanyId, otherUnit.BranchId);
        var outsideAssets = new ClimateAssets(db, outside, new AccessService(db, outside), product);
        Assert.Empty((await outsideAssets.ModelsPageAsync(filter, ct)).Rows);
        await Assert.ThrowsAsync<MissingRecord>(() => outsideAssets.SetModelFavoriteAsync(first, true, ct));

        await SignIn(db, "admin", admin.CompanyId, admin.BranchId);
        Assert.False((await adminAssets.GetAsync(resource, second, ct)).Favorite);
        await adminAssets.SetActiveAsync(resource, first, false, firstForm.Version, ct);
        Assert.Equal(first, Assert.Single((await adminAssets.ModelsPageAsync(filter with { Status = "Arquivados" }, ct)).Rows).Id);
        Assert.DoesNotContain(await adminAssets.ModelsAsync(ct), option => option.Id == first);
        await adminAssets.SetActiveAsync(resource, first, true, firstForm.Version + 1, ct);
        Assert.True(Assert.Single(await adminAssets.ModelsAsync(ct), row => row.Id == first).Favorite);
        await adminAssets.SetModelFavoriteAsync(first, false, ct);
        await adminAssets.SetModelFavoriteAsync(first, false, ct);
        Assert.Empty((await adminAssets.ModelsPageAsync(filter, ct)).Rows);
        await adminAssets.SetActiveAsync(resource, first, false, firstForm.Version + 2, ct);
        await Assert.ThrowsAsync<InvalidData>(() => adminAssets.SetModelFavoriteAsync(first, true, ct));
        await transaction.RollbackAsync(ct);
    }
}

