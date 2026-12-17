using System.Data;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task ClimateEquipmentKeepsAdditionalFieldsOnTheVersionedRecordAndPdf()
    {
        var product = Products.Find("climatizacao")!;
        await using var db = Open(product.Slug);
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var unit = (await SignIn(db, "tecnico")).Unit;
        var admin = await SignIn(db, "admin", unit.CompanyId, unit.BranchId);
        var assets = new ClimateAssets(db, admin, new(db, admin), product);
        var fixture = await PrepareJointVisitAsync(db, product, admin, ct);
        var seed = await assets.GetAsync(ClimateAssets.EquipmentPath, fixture.Assets[0], ct);
        Assert.Null(seed.Form.Equipment!.AdditionalFields);

        var newProfile = seed.Form.Equipment with { AdditionalFields = [new("  Proteção  ", " IP55 "), new("Comando", "Remoto")] };
        var input = seed.Form with { Code = null, Serial = fixture.Unique + " campos", Equipment = newProfile };
        var id = await assets.SaveAsync(ClimateAssets.EquipmentPath, null, input, ct);
        var created = await assets.GetAsync(ClimateAssets.EquipmentPath, id, ct);
        ClimateEquipmentField[] expected = [new("Proteção", "IP55"), new("Comando", "Remoto")];
        Assert.Equal(expected, created.Form.Equipment!.AdditionalFields);
        var pdf = (await assets.EquipmentPdfAsync(id, ct)).Content;
        Assert.Contains("Proteção: IP55", System.Text.Encoding.Latin1.GetString(pdf));

        var invalidNames = created.Form.Equipment with { AdditionalFields = [new(" Proteção ", "IP55"), new("proteção", "IP54")] };
        await Assert.ThrowsAsync<InvalidData>(() => assets.SaveAsync(ClimateAssets.EquipmentPath, id,
            created.Form with { Equipment = invalidNames }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => assets.SaveAsync(ClimateAssets.EquipmentPath, id,
            created.Form with { Equipment = newProfile with { AdditionalFields = [new("Comando", " ")] } }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => assets.SaveAsync(ClimateAssets.EquipmentPath, id,
            created.Form with { Equipment = newProfile with { AdditionalFields = [new("Comando", new string('x', 241))] } }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => assets.SaveAsync(ClimateAssets.EquipmentPath, id,
            created.Form with { Equipment = newProfile with { AdditionalFields = Enumerable.Range(0, 13)
                .Select(position => new ClimateEquipmentField("Campo " + position, "Fixado")).ToArray() } }, ct));
        Assert.Equal(created.Form.Version, (await assets.GetAsync(ClimateAssets.EquipmentPath, id, ct)).Form.Version);

        await assets.SaveAsync(ClimateAssets.EquipmentPath, id, created.Form with
        {
            Equipment = created.Form.Equipment with { AdditionalFields = null }, Notes = "Edição de cliente anterior"
        }, ct);
        var preserved = await assets.GetAsync(ClimateAssets.EquipmentPath, id, ct);
        Assert.Equal(expected, preserved.Form.Equipment!.AdditionalFields);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => assets.SaveAsync(ClimateAssets.EquipmentPath, id, created.Form, ct));

        await assets.SaveAsync(ClimateAssets.EquipmentPath, id, preserved.Form with
        {
            Equipment = preserved.Form.Equipment with { AdditionalFields = [new("Comando", "Local")] }
        }, ct);
        var updated = await assets.GetAsync(ClimateAssets.EquipmentPath, id, ct);
        Assert.Equal(new("Comando", "Local"), Assert.Single(updated.Form.Equipment!.AdditionalFields!));
        await assets.SaveAsync(ClimateAssets.EquipmentPath, id, updated.Form with
        {
            Equipment = updated.Form.Equipment with { AdditionalFields = [] }
        }, ct);
        Assert.Null((await assets.GetAsync(ClimateAssets.EquipmentPath, id, ct)).Form.Equipment!.AdditionalFields);

        var elsewhere = await db.Memberships.AsNoTracking().FirstAsync(row => row.AccountId == admin.User.Id
            && row.BranchId != admin.BranchId && row.Active, ct);
        var alternate = await SignIn(db, "admin", elsewhere.CompanyId, elsewhere.BranchId);
        var outsider = new ClimateAssets(db, alternate, new(db, alternate), product);
        await Assert.ThrowsAsync<MissingRecord>(() => outsider.GetAsync(ClimateAssets.EquipmentPath, id, ct));
        await Assert.ThrowsAsync<MissingRecord>(() => outsider.EquipmentPdfAsync(id, ct));
        await tx.RollbackAsync(ct);
    }

    [Fact]
    public async Task ClimateEquipmentUsesOneGeneralRoomPerPlaceAndPreservesExplicitLinks()
    {
        var product = Products.Find("climatizacao")!;
        await using var db = Open(product.Slug);
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var unit = (await SignIn(db, "tecnico")).Unit;
        var admin = await SignIn(db, "admin", unit.CompanyId, unit.BranchId);
        var assets = new ClimateAssets(db, admin, new(db, admin), product);
        var fixture = await PrepareJointVisitAsync(db, product, admin, ct);
        var explicitEquipment = await assets.GetAsync(ClimateAssets.EquipmentPath, fixture.Assets[0], ct);
        var input = new ClimateInput { PlaceId = fixture.Place, ModelId = explicitEquipment.Form.ModelId, Serial = fixture.Unique };
        var rooms = db.ClimateRooms.Where(row => row.PlaceId == fixture.Place && row.Name == "Geral");

        await Assert.ThrowsAsync<InvalidData>(() => assets.SaveAsync(ClimateAssets.EquipmentPath, null,
            input with { ModelId = Guid.NewGuid() }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => assets.SaveAsync(ClimateAssets.EquipmentPath, null,
            input with { ParentId = explicitEquipment.Form.ParentId, PlaceId = fixture.Elsewhere }, ct));
        Assert.False(await rooms.AnyAsync(ct));

        var equipment = await assets.SaveAsync(ClimateAssets.EquipmentPath, null, input, ct);
        var original = await assets.GetAsync(ClimateAssets.EquipmentPath, equipment, ct);
        var general = await rooms.SingleAsync(ct);
        Assert.Equal(general.Id, original.Form.ParentId);
        Assert.Equal(fixture.Place, original.Form.PlaceId);
        Assert.Equal("Outro", general.Usage);
        Assert.True(await db.Audit.AnyAsync(row => row.EntityId == general.Id && row.Action == "clima.criar.ambientes", ct));

        var second = await assets.SaveAsync(ClimateAssets.EquipmentPath, null, input with { Serial = fixture.Unique + "B" }, ct);
        Assert.Equal(general.Id, (await assets.GetAsync(ClimateAssets.EquipmentPath, second, ct)).Form.ParentId);
        Assert.Equal(1, await rooms.CountAsync(ct));
        Assert.Equal(fixture.Place, (await assets.EquipmentRoomsAsync(ct, activeOnly: true)).Single(row => row.Id == general.Id).PlaceId);

        var destination = await assets.SaveAsync("ambientes", null, new()
        {
            ParentId = fixture.Elsewhere, Name = "Geral", Kind = "Escritório", Area = 30
        }, ct);
        await assets.SetActiveAsync("ambientes", destination, false, 1, ct);
        var transferred = original.Form with { ParentId = null, PlaceId = fixture.Elsewhere };
        var archived = await Assert.ThrowsAsync<InvalidData>(() => assets.SaveAsync(ClimateAssets.EquipmentPath, equipment, transferred, ct));
        Assert.Contains("arquivado", archived.Message);
        Assert.False((await assets.GetAsync("ambientes", destination, ct)).Active);

        await assets.SetActiveAsync("ambientes", destination, true, 2, ct);
        await assets.SaveAsync(ClimateAssets.EquipmentPath, equipment, transferred, ct);
        Assert.Equal(destination, (await assets.GetAsync(ClimateAssets.EquipmentPath, equipment, ct)).Form.ParentId);
        Assert.Equal(30m, (await assets.GetAsync("ambientes", destination, ct)).Form.Area);

        var elsewhere = await db.Memberships.AsNoTracking().FirstAsync(row => row.AccountId == admin.User.Id
            && row.BranchId != admin.BranchId && row.Active, ct);
        var alternate = await SignIn(db, "admin", elsewhere.CompanyId, elsewhere.BranchId);
        var outside = new ClimateAssets(db, alternate, new(db, alternate), product);
        Assert.DoesNotContain(await outside.RoomPlacesAsync(ct, activeOnly: true), row => row.Id == fixture.Place);
        await Assert.ThrowsAsync<InvalidData>(() => outside.SaveAsync(ClimateAssets.EquipmentPath, null, input, ct));
        await tx.RollbackAsync(ct);
    }

    [Fact]
    public async Task ClimateEquipmentDirectoryFiltersAndAllocatesTagsWithinTheBranch()
    {
        var product = Products.Find("climatizacao")!;
        await using var db = Open(product.Slug);
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var fieldUnit = (await SignIn(db, "tecnico")).Unit;
        var admin = await SignIn(db, "admin", fieldUnit.CompanyId, fieldUnit.BranchId);
        var assets = new ClimateAssets(db, admin, new(db, admin), product);
        var fixture = await PrepareJointVisitAsync(db, product, admin, ct);
        var seed = await assets.GetAsync(ClimateAssets.EquipmentPath, fixture.Assets[0], ct);
        var current = (await db.ClimateEquipment.Where(row => row.CompanyId == admin.CompanyId && row.BranchId == admin.BranchId)
            .MaxAsync(row => (int?)row.TagNumber, ct)) ?? 0;
        var candidate = RecordCode.Format((ushort)(current + 1), "EQ");
        if (!await db.Catalog.AnyAsync(row => row.CompanyId == admin.CompanyId && row.BranchId == admin.BranchId && row.Code == candidate, ct))
            await assets.SaveAsync(ClimateAssets.EquipmentPath, null, seed.Form with { Code = candidate, Serial = fixture.Unique + " manual" }, ct);
        var installed = ClimatePortal.Today.AddDays(-2);
        var technical = new ClimateEquipmentProfile
        {
            WarrantyUntil = installed.AddYears(1), ReplacementEstimate = 4150.9m, OperatingMode = "Padrão",
            Criticality = "Alta", RatedCapacity = 1.5m, RatedUnit = "TR", AirFilter = "Lavável",
            Voltage = "220 V", Current = 6.25m, Position = "Parede de teste"
        };
        var input = seed.Form with { Code = null, Serial = fixture.Unique + " auto", InstalledOn = installed, Equipment = technical };
        await Assert.ThrowsAsync<InvalidData>(() => assets.SaveAsync(ClimateAssets.EquipmentPath, null,
            input with { Equipment = technical with { WarrantyUntil = installed.AddDays(-1) } }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => assets.SaveAsync(ClimateAssets.EquipmentPath, null,
            input with { Equipment = technical with { RatedUnit = null } }, ct));
        var created = await assets.SaveAsync(ClimateAssets.EquipmentPath, null, input, ct);
        var row = await assets.GetAsync(ClimateAssets.EquipmentPath, created, ct);
        Assert.Matches("^[A-Z]{2}[0-9]{3}$", row.Form.Code!);
        Assert.NotEqual(candidate, row.Form.Code);
        Assert.Equal(technical, row.Form.Equipment);
        Assert.Equal(seed.Form.Capacity, row.Form.Capacity);
        Assert.Equal(fixture.Client, row.ClientUnitId);
        Assert.Equal("Sala", row.RoomName);
        Assert.NotNull(row.ClientName);

        var list = await assets.EquipmentPageAsync("auto", row.Form.ParentId, fixture.Client, "Ativos", 10, 1, ct);
        var listed = Assert.Single(list.Rows);
        Assert.Equal(created, listed.Id);
        Assert.Null(listed.Form.Equipment!.ReplacementEstimate);
        Assert.True(await db.Audit.AnyAsync(item => item.EntityId == created && item.ActorId == admin.User.Id
            && item.Action == "clima.equipamento.consultar_reposicao" && item.Detail == null, ct));
        var second = await assets.SaveAsync(ClimateAssets.EquipmentPath, null, input with { Serial = fixture.Unique + " próximo" }, ct);
        var next = await assets.GetAsync(ClimateAssets.EquipmentPath, second, ct);
        Assert.True(RecordCode.Parse(next.Form.Code!, "EQ") > RecordCode.Parse(row.Form.Code!, "EQ"));
        await assets.SetActiveAsync(ClimateAssets.EquipmentPath, created, false, row.Form.Version, ct);
        Assert.Equal(created, Assert.Single(await assets.ListAsync(ClimateAssets.EquipmentPath, "auto", true, row.Form.ParentId, 1, ct,
            roomClient: fixture.Client)).Id);
        Assert.Empty((await assets.EquipmentPageAsync("auto", row.Form.ParentId, fixture.Client, "Ativos", 10, 1, ct)).Rows);
        await assets.SetActiveAsync(ClimateAssets.EquipmentPath, created, true, row.Form.Version + 1, ct);
        var restored = await assets.GetAsync(ClimateAssets.EquipmentPath, created, ct);

        var technician = await SignIn(db, "tecnico", admin.CompanyId, admin.BranchId);
        Assert.True(technician.Unit.Can(Permission.Operations));
        Assert.False(technician.Unit.Can(Permission.Finance));
        var limited = new ClimateAssets(db, technician, new(db, technician), product);
        var available = await limited.GetAsync(ClimateAssets.EquipmentPath, created, ct);
        Assert.Null(available.Form.Equipment!.ReplacementEstimate);
        Assert.False(await db.Audit.AnyAsync(item => item.EntityId == created && item.ActorId == technician.User.Id
            && item.Action == "clima.equipamento.consultar_reposicao", ct));
        await Assert.ThrowsAsync<AccessDenied>(() => limited.SaveAsync(ClimateAssets.EquipmentPath, created,
            available.Form with { Equipment = technical }, ct));
        await limited.SaveAsync(ClimateAssets.EquipmentPath, created, available.Form with
        {
            Equipment = available.Form.Equipment with { Position = "Nova referência no ambiente" }
        }, ct);
        await SignIn(db, "admin", admin.CompanyId, admin.BranchId);
        var reread = await assets.GetAsync(ClimateAssets.EquipmentPath, created, ct);
        Assert.Equal(technical.ReplacementEstimate, reread.Form.Equipment!.ReplacementEstimate);
        Assert.Equal(restored.Form.Version + 1, reread.Form.Version);

        var alternative = await db.Memberships.AsNoTracking().FirstAsync(row => row.AccountId == admin.User.Id
            && row.BranchId != admin.BranchId && row.Active, ct);
        var other = await SignIn(db, "admin", alternative.CompanyId, alternative.BranchId);
        var outside = new ClimateAssets(db, other, new(db, other), product);
        Assert.Empty((await outside.EquipmentPageAsync(null, row.Form.ParentId, fixture.Client, "Todos", 10, 1, ct)).Rows);
        await Assert.ThrowsAsync<MissingRecord>(() => outside.GetAsync(ClimateAssets.EquipmentPath, created, ct));
        await tx.RollbackAsync(ct);
    }
}
