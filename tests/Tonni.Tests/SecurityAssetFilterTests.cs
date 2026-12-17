using System.Data;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task SecurityAssetFiltersCombineClientSituationAndInstallationWithoutCrossingCompanies()
    {
        var product = Products.Find("seguranca")!;
        await using var db = Open(product.Slug);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var admin = await SignIn(db, "admin");
        var audit = new AccessService(db, admin);
        var operations = new SecurityOperations(db, admin, audit, new(db, admin, audit, product), product);
        var assets = new SecurityAssets(db, admin, audit, operations);
        var company = new CompanyService(db, admin, audit);
        var stamp = Guid.NewGuid().ToString("N")[..8];
        var customer = await company.AddClientAsync(new("Cliente fictício dos filtros " + stamp, null, "Rua de teste", "", ""), ct);
        var unrelated = await company.AddClientAsync(new("Outro cliente fictício " + stamp, null, "Rua de teste", "", ""), ct);
        var site = await operations.SaveSiteAsync(null, new(customer, "Portaria fictícia", "Rua de teste", null, null, null), ct);
        var retiredSite = await operations.SaveSiteAsync(null, new(customer, "Garagem fictícia", "Rua de teste", null, null, null), ct);
        var otherSite = await operations.SaveSiteAsync(null, new(unrelated, "Outra unidade fictícia", "Rua de teste", null, null, null), ct);
        var system = await operations.SaveSystemAsync(null, new(site, "CFTV ativo", "CFTV", 3, null, "IP", null, null), ct);
        var retiredSystem = await operations.SaveSystemAsync(null, new(retiredSite, "CFTV antigo", "CFTV", 3, null, "IP", null, null), ct);
        var otherSystem = await operations.SaveSystemAsync(null, new(otherSite, "CFTV de outro cliente", "CFTV", 3, null, "IP", null, null), ct);

        var input = new SecurityAssetInput(site, system, "Câmera A " + stamp, null, 4, null, null, null, null, null);
        var active = await assets.SaveAsync(null, input, ct);
        var archived = await assets.SaveAsync(null, input with { SiteId = retiredSite, SystemId = retiredSystem, Name = "Câmera B " + stamp }, ct);
        await assets.SaveAsync(null, input with { SiteId = otherSite, SystemId = otherSystem, Name = "Câmera C " + stamp }, ct);
        await assets.SetActiveAsync(archived, false, 1, ct);
        await operations.SetSystemActiveAsync(retiredSystem, false, 1, ct);
        await operations.SetSiteActiveAsync(retiredSite, false, 1, ct);

        var filters = SecurityAssetFilter.FromQuery(stamp, customer, null, null, "todos", false);
        var visible = await assets.ListAsync(filters, 0, 10, ct);
        Assert.Equal(new[] { active, archived }, visible.Select(row => row.Asset.Id));
        Assert.All(visible, row => Assert.Equal(customer, row.ClientUnitId));
        Assert.Equal(active, Assert.Single(await assets.ListAsync(filters with { Active = true }, 0, 10, ct)).Asset.Id);
        Assert.Equal(archived, Assert.Single(await assets.ListAsync(filters with { Active = false }, 0, 10, ct)).Asset.Id);
        Assert.Equal(archived, Assert.Single(await assets.ListAsync(filters, 1, 1, ct)).Asset.Id);
        Assert.Equal(archived, Assert.Single(await assets.ListAsync(filters with { SiteId = retiredSite, SystemId = retiredSystem }, 0, 10, ct)).Asset.Id);
        Assert.Empty(await assets.ListAsync(filters with { SystemId = otherSystem }, 0, 10, ct));
        Assert.Equal(archived, Assert.Single(await assets.ListAsync(stamp, retiredSite, retiredSystem, true, 0, 10, ct)).Asset.Id);
        Assert.Null(SecurityAssetFilter.FromQuery(null, null, null, null, "todos", true).Active);
        Assert.Throws<InvalidData>(() => SecurityAssetFilter.FromQuery(null, null, null, null, "outra", false));

        Assert.Contains(await assets.FilterClientsAsync(ct), entry => entry.Id == customer);
        Assert.DoesNotContain(await operations.SiteOptionsAsync(ct), entry => entry.Id == retiredSite);
        Assert.Contains(await operations.SiteOptionsAsync(ct, includeArchived: true), entry => entry.Id == retiredSite && entry.ParentId == customer);
        Assert.DoesNotContain(await operations.SystemOptionsAsync(ct), entry => entry.Id == retiredSystem);
        Assert.Contains(await operations.SystemOptionsAsync(ct, includeArchived: true), entry => entry.Id == retiredSystem && entry.ParentId == retiredSite);

        var alternate = await db.Memberships.IgnoreQueryFilters()
            .FirstAsync(row => row.AccountId == admin.User.Id && row.Active && row.CompanyId != admin.CompanyId, ct);
        var other = await SignIn(db, "admin", alternate.CompanyId, alternate.BranchId);
        var otherAudit = new AccessService(db, other);
        var otherOperations = new SecurityOperations(db, other, otherAudit, new(db, other, otherAudit, product), product);
        var scopedAssets = new SecurityAssets(db, other, otherAudit, otherOperations);
        Assert.Empty(await scopedAssets.ListAsync(filters, 0, 10, ct));
        Assert.DoesNotContain(await scopedAssets.FilterClientsAsync(ct), entry => entry.Id == customer);
        await transaction.RollbackAsync(ct);
    }
}
