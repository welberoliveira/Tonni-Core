using System.Data;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Infrastructure;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task ClimateOrderOpeningRetainsPlannedItemsWithoutChangingStockOrExposingPrices()
    {
        var product = Products.Find("climatizacao")!;
        await using var db = Open(product.Slug);
        var ct = CancellationToken.None;
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        var technician = await SignIn(db, "tecnico");
        var membership = await db.Memberships.SingleAsync(row => row.BranchId == technician.BranchId && row.AccountId == technician.User.Id, ct);
        membership.Permissions = membership.Permissions.Where(permission => permission != Permission.Finance).ToArray();
        await db.SaveChangesAsync(ct);
        var admin = await SignIn(db, "admin", technician.CompanyId, technician.BranchId);
        var fixture = await PrepareJointVisitAsync(db, product, admin, ct);
        var (work, intake, _, _) = ConfigureClimateOrderIntake(db, admin, product);
        var audit = new AccessService(db, admin);
        var services = new ClimateServiceCatalog(db, admin, audit, product);
        var inventory = new ClimateInventory(db, admin, audit, product);
        var serviceInput = new ClimateServiceCatalogInput(Guid.NewGuid(), 0, "Medição " + fixture.Unique, "Hora", 140.25m, true);
        var service = await services.SaveAsync(null, serviceInput, ct);
        var part = await inventory.SaveAsync(null, new(Guid.NewGuid(), "Junta " + fixture.Unique, "Almoxarifado fictício", "un",
            null, fixture.Client, null, 7m, 3m), ct);
        var serviceChoice = Assert.Single(await intake.ItemChoicesAsync(ct), item => item.Id == service);
        Assert.Equal(ClimateOpeningItems.Service, serviceChoice.Kind);
        Assert.Contains(await intake.ItemChoicesAsync(ct), item => item.Id == part && item.Kind == ClimateOpeningItems.Product);

        var due = ClimateAgenda.LocalDay(DateTimeOffset.UtcNow).AddDays(2);
        var fields = new ClimateOrderFields("Corretiva", "Normal", "Equipamento com vibração", "Nota interna", "Confirmar acesso ao local",
        [
            new(ClimateOpeningItems.Service, service, "Nome forjado", 2m, 140.25m),
            new(ClimateOpeningItems.Product, part, null, 1m, 10m),
            new(ClimateOpeningItems.Manual, null, "Visita adicional", 1m, 5m)
        ]);
        var input = new ClimateOrderIntakeInput(Guid.NewGuid(), "Itens fictícios " + fixture.Unique, fixture.Client, technician.User.Id, due,
            fixture.Place, null, fixture.Assets[0], null, fields);
        await Assert.ThrowsAsync<InvalidData>(() => intake.CreateAsync(input with
        {
            Fields = fields with { Items = [new(ClimateOpeningItems.Product, part, null, 1.5m, 10m)] }
        }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => intake.CreateAsync(input with
        {
            Fields = fields with { Items = [new(ClimateOpeningItems.Service, Guid.NewGuid(), null, 1m, 10m)] }
        }, ct));
        Assert.False(await db.ClimateOrderOpenings.AnyAsync(row => row.OperationId == input.Operation, ct));
        var order = await intake.CreateAsync(input, ct);
        Assert.Equal(order, await intake.CreateAsync(input, ct));
        var saved = await work.GetAsync(order, false, ct);
        var opening = Assert.IsType<ClimateOrderDescription>(saved.ClimateOpening);
        Assert.Equal("Confirmar acesso ao local", opening.CustomerNotes);
        Assert.Equal("Nota interna", opening.Notes);
        Assert.Equal(serviceInput.Name, opening.Items![0].Description);
        Assert.Equal(295.5m, opening.Items.Sum(item => item.Total));
        Assert.Equal(3m, await db.ClimateParts.Where(row => row.Id == part).Select(row => row.Balance).SingleAsync(ct));

        await services.SaveAsync(service, serviceInput with { Operation = Guid.NewGuid(), Version = 1, Name = "Serviço desativado", Active = false }, ct);
        var edit = new EditWork(input.Title, input.Client, input.Assigned, due, saved.Order.Version, ClimateFields: fields with
        {
            CustomerNotes = "Entrada pela portaria", Items = [fields.Items![0] with { Quantity = 3m }, fields.Items[1]]
        });
        await work.EditAsync(order, edit, ct);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => work.EditAsync(order, edit, ct));
        var changed = await work.GetAsync(order, false, ct);
        Assert.Equal(2, changed.ClimateOpening!.Items!.Count);
        Assert.Equal(serviceInput.Name, changed.ClimateOpening.Items[0].Description);
        Assert.Equal(3m, changed.ClimateOpening.Items[0].Quantity);
        Assert.Equal("Entrada pela portaria", changed.ClimateOpening.CustomerNotes);

        technician = await SignIn(db, "tecnico", technician.CompanyId, technician.BranchId);
        var (techWork, techIntake, _, _) = ConfigureClimateOrderIntake(db, technician, product);
        Assert.Empty(await techIntake.ItemChoicesAsync(ct));
        var technicalView = (await techWork.GetAsync(order, false, ct)).ClimateOpening!;
        Assert.All(technicalView.Items!, item => Assert.Null(item.UnitPrice));
        Assert.DoesNotContain("140.25", JsonSerializer.Serialize(technicalView));
        await Assert.ThrowsAsync<AccessDenied>(() => techIntake.CreateAsync(input with { Operation = Guid.NewGuid(), Assigned = null }, ct));

        var outside = admin.Units.First(row => row.BranchId != admin.BranchId && row.Administrator);
        var other = await SignIn(db, "admin", outside.CompanyId, outside.BranchId);
        var (otherWork, otherIntake, _, _) = ConfigureClimateOrderIntake(db, other, product);
        Assert.DoesNotContain(await otherIntake.ItemChoicesAsync(ct), item => item.Id == part || item.Id == service);
        await Assert.ThrowsAsync<MissingRecord>(() => otherWork.GetAsync(order, false, ct));
        await transaction.RollbackAsync(ct);
    }
}
