using System.Data;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task ClimateCustomerWithdrawalPreservesTheLocationCostAndScopeOnReplay()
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
        var costs = new ClimateCosts(db, admin, audit, product);
        var stamp = Guid.NewGuid().ToString("N")[..8];
        var client = await company.AddClientAsync(new("Cliente da baixa " + stamp, null, "Rua fictícia", "", ""), ct);
        var other = await company.AddClientAsync(new("Outro cliente " + stamp, null, "Rua fictícia", "", ""), ct);
        var piece = await PartAsync(client, "Depósito A", "m", 4.25m);
        var sibling = await PartAsync(client, "Depósito B", "un", 8m);
        var unrelated = await PartAsync(other, "Depósito A", "m", 9m);
        var general = await PartAsync(null, "Depósito A", "m", 10m);
        var withoutStock = await company.AddClientAsync(new("Cliente sem estoque " + stamp, null, "", "", ""), ct);
        var choices = await inventory.WithdrawalClientsAsync(ct);
        Assert.Contains(choices, row => row.Id == client);
        Assert.Contains(choices, row => row.Id == other);
        Assert.DoesNotContain(choices, row => row.Id == withoutStock);

        var options = await inventory.WithdrawalOptionsAsync(client, ct);
        Assert.Equal(new[] { piece, sibling }.Order(), options.Parts.Select(row => row.Id).Order());
        Assert.Equal("Cliente da baixa " + stamp, options.Client);
        var stock = await inventory.GetAsync(piece, ct);
        var input = new ClimateCustomerWithdrawalInput(Guid.NewGuid(), piece, "Depósito A", 1.125m, 12.34m, " Retirada fictícia ", stock.Version);
        await Assert.ThrowsAsync<MissingRecord>(() => inventory.WithdrawAsync(client, input with { Part = unrelated }, ct));
        await Assert.ThrowsAsync<MissingRecord>(() => inventory.WithdrawAsync(client, input with { Part = general }, ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => inventory.WithdrawAsync(client, input with { Location = "Depósito B" }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => inventory.WithdrawAsync(client, input with { Quantity = 9 }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => inventory.WithdrawAsync(client, input with { Part = sibling, Location = "Depósito B", Quantity = 0.5m }, ct));
        Assert.Equal(4.25m, (await inventory.GetAsync(piece, ct)).Balance);

        var id = await inventory.WithdrawAsync(client, input, ct);
        Assert.Equal(input.Operation, id);
        Assert.Equal(id, await inventory.WithdrawAsync(client, input with { Note = "Retirada fictícia" }, ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => inventory.WithdrawAsync(client, input with { UnitCost = null }, ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => inventory.WithdrawAsync(client, input with { Quantity = 2 }, ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => inventory.MoveAsync(piece,
            new(id, ClimateInventory.ManualWithdrawal, 1.125m, "Retirada fictícia", stock.Version), ct));

        var updated = await inventory.GetAsync(piece, ct);
        Assert.Equal(3.125m, updated.Balance);
        Assert.Equal(4m, updated.UnitCost);
        Assert.Equal(8m, (await inventory.GetAsync(sibling, ct)).Balance);
        var movement = Assert.Single(await inventory.HistoryAsync(null, null, 1, ct, client), row => row.Id == id);
        Assert.Equal(("Depósito A", true, -1.125m, 3.125m, 12.34m, "Retirada fictícia"),
            (movement.Location, movement.LocationRecorded, movement.Quantity, movement.Balance, movement.UnitCost, movement.Note));
        await inventory.SaveAsync(piece, new(Guid.NewGuid(), stock.Name, "Depósito C", "m", null, client, null, 9m, Version: updated.Version), ct);
        Assert.Equal(id, await inventory.WithdrawAsync(client, input, ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => inventory.WithdrawAsync(client, input with { Operation = Guid.NewGuid() }, ct));
        var afterMove = await inventory.HistoryAsync(piece, null, 1, ct);
        Assert.All(afterMove, row => Assert.Equal("Depósito A", row.Location));
        Assert.Equal("Depósito C", (await inventory.GetAsync(piece, ct)).Location);

        var zero = await inventory.WithdrawAsync(client, input with { Operation = Guid.NewGuid(), Part = sibling, Location = "Depósito B",
            Quantity = 1, UnitCost = 0m, Note = null }, ct);
        Assert.Equal(0m, Assert.Single(await inventory.HistoryAsync(sibling, null, 1, ct), row => row.Id == zero).UnitCost);
        var day = ClimateCosts.Today;
        var filter = ClimateCosts.Filter(day, day, ClimateCosts.Materials, null, null, stock.Code, false);
        var report = await costs.ReportAsync(filter, null, true, ct);
        Assert.Equal(13.88m, Assert.Single(report.Lines, row => row.Id == id).Amount);

        var field = await SignIn(db, "tecnico", admin.CompanyId, admin.BranchId);
        var fieldInventory = new ClimateInventory(db, field, new(db, field), product);
        await Assert.ThrowsAsync<AccessDenied>(() => fieldInventory.WithdrawAsync(client, input, ct));
        await Assert.ThrowsAsync<AccessDenied>(() => fieldInventory.WithdrawalClientsAsync(ct));
        Assert.All(await fieldInventory.HistoryAsync(null, null, 1, ct, client), row => Assert.Null(row.UnitCost));

        var elsewhere = admin.Units.First(unit => unit.Administrator && unit.Active && unit.Can(Permission.Operations) && unit.BranchId != admin.BranchId);
        var outsider = await SignIn(db, "admin", elsewhere.CompanyId, elsewhere.BranchId);
        var outsideInventory = new ClimateInventory(db, outsider, new(db, outsider), product);
        await Assert.ThrowsAsync<MissingRecord>(() => outsideInventory.WithdrawalOptionsAsync(client, ct));
        Assert.DoesNotContain(await outsideInventory.WithdrawalClientsAsync(ct), row => row.Id == client);
        await Assert.ThrowsAsync<MissingRecord>(() => outsideInventory.WithdrawAsync(client, input, ct));

        admin = await SignIn(db, "admin", admin.CompanyId, admin.BranchId);
        var membership = await db.Memberships.SingleAsync(row => row.CompanyId == admin.CompanyId && row.BranchId == admin.BranchId
            && row.AccountId == admin.User.Id, ct);
        membership.Permissions = membership.Permissions.Where(permission => permission != Permission.Finance).ToArray();
        await db.SaveChangesAsync(ct);
        var limited = await SignIn(db, "admin", admin.CompanyId, admin.BranchId);
        var limitedInventory = new ClimateInventory(db, limited, new(db, limited), product);
        Assert.All((await limitedInventory.WithdrawalOptionsAsync(client, ct)).Parts, row => Assert.Null(row.UnitCost));
        var current = await limitedInventory.GetAsync(piece, ct);
        var defaultCost = input with { Operation = Guid.NewGuid(), Location = "Depósito C", Quantity = 1, Version = current.Version };
        await Assert.ThrowsAsync<AccessDenied>(() => limitedInventory.WithdrawAsync(client, defaultCost, ct));
        var fallback = await limitedInventory.WithdrawAsync(client, defaultCost with { UnitCost = null, Note = null }, ct);
        Assert.Equal(9m, (await db.ClimateStockMovements.AsNoTracking().SingleAsync(row => row.Id == fallback, ct)).UnitCost);
        await transaction.RollbackAsync(ct);

        Task<Guid> PartAsync(Guid? owner, string location, string unit, decimal amount) =>
            inventory.SaveAsync(null, new(Guid.NewGuid(), "Peça fictícia " + stamp, location, unit, null, owner, null, 4m, Opening: amount), ct);
    }
}