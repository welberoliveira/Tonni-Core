using System.Data;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task ClimateCustomerStockShowsBalancesByLocationAndOnlyTheClientsMovements()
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
        var stamp = Guid.NewGuid().ToString("N")[..8];
        var client = await company.AddClientAsync(new("Estoque cliente " + stamp, null, "Rua fictícia, 1", "", ""), ct);
        var unrelated = await company.AddClientAsync(new("Outro cliente " + stamp, null, "Rua fictícia, 2", "", ""), ct);
        Task<Guid> Save(Guid? owner, string name, string location, decimal opening) =>
            inventory.SaveAsync(null, new(Guid.NewGuid(), name + " " + stamp, location, "un", null, owner, null, 4m, Opening: opening), ct);

        var later = await Save(client, "Abraçadeira", "Z - Depósito", 3);
        var earlier = await Save(client, "Vedação", "A - Loja", 2);
        var shared = await Save(null, "Vedação geral", "A - Loja", 7);
        var outside = await Save(unrelated, "Vedação de outro cliente", "A - Loja", 5);
        var earlierStock = await inventory.GetAsync(earlier, ct);
        var addition = await inventory.MoveAsync(earlier, new(Guid.NewGuid(), "Entrada", 1, "Reposição de teste", earlierStock.Version), ct);

        var parts = await inventory.ListAsync(stamp, client, null, false, 1, ct);
        Assert.Collection(parts, row => { Assert.Equal(earlier, row.Id); Assert.Equal(3m, row.Balance); },
            row => { Assert.Equal(later, row.Id); Assert.Equal(3m, row.Balance); });
        var history = await inventory.HistoryAsync(null, null, 1, ct, client);
        Assert.Equal(3, history.Count);
        Assert.DoesNotContain(history, row => row.PartId == outside || row.PartId == shared);
        var movement = Assert.Single(history, row => row.Id == addition);
        Assert.Equal("A - Loja", movement.Location);
        Assert.Equal("Entrada", movement.Kind);
        Assert.Equal(1m, movement.Quantity);
        Assert.Equal(3m, movement.Balance);
        Assert.Equal(admin.User.Name, movement.Actor);
        Assert.Equal(4m, movement.UnitCost);
        Assert.Empty(await inventory.HistoryAsync(outside, null, 1, ct, client));

        technician = await SignIn(db, "tecnico", admin.CompanyId, admin.BranchId);
        var technicianInventory = new ClimateInventory(db, technician, new AccessService(db, technician), product);
        Assert.All(await technicianInventory.HistoryAsync(null, null, 1, ct, client), row => Assert.Null(row.UnitCost));

        var other = admin.Units.First(row => row.Active && row.BranchId != admin.BranchId);
        var outsider = await SignIn(db, "admin", other.CompanyId, other.BranchId);
        var outsiderInventory = new ClimateInventory(db, outsider, new AccessService(db, outsider), product);
        await Assert.ThrowsAsync<MissingRecord>(() => outsiderInventory.ListAsync(null, client, null, false, 1, ct));
        await Assert.ThrowsAsync<MissingRecord>(() => outsiderInventory.HistoryAsync(null, null, 1, ct, client));
        await transaction.RollbackAsync(ct);
    }
}
