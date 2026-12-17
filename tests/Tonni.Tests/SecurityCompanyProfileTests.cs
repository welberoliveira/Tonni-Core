using System.Data;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task SecurityCompanyProfilePreservesAccountEmailAndLegacyCompanyUpdates()
    {
        await using var db = Open("seguranca");
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var admin = await SignIn(db, "admin");
        var service = new CompanyService(db, admin, new(db, admin));
        var before = await service.SecurityCompanyAsync(ct);
        var emailBefore = await db.Credentials.AsNoTracking().Where(row => row.AccountId == admin.User.Id).Select(row => row.Email).SingleAsync(ct);
        var input = new SecurityCompanyProfile(" Nome fantasia fictício ", "Comercial@EXAMPLE.INVALID", "(31) 99890-3210",
            new("30000001", "Rua fictícia", "10", "Centro", "Belo Horizonte", "mg"));

        await Assert.ThrowsAsync<InvalidData>(() => service.UpdateCompanyAsync(before.Name, before.TaxId, before.Version, ct,
            input with { Address = input.Address! with { State = "XX" } }));
        await Assert.ThrowsAsync<InvalidData>(() => service.UpdateCompanyAsync(before.Name, before.TaxId, before.Version, ct,
            input with { Email = "sem arroba" }));
        Assert.Equal(before.Version, (await service.SecurityCompanyAsync(ct)).Version);

        await service.UpdateCompanyAsync("Razão social fictícia", before.TaxId, before.Version, ct, input);
        var saved = await service.SecurityCompanyAsync(ct);
        Assert.Equal("Nome fantasia fictício", saved.SecurityProfile!.TradeName);
        Assert.Equal("comercial@example.invalid", saved.SecurityProfile.Email);
        Assert.Equal("+5531998903210", saved.SecurityProfile.Mobile);
        Assert.Equal(new SecurityCompanyAddress("30000-001", "Rua fictícia", "10", "Centro", "Belo Horizonte", "MG"), saved.SecurityProfile.Address);
        Assert.Equal(before.Version + 1, saved.Version);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => service.UpdateCompanyAsync(before.Name, before.TaxId, before.Version, ct));

        await service.UpdateCompanyAsync("Razão alterada pelo cliente anterior", before.TaxId, saved.Version, ct);
        var legacy = await service.SecurityCompanyAsync(ct);
        Assert.Equal(saved.SecurityProfile, legacy.SecurityProfile);
        Assert.Equal("Razão alterada pelo cliente anterior", legacy.Name);
        Assert.Equal(emailBefore, await db.Credentials.AsNoTracking().Where(row => row.AccountId == admin.User.Id).Select(row => row.Email).SingleAsync(ct));

        var other = await SignIn(db, "tecnico", admin.CompanyId, admin.BranchId);
        var unauthorized = new CompanyService(db, other, new(db, other));
        await Assert.ThrowsAsync<AccessDenied>(() => unauthorized.SecurityCompanyAsync(ct));
        await Assert.ThrowsAsync<AccessDenied>(() => unauthorized.UpdateCompanyAsync("Nome fictício", before.TaxId, legacy.Version, ct, input));
        Assert.All(await db.Audit.Where(row => row.EntityId == before.Id && row.Action.StartsWith("empresa.")).ToListAsync(ct),
            row => Assert.Null(row.Detail));
        await transaction.RollbackAsync(ct);
    }
}
