using System.Data;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task SecurityEquipmentFromClientKeepsTheInstallationAndRejectsAnotherClient()
    {
        var product = Products.Find("seguranca")!;
        await using var db = Open(product.Slug);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var admin = await SignIn(db, "admin");
        var audit = new AccessService(db, admin);
        var company = new CompanyService(db, admin, audit);
        var operations = new SecurityOperations(db, admin, audit, new WorkService(db, admin, audit, product), product);
        var assets = new SecurityAssets(db, admin, audit, operations);
        var directory = new ClientDirectory(db, admin, audit);
        var stamp = Guid.NewGuid().ToString("N")[..8];
        var customer = await company.AddClientAsync(new("Cliente fictício " + stamp, null, "Sede de referência", "", ""), ct);
        var other = await company.AddClientAsync(new("Outro cliente fictício " + stamp, null, "Endereço de outro cliente", "", ""), ct);

        var firstAddress = await directory.SaveAddressAsync(null, new(customer, "Depósito", "30100-001", "Rua Depósito", "2", null, "Belo Horizonte", "MG"), ct);
        var removedAddress = await directory.SaveAddressAsync(null, new(customer, "Endereço antigo", "30100-002", "Rua Antiga", "90", null, "Belo Horizonte", "MG"), ct);
        await directory.SetActiveAsync<ClientAddress>(removedAddress, false, 1, ct);
        await directory.SaveAddressAsync(null, new(other, "Sede", "30100-003", "Rua de outro cliente", "13", null, "Belo Horizonte", "MG"), ct);
        Assert.Equal(firstAddress, Assert.Single(await directory.ActiveAddressesAsync(customer, ct)).Id);

        var main = await operations.SaveSiteAsync(null, new(customer, "Sede", "Endereço da sede", null, null, null), ct);
        var warehouse = await operations.SaveSiteAsync(null, new(customer, "Depósito", null, null, null, null,
            AddressDetails: new("30100-001", "Rua Depósito", "2", City: "Belo Horizonte", State: "MG")), ct);
        var external = await operations.SaveSiteAsync(null, new(other, "Sede externa", "Endereço externo", null, null, null), ct);
        await Assert.ThrowsAsync<InvalidData>(() => operations.SaveSystemAsync(null,
            new(external, "Sistema incorreto", "CFTV", null, null, null, null, null), ct, expectedClient: customer));
        var firstSystem = await operations.SaveSystemAsync(null, new(main, "Sistema matriz", "CFTV", null, null, null, null, null), ct);
        var warehouseSystem = await operations.SaveSystemAsync(null, new(warehouse, "Sistema depósito", "Alarme", null, null, null, null, null), ct, expectedClient: customer);
        var otherSystem = await operations.SaveSystemAsync(null, new(external, "Sistema externo", "CFTV", null, null, null, null, null), ct);

        var offeredSites = await operations.ActiveAssetSitesAsync(customer, ct);
        Assert.Equal(new[] { warehouse, main }, offeredSites.Select(row => row.Site.Id));
        var offeredSystems = await operations.SystemOptionsAsync(ct, client: customer);
        Assert.Contains(offeredSystems, row => row.Id == firstSystem);
        Assert.Contains(offeredSystems, row => row.Id == warehouseSystem);
        Assert.DoesNotContain(offeredSystems, row => row.Id == otherSystem);

        var equipment = new SecurityAssetInput(warehouse, warehouseSystem, "Sensor " + stamp, null, null, null, null, null, null, null);
        await Assert.ThrowsAsync<InvalidData>(() => assets.SaveAsync(null, equipment with { SiteId = main }, ct, expectedClient: customer));
        await Assert.ThrowsAsync<InvalidData>(() => assets.SaveAsync(null, equipment with { SiteId = external, SystemId = otherSystem },
            ct, expectedClient: customer));
        var registered = await assets.SaveAsync(null, equipment, ct, expectedClient: customer);
        var row = await assets.DetailAsync(registered, ct);
        Assert.Equal(customer, row.ClientUnitId);
        Assert.Equal(warehouse, row.Asset.SiteId);
        Assert.Equal(warehouseSystem, row.Asset.SystemId);
        Assert.Equal("Rua Depósito, 2 · Belo Horizonte/MG · 30100-001", row.SiteAddress);
        Assert.Equal("Sede de referência", (await company.ClientAsync(customer, ct)).Address);
        Assert.Equal(registered, Assert.Single(await assets.ListAsync(new SecurityAssetFilter(ClientUnitId: customer), 0, 10, ct)).Asset.Id);

        var otherOwner = await db.Memberships.IgnoreQueryFilters()
            .FirstAsync(row => row.AccountId == admin.User.Id && row.Active && row.CompanyId != admin.CompanyId, ct);
        var isolated = await SignIn(db, "admin", otherOwner.CompanyId, otherOwner.BranchId);
        var isolatedAudit = new AccessService(db, isolated);
        var isolatedCompany = new CompanyService(db, isolated, isolatedAudit);
        await Assert.ThrowsAsync<MissingRecord>(() => isolatedCompany.ClientAsync(customer, ct));
        var isolatedOperations = new SecurityOperations(db, isolated, isolatedAudit, new WorkService(db, isolated, isolatedAudit, product), product);
        Assert.Empty(await isolatedOperations.ActiveAssetSitesAsync(customer, ct));
        Assert.Empty(await isolatedOperations.SystemOptionsAsync(ct, client: customer));
        await transaction.RollbackAsync(ct);
    }
}
