using System.Data;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task SecurityClientCitiesFollowTheAddressLifecycleAndBranch()
    {
        await using var db = Open("seguranca");
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var matrix = await SignIn(db, "admin");
        var company = new CompanyService(db, matrix, new(db, matrix));
        var directory = new ClientDirectory(db, matrix, new(db, matrix));
        var stamp = Guid.NewGuid().ToString("N")[..8];
        var customerName = "Cliente fictício com cidades " + stamp;
        var matrixId = await company.AddClientAsync(new(customerName, null, "Rua de referência, Betim", "", ""), ct);
        var withoutAddress = await company.AddClientAsync(new("Cliente fictício sem cidade " + stamp, null, "Outro endereço de referência", "", ""), ct);
        var branchId = await company.AddBranchAsync("Filial de teste " + stamp, "Sabará", ct);

        Task<Guid> AddAddressAsync(string label, string city, string state) =>
            directory.SaveAddressAsync(null, new(matrixId, label, "30000-001", "Logradouro fictício", "1", null, city, state), ct);

        var office = await AddAddressAsync("Sede", "Belo Horizonte", "MG");
        var sameCity = await AddAddressAsync("Portaria", "belo horizonte", "MG");
        var nextCity = await AddAddressAsync("Depósito", "Contagem", "MG");
        await AddAddressAsync("Loja no Piauí", "Bom Jesus", "PI");
        await AddAddressAsync("Loja em Minas", "Bom Jesus", "MG");
        Assert.Empty((await company.SecurityClientAsync(withoutAddress, ct)).Cities!);
        Assert.Equal(["Belo Horizonte/MG", "Bom Jesus/MG", "Bom Jesus/PI", "Contagem/MG"],
            (await company.SecurityClientAsync(matrixId, ct)).Cities!.Select(city => city.Label));
        var page = await company.SecurityClientsAsync(new(Name: customerName), 0, 1, ct);
        Assert.Equal((await company.SecurityClientAsync(matrixId, ct)).Cities!.ToArray(), Assert.Single(page).Cities!.ToArray());
        Assert.Empty(await company.SecurityClientsAsync(new(Name: customerName), 1, 1, ct));

        await directory.SetActiveAsync<ClientAddress>(sameCity, false, 1, ct);
        await directory.SetActiveAsync<ClientAddress>(nextCity, false, 1, ct);
        var updated = await directory.GetAsync<ClientAddress>(office, ct);
        await directory.SaveAddressAsync(office, new(matrixId, updated.Entry.Name, updated.Entry.PostalCode, updated.Entry.Street,
            updated.Entry.Number, updated.Entry.District, "Nova Lima", "MG", updated.Entry.Version), ct);
        Assert.Equal(["Bom Jesus/MG", "Bom Jesus/PI", "Nova Lima/MG"],
            (await company.SecurityClientAsync(matrixId, ct)).Cities!.Select(city => city.Label));

        var masterIdentity = (await company.ClientAsync(matrixId, ct)).Id;
        var otherBranch = await SignIn(db, "admin", matrix.CompanyId, branchId);
        var branchCompany = new CompanyService(db, otherBranch, new(db, otherBranch));
        var localId = await branchCompany.AddClientAsync(new(customerName, null, "Outro endereço de referência", "", ""), ct);
        Assert.Equal(masterIdentity, (await branchCompany.ClientAsync(localId, ct)).Id);
        await new ClientDirectory(db, otherBranch, new(db, otherBranch)).SaveAddressAsync(null,
            new(localId, "Loja", "34500-000", "Rua fictícia", "10", null, "Sabará", "MG"), ct);
        await Assert.ThrowsAsync<MissingRecord>(() => branchCompany.SecurityClientAsync(matrixId, ct));
        Assert.Equal("Sabará/MG", Assert.Single(Assert.Single(await branchCompany.SecurityClientsAsync(new(Name: customerName), 0, 25, ct)).Cities!).Label);
        await SignIn(db, "admin", matrix.CompanyId, matrix.BranchId);
        var matrixClient = await company.SecurityClientAsync(matrixId, ct);
        Assert.DoesNotContain(matrixClient.Cities!, city => city.City == "Sabará");
        await company.SetClientActiveAsync(matrixId, false, matrixClient.Version, ct);
        var archived = Assert.Single(await company.SecurityClientsAsync(new(Name: customerName, Archived: true), 0, 25, ct));
        Assert.Equal(matrixClient.Cities!.ToArray(), archived.Cities!.ToArray());
        await transaction.RollbackAsync(ct);
    }

    [Fact]
    public async Task SecurityClientFiltersAcceptDocumentPrefixesAndKeepClientTypeAndBranch()
    {
        await using var db = Open("seguranca");
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var admin = await SignIn(db, "admin");
        var service = new CompanyService(db, admin, new(db, admin));
        var stamp = Guid.NewGuid().ToString("N")[..8];
        var number = Random.Shared.Next(100_000, 999_999).ToString(System.Globalization.CultureInfo.InvariantCulture);
        var prefix = "00" + number;
        var cpf = prefix + "507";
        var cnpj = prefix + "000106";
        var person = await service.AddClientAsync(new($"Cliente {stamp} % Matriz", cpf, "Rua de teste 1", "", ""), ct);
        var company = await service.AddClientAsync(new($"Cliente {stamp} Ltda", cnpj, "Rua de teste 2", "", ""), ct);
        await service.AddClientAsync(new($"Cliente {stamp} Matriz", null, "Rua de teste 3", "", ""), ct);

        async Task<Guid[]> SearchAsync(SecurityClientFilter filter, int offset = 0, int size = 25) =>
            (await service.SecurityClientsAsync(filter, offset, size, ct)).Select(client => client.LocalId).ToArray();

        var masked = prefix.Insert(6, ".").Insert(3, ".");
        Assert.Equal([person], await SearchAsync(new(Name: stamp, Cpf: masked)));
        Assert.Equal([company], await SearchAsync(new(Name: stamp, Cnpj: cnpj.Insert(12, "-").Insert(8, "/").Insert(5, ".").Insert(2, "."))));
        Assert.Equal([company], await SearchAsync(new(Name: stamp, Cnpj: prefix)));
        Assert.Equal([person], await SearchAsync(new(Name: stamp + " %")));
        Assert.Empty(await SearchAsync(new(Name: stamp + " Ltda", Cpf: prefix)));
        Assert.Equal([person], await SearchAsync(new(Search: cpf)));
        Assert.Empty(await SearchAsync(new(Name: stamp, Cpf: cpf), offset: 1));
        await Assert.ThrowsAsync<InvalidData>(() => SearchAsync(new(Cpf: "ABC")));
        await Assert.ThrowsAsync<InvalidData>(() => SearchAsync(new(Cpf: cnpj)));
        await Assert.ThrowsAsync<InvalidData>(() => SearchAsync(new(Cpf: prefix, Cnpj: prefix)));

        var archived = await service.ClientAsync(person, ct);
        await service.SetClientActiveAsync(person, false, archived.Version, ct);
        Assert.Empty(await SearchAsync(new(Name: stamp, Cpf: prefix)));
        Assert.Equal([person], await SearchAsync(new(Name: stamp, Cpf: prefix, Archived: true)));
        await service.SetClientActiveAsync(person, true, archived.Version + 1, ct);
        Assert.Equal([person], await SearchAsync(new(Name: stamp, Cpf: prefix)));

        var other = await db.Memberships.IgnoreQueryFilters().FirstAsync(row => row.AccountId == admin.User.Id && row.Active &&
            (row.CompanyId != admin.CompanyId || row.BranchId != admin.BranchId), ct);
        var isolated = await SignIn(db, "admin", other.CompanyId, other.BranchId);
        var otherService = new CompanyService(db, isolated, new(db, isolated));
        Assert.Empty(await otherService.SecurityClientsAsync(new(Name: stamp, Cnpj: prefix), 0, 25, ct));
        await transaction.RollbackAsync(ct);
    }
}
