using System.Data;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task ClimateEquipmentTypeControlsPmocAndSuggestsAnActiveCompatiblePlanBeforeApplying()
    {
        var product = Products.Find("climatizacao")!;
        await using var db = Open(product.Slug);
        var schema = db.Database.GenerateCreateScript();
        var planTable = schema.IndexOf("CREATE TABLE `climatizacao_plano_manutencao_clima`", StringComparison.Ordinal);
        var typeTable = schema.IndexOf("CREATE TABLE `climatizacao_classificacao_modelo`", StringComparison.Ordinal);
        Assert.True(planTable >= 0 && typeTable > planTable);
        Assert.Contains("climatizacao_tipo_plano_sugerido_fk", schema);
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var admin = await SignIn(db, "admin");
        var audit = new AccessService(db, admin);
        var work = new WorkService(db, admin, audit, product);
        var schedules = new ClimatePlans(db, admin, audit, work, product);
        var assets = new ClimateAssets(db, admin, audit, product);
        var plans = new ClimateMaintenancePlans(db, admin, audit, product, schedules);
        var pmoc = new ClimateSitePmocs(db, admin, audit, product);
        var park = new ClimateSiteMaintenance(db, admin, audit, pmoc, product);
        var fixture = await PrepareJointVisitAsync(db, product, admin, ct);
        var today = ClimatePortal.Today;
        var label = fixture.Unique + new string('x', 80 - fixture.Unique.Length);
        var activity = new ClimateMaintenanceItem("Limpar filtro", "Filtro", "Limpeza", null, null,
            ClimateMaintenancePlans.Internal, ClimateMaintenancePlans.Notify, false);
        var definition = new ClimateMaintenanceInput(Guid.NewGuid(), 0, "Plano genérico " + fixture.Unique, "Mensal",
            null, true, [], [activity]);
        var preferred = await plans.SaveAsync(null, definition, ct);

        var makerDraft = new ClimateInput { Name = "Fabricante fictício " + fixture.Unique, Active = false };
        var manufacturer = await assets.SaveAsync(ClimateAssets.Manufacturers, null, makerDraft, ct);
        Assert.False((await assets.GetAsync(ClimateAssets.Manufacturers, manufacturer, ct)).Active);
        Assert.DoesNotContain(await assets.ReferenceChoicesAsync(ClimateAssets.Manufacturers, ct), row => row.Id == manufacturer);
        await assets.SaveAsync(ClimateAssets.Manufacturers, manufacturer, makerDraft with { Version = 1, Active = true }, ct);
        Assert.Contains(await assets.ReferenceChoicesAsync(ClimateAssets.Manufacturers, ct), row => row.Id == manufacturer);
        var settings = new ClimateEquipmentTypeSettings(false, false, preferred);
        var typeInput = new ClimateInput { Name = label, Active = true, TypeSettings = settings };
        await Assert.ThrowsAsync<InvalidData>(() => assets.SaveAsync(ClimateAssets.EquipmentTypes, null, typeInput with { Name = label + "x" }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => assets.SaveAsync(ClimateAssets.EquipmentTypes, null, typeInput with
        {
            TypeSettings = settings with { SuggestedPlanId = Guid.NewGuid() }
        }, ct));
        var type = await assets.SaveAsync(ClimateAssets.EquipmentTypes, null, typeInput, ct);
        var saved = await assets.GetAsync(ClimateAssets.EquipmentTypes, type, ct);
        Assert.Equal(settings, saved.Form.TypeSettings);
        Assert.Equal(label, saved.Name);
        var model = await assets.SaveAsync("modelos-equipamentos", null, new()
        {
            Name = "Modelo do tipo " + fixture.Unique, ManufacturerId = manufacturer, EquipmentTypeId = type, Capacity = 10000
        }, ct);
        Assert.Equal(label, (await assets.GetAsync("modelos-equipamentos", model, ct)).Form.Kind);
        var equipment = fixture.Assets[0];
        var installed = await assets.GetAsync("equipamentos", equipment, ct);
        await assets.SaveAsync("equipamentos", equipment, installed.Form with { ModelId = model }, ct);
        await Assert.ThrowsAsync<InvalidData>(() => assets.SaveAsync(ClimateAssets.EquipmentTypes, type,
            saved.Form with { Name = "Tipo não salvo", Active = false }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => assets.SaveAsync(ClimateAssets.Manufacturers, manufacturer,
            makerDraft with { Version = 2 }, ct));
        Assert.Equal(label, (await assets.GetAsync(ClimateAssets.EquipmentTypes, type, ct)).Name);

        var specific = await plans.SaveAsync(null, definition with
        {
            Operation = Guid.NewGuid(), Name = "Plano específico " + fixture.Unique, Types = [type]
        }, ct);
        Assert.DoesNotContain(await plans.SuggestedPlanChoicesAsync(null, ct), item => item.Id == specific);
        Assert.Contains(await plans.SuggestedPlanChoicesAsync(type, ct), item => item.Id == specific);
        Assert.Equal(preferred, (await plans.SuggestedAsync(equipment, ct))!.Id);
        Assert.Equal(preferred, (await plans.SuggestionsWithoutRoutinesAsync([equipment], ct))[equipment].PlanId);

        Assert.DoesNotContain(await pmoc.EquipmentAsync(fixture.Client, fixture.Place, ct), row => row.Id == equipment);
        Assert.Contains((await park.PreviewAsync(fixture.Place, new("Outro", today.AddMonths(6)), ct)).Equipment, row => row.Id == equipment);
        var pmocData = new ClimateSitePmocData("Outro", "Responsável fictício", "Locatário", "", "", "", "",
            today, today.AddMonths(6), "", "", [equipment]);
        await Assert.ThrowsAsync<InvalidData>(() => pmoc.SaveAsync(null, new(Guid.NewGuid(), 0, fixture.Client, fixture.Place, pmocData), ct));

        await assets.SaveAsync(ClimateAssets.EquipmentTypes, type, saved.Form with { TypeSettings = new(true, false, null) }, ct);
        Assert.Null(await plans.SuggestedAsync(equipment, ct));
        Assert.Contains(await pmoc.EquipmentAsync(fixture.Client, fixture.Place, ct), row => row.Id == equipment);
        var manual = await assets.GetAsync(ClimateAssets.EquipmentTypes, type, ct);
        await assets.SaveAsync(ClimateAssets.EquipmentTypes, type, manual.Form with { TypeSettings = new(true, true, null) }, ct);
        Assert.Equal(specific, (await plans.SuggestedAsync(equipment, ct))!.Id);
        var automatic = await assets.GetAsync(ClimateAssets.EquipmentTypes, type, ct);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => assets.SaveAsync(ClimateAssets.EquipmentTypes, type, saved.Form, ct));
        await assets.SaveAsync(ClimateAssets.EquipmentTypes, type, automatic.Form with { TypeSettings = new(true, false, preferred) }, ct);
        await plans.SetActiveAsync(preferred, 1, false, ct);
        Assert.Null(await plans.SuggestedAsync(equipment, ct));
        await plans.SetActiveAsync(preferred, 2, true, ct);

        var request = new ClimateMaintenanceApplyInput(Guid.NewGuid(), 1, equipment, admin.User.Id, null, today, OnlyWithoutRoutines: true);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => plans.ApplyAsync(specific, request, ct));
        var id = await plans.ApplyAsync(preferred, request, ct);
        Assert.Equal(id, await plans.ApplyAsync(preferred, request, ct));
        Assert.Empty(await plans.SuggestionsWithoutRoutinesAsync([equipment], ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => plans.ApplyAsync(preferred, request with { Operation = Guid.NewGuid() }, ct));

        var sibling = admin.Units.First(unit => unit.Active && unit.BranchId != admin.BranchId);
        var other = await SignIn(db, "admin", sibling.CompanyId, sibling.BranchId);
        var otherAssets = new ClimateAssets(db, other, new(db, other), product);
        await Assert.ThrowsAsync<InvalidData>(() => otherAssets.SaveAsync(ClimateAssets.EquipmentTypes, null, typeInput, ct));
        await Assert.ThrowsAsync<MissingRecord>(() => otherAssets.SaveAsync(ClimateAssets.EquipmentTypes, type, automatic.Form, ct));
        await tx.RollbackAsync(ct);
    }
}
