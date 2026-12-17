using System.Data;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task SecurityAssetStatusProtectsNewLinksAndKeepsExistingOnes()
    {
        var product = Products.Find("seguranca")!;
        await using var db = Open(product.Slug);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var admin = await SignIn(db, "admin");
        var audit = new AccessService(db, admin);
        var clients = new CompanyService(db, admin, audit);
        var work = new WorkService(db, admin, audit, product);
        var operations = new SecurityOperations(db, admin, audit, work, product);
        var assets = new SecurityAssets(db, admin, audit, operations);
        var stamp = Guid.NewGuid().ToString("N")[..8];
        var client = await clients.AddClientAsync(new("Cliente fictício " + stamp, null, "Rua fictícia", "", ""), ct);
        var site = await operations.SaveSiteAsync(null, new(client, "Local fictício", "Rua fictícia", null, null, null), ct);
        var system = await operations.SaveSystemAsync(null, new(site, "CFTV fictício", "CFTV", 4, null, "IP", null, null), ct);
        var input = new SecurityAssetInput(site, system, "Câmera fictícia " + stamp, "TESTE-" + stamp, 4,
            "Ethernet / IP", "ID TESTE", "2 TB", "10 dias", new(2029, 1, 1), Active: false);
        var id = await assets.SaveAsync(null, input, ct, expectedClient: client);
        var inactive = (await assets.DetailAsync(id, ct)).Asset;
        Assert.False(inactive.Active);
        Assert.Empty(await assets.ListAsync(new SecurityAssetFilter(stamp, client, site, system), 0, 20, ct));
        Assert.Equal(id, Assert.Single(await assets.ListAsync(new SecurityAssetFilter(stamp, client, site, system, false), 0, 20, ct)).Asset.Id);
        Assert.DoesNotContain(await assets.OptionsAsync(ct), asset => asset.Id == id);
        await Assert.ThrowsAsync<InvalidData>(() => assets.SaveAsync(id, input with { Active = null, Version = inactive.Version }, ct));

        var incident = new OccurrenceInput(site, system, "Falha de imagem", "Normal", null, "Ocorrência fictícia", AssetId: id);
        var order = new NewWork("Ordem fictícia " + stamp, client, null, SecurityScheduling.LocalDate(DateTimeOffset.UtcNow).AddDays(1),
            SecurityAssetId: id);
        await Assert.ThrowsAsync<InvalidData>(() => operations.SaveOccurrenceAsync(null, incident, ct));
        await Assert.ThrowsAsync<InvalidData>(() => work.CreateAsync(order, ct));

        var parent = (await operations.SystemAsync(system, ct)).System;
        await operations.SetSystemActiveAsync(system, false, parent.Version, ct);
        var blocked = await Assert.ThrowsAsync<InvalidData>(() => assets.SaveAsync(id, input with { Active = true, Version = inactive.Version }, ct));
        Assert.Contains("sistema ativo", blocked.Message);
        var inactiveEdit = input with { Name = input.Name + " revisada", Version = inactive.Version };
        await assets.SaveAsync(id, inactiveEdit, ct);
        Assert.False((await assets.DetailAsync(id, ct)).Asset.Active);
        await operations.SetSystemActiveAsync(system, true, parent.Version + 1, ct);

        var current = (await assets.DetailAsync(id, ct)).Asset;
        await Assert.ThrowsAsync<ConcurrentEdit>(() => assets.SaveAsync(id, input with { Active = true, Version = inactive.Version }, ct));
        await assets.SaveAsync(id, inactiveEdit with { Active = true, Version = current.Version }, ct);
        var active = (await assets.DetailAsync(id, ct)).Asset;
        Assert.Equal(inactive.Number, active.Number);
        Assert.True(active.Active);
        var incidentId = await operations.SaveOccurrenceAsync(null, incident, ct);
        var orderId = await work.CreateAsync(order, ct);
        await assets.SaveAsync(id, inactiveEdit with { Version = active.Version }, ct);
        var kept = await work.GetAsync(orderId, false, ct);
        await work.EditAsync(orderId, new("Ordem atualizada", client, null, order.Due, kept.Order.Version,
            SecurityAssetId: id, ReplaceSecurityDetails: true), ct);
        Assert.Equal(id, (await work.GetAsync(orderId, false, ct)).SecurityEquipment!.Primary!.Id);
        var oldIncident = (await operations.OccurrenceAsync(incidentId, ct)).Occurrence;
        await operations.SaveOccurrenceAsync(incidentId, incident with { Description = "Descrição fictícia atualizada", Version = oldIncident.Version }, ct);
        Assert.Equal(id, (await operations.OccurrenceAsync(incidentId, ct)).Occurrence.AssetId);
        Assert.Equal(2, await db.Audit.CountAsync(row => row.EntityId == id && row.Action == "seguranca.equipamento_arquivar", ct));
        Assert.Equal(1, await db.Audit.CountAsync(row => row.EntityId == id && row.Action == "seguranca.equipamento_restaurar", ct));

        await transaction.RollbackAsync(ct);
    }
}
