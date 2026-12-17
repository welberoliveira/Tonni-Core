using System.Data;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task ClimateCustomerStockRegistrationReusesTheProductWithoutConsumingTheOriginalStock()
    {
        var product = Products.Find("climatizacao")!;
        await using var db = Open(product.Slug);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var technician = await SignIn(db, "tecnico");
        var admin = await SignIn(db, "admin", technician.CompanyId, technician.BranchId);
        var audit = new AccessService(db, admin);
        var company = new CompanyService(db, admin, audit);
        var inventory = new ClimateInventory(db, admin, audit, product);
        var client = await company.AddClientAsync(new("Cliente da entrada " + Guid.NewGuid(), null, "Rua fictícia", "", ""), ct);
        var other = await company.AddClientAsync(new("Outro cliente " + Guid.NewGuid(), null, "Rua fictícia", "", ""), ct);
        var sourceId = await inventory.SaveAsync(null, new(Guid.NewGuid(), "Cabo do catálogo", "Almoxarifado geral", "m",
            "Fornecedor fictício", null, null, 4m, Opening: 10, OpeningNote: "Compra inicial"), ct);
        var unrelated = await inventory.SaveAsync(null, new(Guid.NewGuid(), "Cabo privado", "Local de outro cliente", "m",
            null, other, null, 3m, Opening: 5), ct);
        db.ClimatePlaces.Add(new ClimatePlace
        {
            BranchId = admin.BranchId, CompanyId = admin.CompanyId, ClientUnitId = client, Name = "Depósito A"
        });
        await db.SaveChangesAsync(ct);

        var source = await inventory.GetAsync(sourceId, ct);
        var options = await inventory.RegistrationOptionsAsync(client, ct);
        Assert.Contains(options.Products, row => row.Id == sourceId);
        Assert.DoesNotContain(options.Products, row => row.Id == unrelated);
        Assert.Equal(new[] { "Depósito A" }, options.Locations);
        var input = new ClimatePartInput(Guid.NewGuid(), "", "Depósito A", "un", null, client, null, 8.5m, Opening: 2.125m,
            ProductSource: sourceId, SourceVersion: source.Version, OpeningNote: " Remessa fictícia ");

        await Assert.ThrowsAsync<MissingRecord>(() => inventory.SaveAsync(null, input with { ProductSource = unrelated }, ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => inventory.SaveAsync(null, input with { SourceVersion = source.Version + 1 }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => inventory.SaveAsync(null, input with { Opening = 0 }, ct));
        var positionId = await inventory.SaveAsync(null, input, ct);
        Assert.Equal(positionId, await inventory.SaveAsync(null, input with { OpeningNote = "Remessa fictícia" }, ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => inventory.SaveAsync(null, input with { OpeningNote = "Outra remessa" }, ct));
        var position = await inventory.GetAsync(positionId, ct);
        Assert.Equal((sourceId, client, "Cabo do catálogo", "Fornecedor fictício", "m", 2.125m, 8.5m),
            (position.ProductSourceId, position.ClientId, position.Name, position.Supplier, position.Unit, position.Balance, position.UnitCost));
        var entry = Assert.Single(await inventory.HistoryAsync(positionId, null, 1, ct));
        Assert.Equal((input.Operation, "Saldo inicial", "Depósito A", 2.125m, 8.5m, "Remessa fictícia"),
            (entry.Id, entry.Kind, entry.Location, entry.Quantity, entry.UnitCost, entry.Note));

        var repeat = input with { Operation = Guid.NewGuid(), Opening = 3m, UnitCost = 0m, ProductSource = positionId,
            SourceVersion = position.Version, OpeningNote = "Reposição" };
        Assert.Equal(positionId, await inventory.SaveAsync(null, repeat, ct));
        Assert.Equal(positionId, await inventory.SaveAsync(null, repeat, ct));
        var updated = await inventory.GetAsync(positionId, ct);
        Assert.Equal((5.125m, 8.5m), (updated.Balance, updated.UnitCost));
        var receipt = Assert.Single(await inventory.HistoryAsync(positionId, null, 1, ct), row => row.Id == repeat.Operation);
        Assert.Equal(("Entrada", 3m, 0m, "Reposição"), (receipt.Kind, receipt.Quantity, receipt.UnitCost, receipt.Note));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => inventory.MoveAsync(positionId, new(repeat.Operation, "Entrada", 3m,
            "Reposição", updated.Version), ct));

        var secondPositionId = await inventory.SaveAsync(null, input with { Operation = Guid.NewGuid(), Location = "Depósito B",
            UnitCost = null, OpeningNote = null }, ct);
        Assert.NotEqual(positionId, secondPositionId);
        var secondPosition = await inventory.GetAsync(secondPositionId, ct);
        Assert.Equal(4m, secondPosition.UnitCost);
        await Assert.ThrowsAsync<InvalidData>(() => inventory.SaveAsync(secondPositionId,
            new(Guid.NewGuid(), secondPosition.Name, "Depósito A", secondPosition.Unit, secondPosition.Supplier, client, null,
                secondPosition.UnitCost, Version: secondPosition.Version), ct));
        Assert.Equal(10m, (await inventory.GetAsync(sourceId, ct)).Balance);
        Assert.Equal("Compra inicial", Assert.Single(await inventory.HistoryAsync(sourceId, null, 1, ct)).Note);
        Assert.Contains("Depósito B", (await inventory.RegistrationOptionsAsync(client, ct)).Locations);

        var field = new ClimateInventory(db, technician, new(db, technician), product);
        await Assert.ThrowsAsync<AccessDenied>(() => field.RegistrationOptionsAsync(client, ct));
        await Assert.ThrowsAsync<AccessDenied>(() => field.SaveAsync(null, input, ct));
        var elsewhere = admin.Units.First(unit => unit.Administrator && unit.Active && unit.Can(Permission.Operations) && unit.BranchId != admin.BranchId);
        var outsider = await SignIn(db, "admin", elsewhere.CompanyId, elsewhere.BranchId);
        var outside = new ClimateInventory(db, outsider, new(db, outsider), product);
        await Assert.ThrowsAsync<MissingRecord>(() => outside.RegistrationOptionsAsync(client, ct));
        await Assert.ThrowsAsync<MissingRecord>(() => outside.SaveAsync(null, input, ct));

        var membership = await db.Memberships.SingleAsync(row => row.CompanyId == admin.CompanyId && row.BranchId == admin.BranchId
            && row.AccountId == admin.User.Id, ct);
        membership.Permissions = membership.Permissions.Where(permission => permission != Permission.Finance).ToArray();
        await db.SaveChangesAsync(ct);
        var limited = await SignIn(db, "admin", admin.CompanyId, admin.BranchId);
        var limitedInventory = new ClimateInventory(db, limited, new(db, limited), product);
        Assert.All((await limitedInventory.RegistrationOptionsAsync(client, ct)).Products, row => Assert.Null(row.UnitCost));
        await Assert.ThrowsAsync<AccessDenied>(() => limitedInventory.SaveAsync(null, input with { Operation = Guid.NewGuid() }, ct));
        var inherited = input with { Operation = Guid.NewGuid(), UnitCost = null, Location = "Depósito C", OpeningNote = null };
        await limitedInventory.SaveAsync(null, inherited, ct);
        Assert.Equal(4m, (await db.ClimateStockMovements.AsNoTracking().SingleAsync(row => row.Id == inherited.Operation, ct)).UnitCost);
        await transaction.RollbackAsync(ct);
    }
}
