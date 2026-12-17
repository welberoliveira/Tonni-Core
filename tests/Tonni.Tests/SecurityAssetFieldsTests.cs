using System.Data;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task SecurityAssetFieldsApplyCompanyRequirementsAndReuseTheInstallationAddress()
    {
        var product = Products.Find("seguranca")!;
        await using var db = Open(product.Slug);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var technician = await SignIn(db, "tecnico");
        var admin = await SignIn(db, "admin", technician.CompanyId, technician.BranchId);
        var audit = new AccessService(db, admin);
        var work = new WorkService(db, admin, audit, product);
        var operations = new SecurityOperations(db, admin, audit, work, product);
        var assets = new SecurityAssets(db, admin, audit, operations);
        var stamp = Guid.NewGuid().ToString("N")[..8];
        var name = "Cliente fictício técnico " + stamp;
        var client = await new CompanyService(db, admin, audit).AddClientAsync(new(name, null, "Rua de teste", "", ""), ct);
        var address = new SecuritySiteAddress("30100010", "Rua Fictícia", "41", "Sala 2", "Centro", "Belo Horizonte", "mg");
        var siteInput = new SecuritySiteInput(client, "Portaria fictícia", null, null, null, null, AddressDetails: address);
        await Assert.ThrowsAsync<InvalidData>(() => operations.SaveSiteAsync(null,
            siteInput with { AddressDetails = address with { PostalCode = "3010001" } }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => operations.SaveSiteAsync(null,
            siteInput with { AddressDetails = address with { Number = "" } }, ct));
        var site = await operations.SaveSiteAsync(null, siteInput, ct);
        var location = (await operations.SiteAsync(site, ct)).Site;
        Assert.Equal("30100-010", location.AddressDetails!.PostalCode);
        Assert.Equal("MG", location.AddressDetails.State);
        var system = await operations.SaveSystemAsync(null, new(site, "CFTV de teste " + stamp, "CFTV", 8, "IP", "IP", null, null), ct);
        var warranty = new DateOnly(2029, 6, 6);
        var input = new SecurityAssetInput(site, system, "Gravador fictício " + stamp, "FICTICIO-" + stamp, 8,
            "Ethernet / IP", "ID-TESTE-01", "4 TB", "15 dias", warranty);
        var asset = await assets.SaveAsync(null, input, ct);
        var initial = await work.ReadSecurityAssetFieldsAsync(ct);
        await Assert.ThrowsAsync<InvalidData>(() => work.SaveSecurityAssetFieldsAsync(initial with { Required = ["siteId"] }, ct));
        await work.SaveSecurityAssetFieldsAsync(initial with { Required = ["model", "manufacturer", "connectedPoints"] }, ct);
        var revised = await work.ReadSecurityAssetFieldsAsync(ct);
        Assert.Equal(["manufacturer", "model", "connectedPoints"], revised.Required);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => work.SaveSecurityAssetFieldsAsync(initial, ct));
        var legacy = await assets.DetailAsync(asset, ct);
        Assert.Equal(initial.Version, legacy.Asset.FieldConfigurationVersion);
        var required = await Assert.ThrowsAsync<InvalidData>(() => assets.SaveAsync(asset, input with { Version = legacy.Asset.Version }, ct));
        Assert.Contains("Fabricante", required.Message);
        db.ChangeTracker.Clear();

        var specs = new SecurityAssetSpecifications("Fabricante de teste " + stamp, "Marca fictícia", "Modelo " + stamp, 0,
            "IP / PoE", "Bateria fictícia", new(2026, 6, 6), "Do cliente", "Armário CFTV", "Ficha fictícia de manutenção.");
        var edit = input with { Specifications = specs, Version = legacy.Asset.Version, FieldConfigurationVersion = revised.Version };
        await Assert.ThrowsAsync<ConcurrentEdit>(() => assets.SaveAsync(asset, edit with { FieldConfigurationVersion = initial.Version }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => assets.SaveAsync(asset, edit with { WarrantyUntil = new(2025, 1, 1) }, ct));
        db.ChangeTracker.Clear();
        await assets.SaveAsync(asset, edit, ct);
        var saved = await assets.DetailAsync(asset, ct);
        Assert.Equal(specs, SecurityAssetSpecifications.From(saved.Asset));
        Assert.Equal(revised.Version, saved.Asset.FieldConfigurationVersion);
        Assert.Equal(legacy.Asset.Number, saved.Asset.Number);
        Assert.Equal(name, saved.Client);
        Assert.Equal("Belo Horizonte", saved.AddressDetails!.City);
        Assert.Contains("Rua Fictícia, 41", saved.SiteAddress);
        Assert.Equal(asset, Assert.Single(await assets.ListAsync(stamp, site, system, false, 0, 10, ct)).Asset.Id);
        Assert.Equal(asset, Assert.Single(await assets.ListAsync(specs.Model, site, system, false, 0, 10, ct)).Asset.Id);

        await assets.SaveAsync(asset, input with { Version = saved.Asset.Version, Channels = 16 }, ct);
        Assert.Equal(specs, SecurityAssetSpecifications.From((await assets.DetailAsync(asset, ct)).Asset));
        await operations.SaveSiteAsync(site, siteInput with { Version = location.Version, Address = location.Address, AddressDetails = null }, ct);
        Assert.Equal("41", (await assets.DetailAsync(asset, ct)).AddressDetails!.Number);
        var occurrence = await operations.SaveOccurrenceAsync(null,
            new(site, system, "Falha de imagem", "Normal", null, "Ocorrência fictícia", AssetId: asset), ct);
        Assert.Equal(asset, (await operations.OccurrenceAsync(occurrence, ct)).Occurrence.AssetId);
        var otherMembership = await db.Memberships.IgnoreQueryFilters()
            .FirstAsync(row => row.AccountId == admin.User.Id && row.Active && row.CompanyId != admin.CompanyId, ct);
        var other = await SignIn(db, "admin", otherMembership.CompanyId, otherMembership.BranchId);
        var otherAudit = new AccessService(db, other);
        var otherWork = new WorkService(db, other, otherAudit, product);
        var otherOperations = new SecurityOperations(db, other, otherAudit, otherWork, product);
        var otherAssets = new SecurityAssets(db, other, otherAudit, otherOperations);
        Assert.DoesNotContain("manufacturer", (await otherAssets.FormConfigurationAsync(ct)).Required);
        await Assert.ThrowsAsync<MissingRecord>(() => otherAssets.DetailAsync(asset, ct));
        await SignIn(db, "tecnico", admin.CompanyId, admin.BranchId);
        var fieldWork = new WorkService(db, technician, new(db, technician), product);
        await Assert.ThrowsAsync<AccessDenied>(() => fieldWork.SaveSecurityAssetFieldsAsync(revised, ct));
        await transaction.RollbackAsync(ct);
    }
}
