using System.Data;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task SecurityClientEquipmentRegistrationGroupsInstallationsAndRollsBackInvalidRows()
    {
        var product = Products.Find("seguranca")!;
        await using var db = Open(product.Slug);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var actor = await SignIn(db, "admin");
        var audit = new AccessService(db, actor);
        var clients = new CompanyService(db, actor, audit);
        var operations = new SecurityOperations(db, actor, audit, new WorkService(db, actor, audit, product), product);
        var assets = new SecurityAssets(db, actor, audit, operations);
        var registration = new SecurityClientEquipmentRegistration(db, actor, audit, clients, operations, assets);
        var stamp = Guid.NewGuid().ToString("N")[..8];
        var name = "Cliente com equipamentos fictícios " + stamp;
        var client = new ClientInput(name, null, "", "", "", InitialAddress:
            new(Street: "Rua fictícia", Number: "15", Complement: "Sala A", City: "Belo Horizonte", State: "MG"));
        var camera = new SecurityAssetInput(Guid.Empty, Guid.Empty, "Câmera fictícia", "T-A-" + stamp, 4,
            "IP", null, null, null, null, Specifications: new(Manufacturer: "Fabricante fictício", ConnectedPoints: 2));
        var second = new SecurityInitialEquipment(camera with { Name = "Gravador fictício", Serial = "T-B-" + stamp, Active = false }, "CFTV");
        var third = new SecurityInitialEquipment(camera with { Name = "Central fictícia", Serial = "T-C-" + stamp }, "Alarme",
            new("30000-001", "Avenida fictícia", "40", City: "Contagem", State: "MG"));
        var request = new SecurityClientRegistrationInput(Guid.NewGuid(), client, [new(camera, "CFTV"), second, third]);

        var invalid = request with { Equipment = [request.Equipment[0], second with { Asset = second.Asset with { Channels = 0 } }] };
        var error = await Assert.ThrowsAsync<InvalidData>(() => registration.RegisterAsync(invalid, ct));
        Assert.Contains("Equipamento 2", error.Message);
        Assert.Empty(await clients.SecurityClientsAsync(new(Name: name), 0, 5, ct));
        Assert.Empty(await db.SecurityAssets.Where(row => row.Serial == camera.Serial).ToListAsync(ct));
        Assert.False(await db.Audit.AnyAsync(row => row.EntityId == request.OperationId, ct));

        var result = await registration.RegisterAsync(request, ct);
        Assert.Equal(3, result.EquipmentIds.Length);
        var equipment = await assets.ListAsync(new(ClientUnitId: result.ClientId, Active: null), 0, 10, ct);
        var primary = Assert.Single(equipment, row => row.Asset.Id == result.EquipmentIds[0]);
        var secondary = Assert.Single(equipment, row => row.Asset.Id == result.EquipmentIds[1]);
        var alarm = Assert.Single(equipment, row => row.Asset.Id == result.EquipmentIds[2]);
        Assert.Equal(primary.Asset.SystemId, secondary.Asset.SystemId);
        Assert.Equal(primary.Asset.SiteId, secondary.Asset.SiteId);
        Assert.Equal("Sala A", primary.AddressDetails!.Complement);
        Assert.Empty(primary.AddressDetails.PostalCode!);
        Assert.NotEqual(primary.Asset.SiteId, alarm.Asset.SiteId);
        Assert.Equal(("Contagem", "Alarme"), (alarm.AddressDetails!.City, alarm.System));
        Assert.False(secondary.Asset.Active);
        Assert.Equal("Fabricante fictício", primary.Asset.Manufacturer);
        Assert.Equal(2, await db.SecuritySites.CountAsync(row => row.ClientUnitId == result.ClientId, ct));

        var repeated = await registration.RegisterAsync(request, ct);
        Assert.Equal(result.ClientId, repeated.ClientId);
        Assert.Equal(result.EquipmentIds, repeated.EquipmentIds);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => registration.RegisterAsync(request with { Equipment = [third] }, ct));
        Assert.Single(await db.Audit.Where(row => row.EntityId == request.OperationId).ToListAsync(ct));
        Assert.Equal(3, (await assets.ListAsync(new(ClientUnitId: result.ClientId, Active: null), 0, 10, ct)).Count);

        await transaction.RollbackAsync(ct);
    }
}
