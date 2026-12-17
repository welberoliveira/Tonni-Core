using System.Data;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task ClimateRoomDirectoryFiltersBySiteTypeStatusAndClient()
    {
        var product = Products.Find("climatizacao")!;
        await using var db = Open(product.Slug);
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var admin = await SignIn(db, "admin");
        var assets = new ClimateAssets(db, admin, new(db, admin), product);
        var fixture = await PrepareJointVisitAsync(db, product, admin, ct);
        var coldRoom = new ClimateInput
        {
            ParentId = fixture.Place, Name = "Câmara de teste " + fixture.Unique, Kind = "Armazenagem", Area = 18.75m,
            Room = new ClimateRoomProfile { Type = "Câmara fria", FixedOccupants = 1, FloatingOccupants = 4,
                OutsideAir = "Sem sistema de ar exterior", MinimumTemperature = -21.5m, MaximumTemperature = -15m,
                TargetTemperature = -18m, TargetHumidity = 65.5m }
        };
        await Assert.ThrowsAsync<InvalidData>(() => assets.SaveAsync("ambientes", null,
            coldRoom with { Room = (coldRoom.Room!) with { MaximumTemperature = null } }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => assets.SaveAsync("ambientes", null,
            coldRoom with { Room = (coldRoom.Room!) with { TargetTemperature = 0m } }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => assets.SaveAsync("ambientes", null,
            coldRoom with { Room = (coldRoom.Room!) with { TargetHumidity = 105m } }, ct));
        var first = await assets.SaveAsync("ambientes", null, coldRoom, ct);
        var archived = await assets.SaveAsync("ambientes", null,
            coldRoom with { Name = "Câmara arquivada " + fixture.Unique }, ct);
        await assets.SetActiveAsync("ambientes", archived, false, 1, ct);

        var all = await assets.RoomPageAsync(fixture.Unique, fixture.Place, fixture.Client, "Câmara fria", "Todos", 10, 1, ct);
        Assert.Equal(1, all.Active);
        Assert.Equal(1, all.Inactive);
        Assert.Equal(1, all.Pages);
        Assert.Equal(new[] { archived, first }, all.Rows.Select(row => row.Id));
        var active = Assert.Single((await assets.RoomPageAsync(fixture.Unique, fixture.Place, fixture.Client, "Câmara fria", "Ativos", 10, 1, ct)).Rows);
        Assert.Equal(first, active.Id);
        Assert.Equal(5, active.Form.Occupants);
        Assert.Equal(coldRoom.Room, active.Form.Room);
        Assert.Equal(fixture.Client, active.ClientUnitId);
        Assert.NotNull(active.PlaceName);
        Assert.Equal(archived, Assert.Single(await assets.ListAsync("ambientes", fixture.Unique, true, fixture.Place, 1, ct,
            roomClient: fixture.Client, roomType: "Câmara fria")).Id);
        Assert.Empty((await assets.RoomPageAsync(fixture.Unique, fixture.Elsewhere, fixture.Client, "Câmara fria", "Todos", 10, 1, ct)).Rows);
        var old = Assert.Single((await assets.RoomPageAsync(null, fixture.Place, fixture.Client, ClimateAssets.UnclassifiedRoom, "Todos", 10, 1, ct)).Rows);
        Assert.Null(old.Form.Room?.MinimumTemperature);
        await assets.SaveAsync("ambientes", first, active.Form with { Room = null, Area = 20m }, ct);
        var updated = await assets.GetAsync("ambientes", first, ct);
        Assert.Equal(20m, updated.Form.Area);
        Assert.Equal(coldRoom.Room, updated.Form.Room);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => assets.SaveAsync("ambientes", first, active.Form, ct));
        await Assert.ThrowsAsync<InvalidData>(() => assets.RoomPageAsync(null, null, null, "Tipo inválido", "Todos", null, 1, ct));

        var otherUnit = await db.Memberships.AsNoTracking().FirstAsync(row => row.AccountId == admin.User.Id
            && row.BranchId != admin.BranchId && row.Active, ct);
        var other = await SignIn(db, "admin", otherUnit.CompanyId, otherUnit.BranchId);
        var scoped = new ClimateAssets(db, other, new(db, other), product);
        Assert.Empty((await scoped.RoomPageAsync(fixture.Unique, fixture.Place, fixture.Client, "Câmara fria", "Todos", 10, 1, ct)).Rows);
        await Assert.ThrowsAsync<MissingRecord>(() => scoped.GetAsync("ambientes", first, ct));
        await tx.RollbackAsync(ct);
    }

    [Fact]
    public async Task ClimateRoomBatchKeepsAllRoomsUntouchedWhenAnySelectionIsBlocked()
    {
        const string rooms = "ambientes";
        var product = Products.Find("climatizacao")!;
        await using var db = Open(product.Slug);
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var admin = await SignIn(db, "admin");
        var logger = new AccessService(db, admin);
        var assets = new ClimateAssets(db, admin, logger, product);
        var work = new WorkService(db, admin, logger, product);
        var agenda = new ClimateAgenda(db, admin, logger, work, new(db, admin, logger, work, product));
        var fixture = await PrepareJointVisitAsync(db, product, admin, ct);
        var roomWithEquipment = (await assets.GetAsync(ClimateAssets.EquipmentPath, fixture.Assets[0], ct)).Form.ParentId!.Value;
        var site = await assets.SaveAsync("locais", null, new() { ParentId = fixture.Client, Name = "Local do lote " + fixture.Unique }, ct);
        var first = await assets.SaveAsync(rooms, null, new() { ParentId = fixture.Place, Name = "Sala do lote", Kind = "Escritório" }, ct);
        var second = await assets.SaveAsync(rooms, null, new() { ParentId = site, Name = "Sala com visita", Kind = "Escritório" }, ct);
        var firstTarget = new ClimateRoomStatusTarget(first, 1);
        var secondTarget = new ClimateRoomStatusTarget(second, 1);
        var archive = new ClimateRoomStatusInput(false, [firstTarget, secondTarget]);

        var equipment = await Assert.ThrowsAsync<InvalidData>(() =>
            assets.SetRoomStatusesAsync(archive with { Selected = [firstTarget, new(roomWithEquipment, 1)] }, ct));
        Assert.Contains("equipamentos ativos", equipment.Message);
        await VerifyAsync(first, true, 1);
        await VerifyAsync(roomWithEquipment, true, 1);

        var day = ClimateAgenda.LocalDay(DateTimeOffset.UtcNow).AddDays(3);
        var visit = await agenda.SaveAsync(null, new(Guid.NewGuid(), null, fixture.Client, null, second, admin.User.Id,
            "Preventiva", day, new(13, 7), 40, "Visita fictícia para o teste de lote."), ct);
        var pending = await Assert.ThrowsAsync<InvalidData>(() => assets.SetRoomStatusesAsync(archive, ct));
        Assert.Contains("visitas abertas", pending.Message);
        await VerifyAsync(first, true, 1);
        await VerifyAsync(second, true, 1);
        await agenda.CancelAsync(visit, 1, ct);

        await Assert.ThrowsAsync<InvalidData>(() =>
            assets.SetRoomStatusesAsync(archive with { Selected = [firstTarget, firstTarget] }, ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() =>
            assets.SetRoomStatusesAsync(archive with { Selected = [firstTarget, secondTarget with { Version = 3 }] }, ct));
        await VerifyAsync(first, true, 1);
        var other = admin.Units.First(row => row.Active && row.Administrator && row.BranchId != admin.BranchId);
        var outsider = await SignIn(db, "admin", other.CompanyId, other.BranchId);
        var scoped = new ClimateAssets(db, outsider, new(db, outsider), product);
        await Assert.ThrowsAsync<MissingRecord>(() => scoped.SetRoomStatusesAsync(archive, ct));
        await SignIn(db, "admin", admin.CompanyId, admin.BranchId);

        Assert.Equal(2, await assets.SetRoomStatusesAsync(archive, ct));
        await VerifyAsync(first, false, 2);
        await VerifyAsync(second, false, 2);
        var archived = new ClimateRoomStatusTarget[] { new(first, 2), new(second, 2) };
        Assert.Equal(0, await assets.SetRoomStatusesAsync(new(false, archived), ct));
        await assets.SetActiveAsync("locais", site, false, 1, ct);
        await Assert.ThrowsAsync<InvalidData>(() => assets.SetRoomStatusesAsync(new(true, archived), ct));
        await VerifyAsync(first, false, 2);
        await VerifyAsync(second, false, 2);

        await assets.SetActiveAsync("locais", site, true, 2, ct);
        await assets.SetActiveAsync(rooms, first, true, 2, ct);
        Assert.Equal(1, await assets.SetRoomStatusesAsync(new(true, [new(first, 3), new(second, 2)]), ct));
        await VerifyAsync(first, true, 3);
        await VerifyAsync(second, true, 3);
        var events = await db.Audit.Where(row => (row.EntityId == first || row.EntityId == second)
            && (row.Action == "clima.arquivar.ambientes" || row.Action == "clima.restaurar.ambientes")).ToListAsync(ct);
        Assert.Equal(4, events.Count);
        Assert.All(events, row => Assert.Equal(admin.User.Id, row.ActorId));
        await tx.RollbackAsync(ct);

        async Task VerifyAsync(Guid id, bool active, int version)
        {
            var room = await assets.GetAsync(rooms, id, ct);
            Assert.Equal(active, room.Active);
            Assert.Equal(version, room.Form.Version);
        }
    }

    [Fact]
    public async Task ClimateRoomWithoutSiteCanBeManagedAndAssignedBeforeEnteringOperationalFlows()
    {
        const string rooms = "ambientes";
        var product = Products.Find("climatizacao")!;
        await using var db = Open(product.Slug);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var actor = await SignIn(db, "admin");
        var audit = new AccessService(db, actor);
        var assets = new ClimateAssets(db, actor, audit, product);
        var work = new WorkService(db, actor, audit, product);
        var agenda = new ClimateAgenda(db, actor, audit, work, new(db, actor, audit, work, product));
        var monitoring = new ClimateMonitoring(db, actor, audit, work, product);
        var fixture = await PrepareJointVisitAsync(db, product, actor, ct);
        var input = new ClimateInput { Name = "Ambiente de teste " + fixture.Unique, Kind = "Escritório",
            Area = 12.5m, Room = new() { Type = "Sala técnica", TargetTemperature = 21 } };
        var room = await assets.SaveAsync(rooms, null, input, ct);
        var created = await assets.GetAsync(rooms, room, ct);
        Assert.True(created.Active);
        Assert.Null(created.Form.ParentId);
        Assert.Null(created.ClientUnitId);
        Assert.Equal("Sem local", created.Context);
        Assert.Equal(room, Assert.Single((await assets.RoomPageAsync(input.Name, null, null, null, "Ativos", 10, 1, ct)).Rows).Id);
        Assert.Empty((await assets.RoomPageAsync(input.Name, fixture.Place, fixture.Client, null, "Ativos", 10, 1, ct)).Rows);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => assets.SaveAsync(rooms, null, input, ct));
        Assert.DoesNotContain(await assets.EquipmentRoomsAsync(ct, activeOnly: true), choice => choice.Id == room);
        Assert.DoesNotContain(await agenda.RoomsAsync(ct), choice => choice.Id == room);
        Assert.DoesNotContain(await monitoring.TargetsAsync(ct), choice => choice.Room == room);
        var source = await assets.GetAsync(ClimateAssets.EquipmentPath, fixture.Assets[0], ct);
        var equipment = source.Form with { ParentId = room, Code = "R" + fixture.Unique, Serial = "Ambiente " + fixture.Unique };
        var blocked = await Assert.ThrowsAsync<InvalidData>(() => assets.SaveAsync(ClimateAssets.EquipmentPath, null, equipment, ct));
        Assert.Contains("Vincule o ambiente", blocked.Message);

        await assets.SaveAsync(rooms, room, created.Form with { Notes = "Dados para uso interno" }, ct);
        var edited = await assets.GetAsync(rooms, room, ct);
        Assert.Null(edited.Form.ParentId);
        Assert.Equal(2, edited.Form.Version);
        Assert.Equal(1, await assets.SetRoomStatusesAsync(new(false, [new(room, 2)]), ct));
        Assert.Equal(1, await assets.SetRoomStatusesAsync(new(true, [new(room, 3)]), ct));
        var draft = await assets.SaveAsync(rooms, null, input with { Name = input.Name + " inativo", Active = false }, ct);
        Assert.False((await assets.GetAsync(rooms, draft, ct)).Active);
        Assert.Equal(1, await assets.SetRoomStatusesAsync(new(true, [new(draft, 1)]), ct));

        var ready = await assets.GetAsync(rooms, room, ct);
        var conflict = await assets.SaveAsync(rooms, null, input with { ParentId = fixture.Place }, ct);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => assets.SaveAsync(rooms, room, ready.Form with { ParentId = fixture.Place }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => assets.SaveAsync(rooms, room, ready.Form with { ParentId = Guid.NewGuid() }, ct));
        await assets.SaveAsync(rooms, room, ready.Form with { ParentId = fixture.Place, Name = input.Name + " vinculado" }, ct);
        var linked = await assets.GetAsync(rooms, room, ct);
        Assert.Equal(fixture.Place, linked.Form.ParentId);
        Assert.Equal(fixture.Client, linked.ClientUnitId);
        Assert.Equal(ready.Form.Room, linked.Form.Room);
        Assert.Equal(ready.Form.Notes, linked.Form.Notes);
        Assert.NotEqual(conflict, linked.Id);
        Assert.Contains(await agenda.RoomsAsync(ct), choice => choice.Id == room);
        Assert.Contains(await monitoring.TargetsAsync(ct), choice => choice.Room == room);
        await Assert.ThrowsAsync<InvalidData>(() => assets.SaveAsync(rooms, room, linked.Form with { ParentId = null }, ct));
        var stored = await assets.SaveAsync(ClimateAssets.EquipmentPath, null, equipment, ct);
        Assert.Equal(room, (await assets.GetAsync(ClimateAssets.EquipmentPath, stored, ct)).Form.ParentId);

        var outside = actor.Units.First(unit => unit.Active && unit.Administrator && unit.BranchId != actor.BranchId);
        var sibling = await SignIn(db, "admin", outside.CompanyId, outside.BranchId);
        var scoped = new ClimateAssets(db, sibling, new(db, sibling), product);
        await Assert.ThrowsAsync<MissingRecord>(() => scoped.GetAsync(rooms, draft, ct));
        await transaction.RollbackAsync(ct);
    }
}
