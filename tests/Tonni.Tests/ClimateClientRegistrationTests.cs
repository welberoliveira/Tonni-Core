using System.Data;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task ClimateClientRegistrationCreatesTheReviewedSitesAndEquipmentExactlyOnce()
    {
        var product = Products.Find("climatizacao")!;
        await using var db = Open(product.Slug);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var admin = await SignIn(db, "admin");
        var scope = new AccessService(db, admin);
        var clients = new CompanyService(db, admin, scope);
        var addresses = new ClientDirectory(db, admin, scope);
        var assets = new ClimateAssets(db, admin, scope, product);
        var keys = new EphemeralDataProtectionProvider();
        var service = new ClimateClientRegistration(db, admin, scope, clients, addresses, assets, product, keys);
        var stamp = Guid.NewGuid().ToString("N")[..10];
        var brand = $"Fabricante fictício {stamp}";
        var address = new ClimateInitialAddress("30130010", "Rua fictícia", "15", "Sala 4", "Centro", "Belo Horizonte", "mg");
        var input = new ClimateInitialClientInput(Guid.NewGuid(), new("Cliente FR inicial " + stamp, null, "", "(31) 3333-0000", "clima@example.invalid"),
            address, "Local inicial", "Observação fictícia", [
                new(null, brand, "Split", null, "Escritório", 12000, null, null, 2),
                new(null, brand, "Expositor " + stamp, "Expositor frio", null, null, -5.5m, 2m)
            ]);
        var review = await service.PreviewAsync(input, ct);
        Assert.Equal((3, 2, "Local inicial"), (review.EquipmentCount, review.RoomCount, review.Site));
        Assert.Contains("30130-010", review.Reference);
        Assert.Contains("Sala 4", review.Reference);
        Assert.Empty(await clients.ClientsAsync(stamp, 0, 10, ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => service.SaveAsync(new(input with { SiteName = "Outro local" }, review.Confirmation), ct));

        var saved = await service.SaveAsync(new(input, review.Confirmation), ct);
        Assert.Equal(saved, await service.SaveAsync(new(input, review.Confirmation), ct));
        Assert.Equal(3, saved.EquipmentCount);
        var place = await assets.GetAsync("locais", saved.SiteId!.Value, ct);
        Assert.Equal((saved.ClientId, "Belo Horizonte", "MG", "Observação fictícia"),
            (place.Form.ParentId, place.Form.City, place.Form.State, place.Form.Place?.Observation));
        Assert.Equal(("30130-010", "Sala 4"), (place.Form.Place?.PostalCode, place.Form.Place?.Complement));
        var storedAddress = Assert.Single(await db.ClientAddresses.AsNoTracking().Where(row => row.ClientUnitId == saved.ClientId).ToArrayAsync(ct));
        Assert.Equal(("30130-010", "Sala 4", "MG"), (storedAddress.PostalCode, storedAddress.Complement, storedAddress.State));
        var rooms = await db.ClimateRooms.AsNoTracking().Where(row => row.PlaceId == saved.SiteId).ToArrayAsync(ct);
        Assert.Equal(2, rooms.Length);
        var roomIds = rooms.Select(room => room.Id).ToArray();
        var stored = await db.ClimateEquipment.AsNoTracking().Where(row => roomIds.Contains(row.RoomId)).ToArrayAsync(ct);
        Assert.Equal(3, stored.Length);
        Assert.Equal(3, stored.Select(row => row.Serial).Distinct().Count());
        Assert.Equal(2, stored.Count(row => row.Capacity == 12000));
        var refrigerator = Assert.Single(stored, row => row.Capacity is null);
        Assert.Equal((-5.5m, 2m), (refrigerator.MinimumTemperature, refrigerator.MaximumTemperature));
        Assert.Equal("Geral", rooms.Single(row => row.Id == refrigerator.RoomId).Name);

        var work = new WorkService(db, admin, scope, product);
        var order = await work.CreateAsync(new("Ordem fictícia para equipamento refrigerado", saved.ClientId, admin.User.Id,
            ClimateCosts.Today, refrigerator.Id), ct);
        var initial = await work.GetAsync(order, false, ct);
        Assert.Equal("locais", initial.Next?.Key);
        await work.AdvanceAsync(order, new(Guid.NewGuid(), initial.Order.Version, "locais", []), false, ct);
        var next = await work.GetAsync(order, false, ct);
        Assert.Equal("equipamentos", next.Next?.Key);
        Assert.DoesNotContain(next.Next!.Fields, field => field.Key == "capacidade");
        await work.AdvanceAsync(order, new(Guid.NewGuid(), next.Order.Version, "equipamentos", []), false, ct);

        var empty = new ClimateInitialClientInput(Guid.NewGuid(), new("Cadastro sem endereço " + stamp, null, "", "", ""), null, null, null, []);
        var blank = await service.PreviewAsync(empty, ct);
        Assert.Equal(empty.Client.Name, blank.Site);
        var blankSaved = await service.SaveAsync(new(empty, blank.Confirmation), ct);
        Assert.Equal("", (await clients.ClientAsync(blankSaved.ClientId, ct)).Address);
        Assert.Equal("", (await assets.GetAsync("locais", blankSaved.SiteId!.Value, ct)).Form.Address);

        var duplicate = input with { Operation = Guid.NewGuid() };
        var repeatedSite = await service.PreviewAsync(duplicate, ct);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => service.SaveAsync(new(duplicate, repeatedSite.Confirmation), ct));
        Assert.Single(await db.ClimatePlaces.AsNoTracking().Where(row => row.ClientUnitId == saved.ClientId).ToArrayAsync(ct));
        var wrong = empty with { Equipment = [new(null, brand, "Freezer", null, null, null, 3m, 1m)] };
        await Assert.ThrowsAsync<InvalidData>(() => service.PreviewAsync(wrong, ct));
        var elsewhere = admin.Units.First(unit => unit.BranchId != admin.BranchId && unit.Active && unit.Can(Permission.Clients));
        var outsider = await SignIn(db, "admin", elsewhere.CompanyId, elsewhere.BranchId);
        var otherAudit = new AccessService(db, outsider);
        var other = new ClimateClientRegistration(db, outsider, otherAudit, new(db, outsider, otherAudit), new(db, outsider, otherAudit),
            new(db, outsider, otherAudit, product), product, keys);
        await Assert.ThrowsAsync<MissingRecord>(() => other.SaveAsync(new(input, review.Confirmation), ct));
        await transaction.RollbackAsync(ct);
    }
}
