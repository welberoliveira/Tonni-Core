using System.Data;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task SecurityClientProfileSharesTheAliasAndKeepsContactDetailsInTheBranch()
    {
        await using var db = Open("seguranca");
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var matrix = await SignIn(db, "admin");
        var company = new CompanyService(db, matrix, new(db, matrix));
        var stamp = Guid.NewGuid().ToString("N")[..8];
        var identity = new ClientInput("Cliente fictício " + stamp, null, "Endereço matriz", "", "");
        var alias = "Nome fantasia " + stamp;
        var local = new SecurityClientProfile(alias, "(31) 3000-0000", "(31) 90000-0000", "Observação da matriz\nLinha dois.");
        await Assert.ThrowsAsync<InvalidData>(() => company.AddClientAsync(identity with { SecurityProfile = local with { WhatsApp = "99999-0000" } }, ct));
        Assert.Empty(await company.SecurityClientsAsync(new(Name: stamp), 0, 10, ct));

        var matrixId = await company.AddClientAsync(identity with { SecurityProfile = local }, ct);
        var record = await company.SecurityClientAsync(matrixId, ct);
        Assert.Equal(local with { WhatsApp = "5531900000000" }, record.SecurityProfile);
        var found = Assert.Single(await company.SecurityClientsAsync(new(Name: alias), 0, 10, ct));
        Assert.Equal(matrixId, found.LocalId);
        Assert.Equal(new SecurityClientProfile(TradeName: alias), found.SecurityProfile);

        var branchId = await company.AddBranchAsync("Filial fictícia " + stamp, "Contagem", ct);
        var branch = await SignIn(db, "admin", matrix.CompanyId, branchId);
        var branchCompany = new CompanyService(db, branch, new(db, branch));
        var branchInput = identity with { Address = "Endereço filial" };
        var branchDelta = new SecurityClientProfile("Alias diferente", "(31) 3000-0010", "(31) 90000-0001", "Observação da filial");
        var branchClientId = await branchCompany.AddClientAsync(branchInput with { SecurityProfile = branchDelta }, ct);
        var branchRecord = await branchCompany.SecurityClientAsync(branchClientId, ct);
        Assert.Equal(record.Id, branchRecord.Id);
        Assert.Equal(branchDelta with { TradeName = alias, WhatsApp = "5531900000001" }, branchRecord.SecurityProfile);
        await Assert.ThrowsAsync<MissingRecord>(() => branchCompany.SecurityClientAsync(matrixId, ct));

        await branchCompany.EditClientAsync(branchClientId, branchInput,
            branchRecord.Version, branchRecord.CompanyVersion, ct);
        var preserved = await branchCompany.SecurityClientAsync(branchClientId, ct);
        Assert.Equal(branchRecord.SecurityProfile, preserved.SecurityProfile);
        var change = new SecurityClientProfile(TradeName: "Fantasia revisada " + stamp, Phone: "", Notes: "");
        await branchCompany.EditClientAsync(branchClientId, branchInput with { SecurityProfile = change },
            preserved.Version, preserved.CompanyVersion, ct);
        var changed = await branchCompany.SecurityClientAsync(branchClientId, ct);
        Assert.Equal(new SecurityClientProfile(change.TradeName, WhatsApp: "5531900000001"), changed.SecurityProfile);
        Assert.Equal(record.CompanyVersion + 1, changed.CompanyVersion);

        await SignIn(db, "admin", matrix.CompanyId, matrix.BranchId);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => company.EditClientAsync(matrixId,
            identity with { SecurityProfile = local }, record.Version, record.CompanyVersion, ct));
        var matrixAfter = await company.SecurityClientAsync(matrixId, ct);
        Assert.Equal(local with { TradeName = change.TradeName, WhatsApp = "5531900000000" }, matrixAfter.SecurityProfile);
        await Assert.ThrowsAsync<InvalidData>(() => company.EditClientAsync(matrixId,
            identity with { SecurityProfile = new(Notes: new string('a', 2001)) }, matrixAfter.Version, matrixAfter.CompanyVersion, ct));
        await company.AddClientAsync(identity with { SecurityProfile = new(TradeName: "Alias do atalho", Phone: "3333-9999") },
            ct, preserveExistingBranchDetails: true);
        Assert.Equal(matrixAfter.SecurityProfile, (await company.SecurityClientAsync(matrixId, ct)).SecurityProfile);
        await transaction.RollbackAsync(ct);
    }
}
