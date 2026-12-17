using System.Data;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task ClimateCatalogReferencesKeepModelsScopedAndPreserveRecordedOrderNames()
    {
        var product = Products.Find("climatizacao")!;
        await using var db = Open(product.Slug);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var access = await SignIn(db, "admin");
        var audit = new AccessService(db, access);
        var service = new ClimateAssets(db, access, audit, product);
        var work = new WorkService(db, access, audit, product);
        var mark = Guid.NewGuid().ToString("N")[..8];
        var makerName = "Fabricante fictício " + mark;
        var typeName = "Tipo fictício " + mark;
        var manufacturer = await service.SaveAsync(ClimateAssets.Manufacturers, null, new() { Name = makerName }, ct);
        var type = await service.SaveAsync(ClimateAssets.EquipmentTypes, null, new() { Name = typeName }, ct);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => service.SaveAsync(ClimateAssets.Manufacturers, null, new() { Name = " " + makerName + " " }, ct));
        await Assert.ThrowsAsync<MissingRecord>(() => service.GetAsync(ClimateAssets.Manufacturers, type, ct));
        Assert.Equal(manufacturer, Assert.Single(await service.ListAsync(ClimateAssets.Manufacturers, mark, false, null, 1, ct)).Id);
        var modelCode = "CX-" + mark;
        var input = new ClimateInput { Name = "Modelo fictício " + mark, ManufacturerId = manufacturer, EquipmentTypeId = type,
            ModelCode = " " + modelCode + " ", Capacity = 18000, Refrigerant = "R-32" };
        await Assert.ThrowsAsync<InvalidData>(() => service.SaveAsync("modelos-equipamentos", null, input with { ModelCode = new string('A', 65) }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => service.SaveAsync("modelos-equipamentos", null, input with { ModelCode = "LX\n1800" }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => service.SaveAsync("modelos-equipamentos", null, input with { ManufacturerId = type }, ct));
        var model = await service.SaveAsync("modelos-equipamentos", null, input, ct);
        var before = await service.GetAsync("modelos-equipamentos", model, ct);
        Assert.Equal(makerName, before.Form.Manufacturer);
        Assert.Equal(typeName, before.Form.Kind);
        Assert.Equal(modelCode, before.Form.ModelCode);
        Assert.Equal(model, Assert.Single((await service.ModelsPageAsync(new(Search: modelCode[1..]), ct)).Rows).Id);
        Assert.EndsWith(" · " + modelCode, Assert.Single(await service.ModelsAsync(ct), option => option.Id == model).Label);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => service.SaveAsync("modelos-equipamentos", null,
            input with { Name = "Duplicado " + mark, ModelCode = modelCode.ToLowerInvariant() }, ct));
        Assert.Equal(model, Assert.Single(await service.ListAsync("modelos-equipamentos", typeName, false, type, 1, ct)).Id);
        var client = await new CompanyService(db, access, audit).AddClientAsync(new("Cliente " + mark, null, "Rua fictícia", "Contato fictício", ""), ct);
        var place = await service.SaveAsync("locais", null, new() { ParentId = client, Name = "Local de teste", Address = "Rua fictícia" }, ct);
        var room = await service.SaveAsync("ambientes", null, new() { ParentId = place, Name = "Sala de teste", Kind = "Serviços" }, ct);
        var equipment = await service.SaveAsync("equipamentos", null,
            new() { ParentId = room, ModelId = model, Code = "QA-CLIMA-" + mark, Serial = "SERIE-" + mark }, ct);
        Assert.Equal(equipment, Assert.Single((await service.EquipmentPageAsync(modelCode, room, client, "Todos", null, 1, ct)).Rows).Id);
        var equipmentPdf = System.Text.Encoding.Latin1.GetString((await service.EquipmentPdfAsync(equipment, ct)).Content);
        Assert.Contains("Código do modelo: " + modelCode, equipmentPdf);
        var order = await work.CreateAsync(new("Ordem fictícia " + mark, client, access.User.Id, WorkshopPayables.Today, equipment), ct);
        Assert.Equal(makerName, (await work.GetAsync(order, false, ct)).ClimateEquipment!.Manufacturer);
        await Assert.ThrowsAsync<InvalidData>(() => service.SetActiveAsync(ClimateAssets.Manufacturers, manufacturer, false, 1, ct));
        var revisedName = makerName + " revisado";
        await service.SaveAsync(ClimateAssets.Manufacturers, manufacturer, new() { Name = revisedName, Version = 1 }, ct);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => service.SaveAsync("modelos-equipamentos", model, before.Form, ct));
        Assert.Equal(revisedName, (await service.SnapshotAsync(equipment, ct)).Manufacturer);
        Assert.Equal(makerName, (await work.GetAsync(order, false, ct)).ClimateEquipment!.Manufacturer);
        Assert.Equal(18000, (await service.SnapshotAsync(equipment, ct)).Capacity);
        Assert.Equal("R-32", (await service.SnapshotAsync(equipment, ct)).Refrigerant);
        var currentModel = (await service.GetAsync("modelos-equipamentos", model, ct)).Form;
        await service.SaveAsync("modelos-equipamentos", model, currentModel with { ModelCode = null }, ct);
        var legacyUpdate = (await service.GetAsync("modelos-equipamentos", model, ct)).Form;
        Assert.Equal(modelCode, legacyUpdate.ModelCode);
        await service.SaveAsync("modelos-equipamentos", model, legacyUpdate with { ModelCode = "Revisado-" + mark }, ct);
        Assert.Equal("Revisado-" + mark, (await service.SnapshotAsync(equipment, ct)).ModelCode);
        Assert.Equal(modelCode, (await work.GetAsync(order, false, ct)).ClimateEquipment!.ModelCode);

        // Os nomes continuam aceitos por integrações que enviam o contrato anterior.
        var spareType = await service.SaveAsync(ClimateAssets.EquipmentTypes, null, new() { Name = "Outro tipo " + mark }, ct);
        var spare = await service.SaveAsync("modelos-equipamentos", null, new()
        { Name = "Modelo reserva " + mark, Manufacturer = revisedName, Kind = "Outro tipo " + mark }, ct);
        var spareForm = (await service.GetAsync("modelos-equipamentos", spare, ct)).Form;
        Assert.Equal(spareType, spareForm.EquipmentTypeId);
        Assert.Null(spareForm.ModelCode);
        await service.SaveAsync("modelos-equipamentos", spare, spareForm with { ModelCode = modelCode }, ct);
        await service.SaveAsync("modelos-equipamentos", spare, spareForm with { ModelCode = "", Version = 2 }, ct);
        Assert.Null((await service.GetAsync("modelos-equipamentos", spare, ct)).Form.ModelCode);
        await service.SetActiveAsync("modelos-equipamentos", spare, false, 3, ct);
        await service.SetActiveAsync(ClimateAssets.EquipmentTypes, spareType, false, 1, ct);
        Assert.DoesNotContain(await service.ReferenceChoicesAsync(ClimateAssets.EquipmentTypes, ct), row => row.Id == spareType);
        var allTypes = await service.ListAsync(ClimateAssets.EquipmentTypes, mark, false, null, 1, ct, "Todos", 10);
        Assert.Equal(2, allTypes.Count);
        Assert.Equal(spareType, Assert.Single(allTypes, row => !row.Active).Id);
        Assert.Equal(new(1, 1), await service.ReferenceCountsAsync(ClimateAssets.EquipmentTypes, mark, ct));
        await Assert.ThrowsAsync<InvalidData>(() => service.SetActiveAsync("modelos-equipamentos", spare, true, 4, ct));
        await service.SetActiveAsync(ClimateAssets.EquipmentTypes, spareType, true, 2, ct);
        await service.SetActiveAsync("modelos-equipamentos", spare, true, 4, ct);

        var other = access.Units.First(row => row.CompanyId == access.CompanyId && row.BranchId != access.BranchId && row.Can(Permission.Operations));
        var sibling = await SignIn(db, "admin", other.CompanyId, other.BranchId);
        var outside = new ClimateAssets(db, sibling, new(db, sibling), product);
        await Assert.ThrowsAsync<MissingRecord>(() => outside.GetAsync(ClimateAssets.Manufacturers, manufacturer, ct));
        await Assert.ThrowsAsync<InvalidData>(() => outside.SaveAsync("modelos-equipamentos", null, input, ct));

        var branch = await new CompanyService(db, sibling, new(db, sibling)).AddBranchAsync("Filial fictícia " + mark, "Contagem", ct);
        var newAccess = await SignIn(db, "admin", sibling.CompanyId, branch);
        var newCatalog = new ClimateAssets(db, newAccess, new(db, newAccess), product);
        Assert.Equal(ClimateReference.DefaultTypes.Order(), (await newCatalog.ReferenceChoicesAsync(ClimateAssets.EquipmentTypes, ct))
            .Select(row => row.Label).Order());
        Assert.Empty(await newCatalog.ReferenceChoicesAsync(ClimateAssets.Manufacturers, ct));
        Assert.Empty((await newCatalog.ModelsPageAsync(new(Search: modelCode), ct)).Rows);
        var localCopy = await newCatalog.SaveAsync("modelos-equipamentos", null, new()
            { Name = "Modelo de outra filial " + mark, Manufacturer = revisedName, Kind = "Split", ModelCode = modelCode }, ct);
        Assert.Equal(localCopy, Assert.Single((await newCatalog.ModelsPageAsync(new(Search: modelCode), ct)).Rows).Id);
        await transaction.RollbackAsync(ct);
    }
}
