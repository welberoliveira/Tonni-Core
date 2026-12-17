using System.Data;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task SecurityClientInitialAddressSavesAtomicallyAndReusesTheAddressOnRetry()
    {
        await using var db = Open("seguranca");
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var matrix = await SignIn(db, "admin");
        var company = new CompanyService(db, matrix, new(db, matrix));
        var directory = new ClientDirectory(db, matrix, new(db, matrix));
        var stamp = Guid.NewGuid().ToString("N")[..8];
        var name = "Cliente fictício com endereço " + stamp;
        var address = new SecurityClientAddressInput("30100010", "Rua Fictícia", "10", "Sala 2", "Centro", "Belo Horizonte", "mg");
        var input = new ClientInput(name, null, "", "Recepção", "ficticio@example.invalid", InitialAddress: address);
        await Assert.ThrowsAsync<InvalidData>(() => company.AddClientAsync(input with
            { InitialAddress = address with { State = "XX" } }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => company.AddClientAsync(input with { Email = "inválido" }, ct));
        Assert.Empty(await company.SecurityClientsAsync(new(Name: name), 0, 10, ct));
        Assert.DoesNotContain(db.ChangeTracker.Entries(), entry => entry.State == EntityState.Added);

        var customer = await company.AddClientAsync(input, ct);
        var registered = await company.SecurityClientAsync(customer, ct);
        Assert.Equal("Rua Fictícia, 10", registered.Address);
        Assert.Equal("Belo Horizonte/MG", Assert.Single(registered.Cities!).Label);
        var first = Assert.Single(await directory.ActiveAddressesAsync(customer, ct));
        Assert.Equal(("Endereço de referência", "30100-010", "Sala 2", "MG"), (first.Name, first.PostalCode, first.Complement, first.State));
        var retry = input with { InitialAddress = address with { PostalCode = "30100-010", Street = "Rua Fictícia " } };
        Assert.Equal(customer, await company.AddClientAsync(retry, ct));
        Assert.Equal(first.Id, Assert.Single(await directory.ActiveAddressesAsync(customer, ct)).Id);

        await directory.SetActiveAsync<ClientAddress>(first.Id, false, first.Version, ct);
        await Assert.ThrowsAsync<InvalidData>(() => company.AddClientAsync(retry, ct));
        Assert.Empty(await directory.ActiveAddressesAsync(customer, ct));
        await directory.SetActiveAsync<ClientAddress>(first.Id, true, first.Version + 1, ct);
        var secondAddress = address with { Street = "Rua do Depósito", Number = "29", City = "Contagem", Complement = "Portão lateral" };
        Assert.Equal(customer, await company.AddClientAsync(input with {
            Address = "Referência que não deve substituir a matriz", Contact = "Outro contato", InitialAddress = secondAddress
        }, ct, preserveExistingBranchDetails: true));
        Assert.Equal(2, (await directory.ActiveAddressesAsync(customer, ct)).Count);
        var matrixClient = await company.SecurityClientAsync(customer, ct);
        Assert.Equal(("Rua Fictícia, 10", "Recepção"), (matrixClient.Address, matrixClient.Contact));
        Assert.Equal(["Belo Horizonte/MG", "Contagem/MG"], matrixClient.Cities!.Select(city => city.Label));
        await Assert.ThrowsAsync<InvalidData>(() => company.EditClientAsync(customer, input, matrixClient.Version, matrixClient.CompanyVersion, ct));

        var branchId = await company.AddBranchAsync("Filial fictícia " + stamp, "Sabará", ct);
        var branch = await SignIn(db, "admin", matrix.CompanyId, branchId);
        var branchCompany = new CompanyService(db, branch, new(db, branch));
        var branchDirectory = new ClientDirectory(db, branch, new(db, branch));
        var branchCustomer = await branchCompany.AddClientAsync(input with { InitialAddress = secondAddress with { City = "Sabará" } }, ct);
        var branchClient = await branchCompany.SecurityClientAsync(branchCustomer, ct);
        Assert.NotEqual(customer, branchCustomer);
        Assert.Equal(matrixClient.Id, branchClient.Id);
        Assert.Equal("Sabará/MG", Assert.Single(branchClient.Cities!).Label);
        await Assert.ThrowsAsync<MissingRecord>(() => branchCompany.SecurityClientAsync(customer, ct));
        var branchAddress = Assert.Single(await branchDirectory.ActiveAddressesAsync(branchCustomer, ct));
        Assert.Equal("Portão lateral", branchAddress.Complement);
        await branchDirectory.SaveAddressAsync(branchAddress.Id, new(branchCustomer, branchAddress.Name, branchAddress.PostalCode,
            branchAddress.Street, branchAddress.Number, branchAddress.District, branchAddress.City, branchAddress.State, branchAddress.Version,
            Complement: ""), ct);
        Assert.Null(Assert.Single(await branchDirectory.ActiveAddressesAsync(branchCustomer, ct)).Complement);
        await transaction.RollbackAsync(ct);
    }
}
