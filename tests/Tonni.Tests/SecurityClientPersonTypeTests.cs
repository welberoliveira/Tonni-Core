using System.Data;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task SecurityClientPersonTypeValidatesTheDocumentAndIsSharedByBranch()
    {
        await using var db = Open("seguranca");
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var matrix = await SignIn(db, "admin");
        var company = new CompanyService(db, matrix, new(db, matrix));
        var stamp = Guid.NewGuid().ToString("N")[..8];
        var prefix = "01" + Random.Shared.Next(100_000, 999_999).ToString(System.Globalization.CultureInfo.InvariantCulture);
        var cpf = prefix + "123";
        var cnpj = prefix + "000105";
        var input = new ClientInput("Ficha de tipo " + stamp, null, "Rua de referência", "", "");

        var business = new SecurityClientProfile(PersonType: SecurityClientTypes.Business);
        var individual = new SecurityClientProfile(PersonType: SecurityClientTypes.Individual);
        await Assert.ThrowsAsync<InvalidData>(() => company.AddClientAsync(input with { Document = cpf, SecurityProfile = business }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => company.AddClientAsync(input with { SecurityProfile = new(PersonType: "terceiro") }, ct));
        Assert.Empty(await company.SecurityClientsAsync(new(Name: input.Name), 0, 20, ct));

        var matrixId = await company.AddClientAsync(input, ct);
        var unclassified = await company.SecurityClientAsync(matrixId, ct);
        Assert.Null(unclassified.SecurityProfile?.PersonType);
        Assert.Equal(matrixId, await company.AddClientAsync(input with { SecurityProfile = business }, ct));
        var classified = await company.SecurityClientAsync(matrixId, ct);
        Assert.Equal(SecurityClientTypes.Business, classified.SecurityProfile?.PersonType);
        Assert.Equal(unclassified.CompanyVersion + 1, classified.CompanyVersion);
        Assert.Equal(SecurityClientTypes.Business,
            Assert.Single(await company.SecurityClientsAsync(new(Name: input.Name), 0, 20, ct)).SecurityProfile?.PersonType);

        var branchId = await company.AddBranchAsync("Filial de tipo " + stamp, "Contagem", ct);
        var branch = await SignIn(db, "admin", matrix.CompanyId, branchId);
        var branchCompany = new CompanyService(db, branch, new(db, branch));
        var local = input with { Address = "Endereço da filial" };
        await Assert.ThrowsAsync<InvalidData>(() => branchCompany.AddClientAsync(local with { SecurityProfile = individual }, ct));
        Assert.Empty(await branchCompany.SecurityClientsAsync(new(Name: input.Name), 0, 20, ct));
        var localId = await branchCompany.AddClientAsync(local, ct);
        var localRow = await branchCompany.SecurityClientAsync(localId, ct);
        Assert.Equal(classified.Id, localRow.Id);
        Assert.Equal(SecurityClientTypes.Business, localRow.SecurityProfile?.PersonType);
        await Assert.ThrowsAsync<InvalidData>(() => branchCompany.EditClientAsync(localId, local with { Document = cpf },
            localRow.Version, localRow.CompanyVersion, ct));
        await branchCompany.EditClientAsync(localId, local with { Document = cpf, SecurityProfile = individual },
            localRow.Version, localRow.CompanyVersion, ct);
        var edited = await branchCompany.SecurityClientAsync(localId, ct);
        Assert.Equal((cpf, SecurityClientTypes.Individual), (edited.Document, edited.SecurityProfile?.PersonType));
        Assert.Equal(localRow.CompanyVersion + 1, edited.CompanyVersion);
        await SignIn(db, "admin", matrix.CompanyId, matrix.BranchId);
        var matrixAfter = await company.SecurityClientAsync(matrixId, ct);
        Assert.Equal((cpf, SecurityClientTypes.Individual), (matrixAfter.Document, matrixAfter.SecurityProfile?.PersonType));
        Assert.Equal(input.Address, matrixAfter.Address);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => company.EditClientAsync(matrixId, input,
            classified.Version, classified.CompanyVersion, ct));

        var automatic = input with { Document = cpf, SecurityProfile = new(PersonType: "") };
        await company.EditClientAsync(matrixId, automatic, matrixAfter.Version, matrixAfter.CompanyVersion, ct);
        var reset = await company.SecurityClientAsync(matrixId, ct);
        Assert.Null(reset.SecurityProfile?.PersonType);
        Assert.Equal("Pessoa física", SecurityClientTypes.Label(reset.SecurityProfile?.PersonType, reset.Document));
        await company.EditClientAsync(matrixId, input with { Document = cnpj }, reset.Version, reset.CompanyVersion, ct);
        var legacy = await company.SecurityClientAsync(matrixId, ct);
        Assert.Null(legacy.SecurityProfile?.PersonType);
        Assert.Equal("Pessoa jurídica", SecurityClientTypes.Label(legacy.SecurityProfile?.PersonType, legacy.Document));
        await transaction.RollbackAsync(ct);
    }
}
