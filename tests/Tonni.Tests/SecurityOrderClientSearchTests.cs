using System.Data;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task SecurityOrderClientSearchFindsActiveLocalClientsAndProtectsDocumentLookup()
    {
        await using var db = Open("seguranca");
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var technician = await SignIn(db, "tecnico");
        var admin = await SignIn(db, "admin", technician.CompanyId, technician.BranchId);
        var audit = new AccessService(db, admin);
        var company = new CompanyService(db, admin, audit);
        var addresses = new ClientDirectory(db, admin, audit);
        var stamp = Guid.NewGuid().ToString("N")[..8];
        var prefix = "00" + Random.Shared.Next(100000, 999999).ToString(System.Globalization.CultureInfo.InvariantCulture);
        var cpf = prefix + "507";
        var cnpj = prefix + "000106";
        var personName = "José fictício " + stamp;
        var businessName = "Razão social fictícia " + stamp;
        var fantasyName = "Fantasia fictícia " + stamp;
        var person = await company.AddClientAsync(new(personName, cpf, "Rua de referência", "", ""), ct);
        var business = await company.AddClientAsync(new(businessName, cnpj, "Rua de referência", "", "",
            SecurityProfile: new(TradeName: fantasyName)), ct);
        await addresses.SaveAddressAsync(null, new(person, "Sede", "30000-001", "Rua fictícia", "1", null, "Belo Horizonte", "MG"), ct);
        await addresses.SaveAddressAsync(null, new(person, "Entrada", "30000-001", "Rua fictícia", "2", null, "belo horizonte", "MG"), ct);
        var historical = await addresses.SaveAddressAsync(null,
            new(person, "Antiga", "84500-000", "Rua fictícia", "3", null, "Irati", "PR"), ct);
        await addresses.SetActiveAsync<ClientAddress>(historical, false, 1, ct);

        var byName = Assert.Single((await company.SearchSecurityOrderClientsAsync("Jose ficticio " + stamp, 1, ct)).Rows);
        Assert.Equal(person, byName.LocalId);
        Assert.Equal("Belo Horizonte/MG", Assert.Single(byName.Cities).Label);
        var byTrade = Assert.Single((await company.SearchSecurityOrderClientsAsync(fantasyName, 1, ct)).Rows);
        Assert.Equal(business, byTrade.LocalId);
        Assert.Equal(businessName, byTrade.Name);
        Assert.Equal(fantasyName, byTrade.TradeName);
        Assert.Empty(byTrade.Cities);
        Assert.Equal(cpf, Assert.Single((await company.SearchSecurityOrderClientsAsync(
            $"{cpf[..3]}.{cpf[3..6]}.{cpf[6..9]}-{cpf[9..]}", 1, ct)).Rows).Document);
        Assert.Equal(cnpj, Assert.Single((await company.SearchSecurityOrderClientsAsync(
            $"{cnpj[..2]}.{cnpj[2..5]}.{cnpj[5..8]}/{cnpj[8..12]}-{cnpj[12..]}", 1, ct)).Rows).Document);
        Assert.Equal(2, (await company.SearchSecurityOrderClientsAsync(prefix, 1, ct)).Rows.Count);
        Assert.Empty((await company.SearchSecurityOrderClientsAsync(stamp + "%", 1, ct)).Rows);
        await Assert.ThrowsAsync<InvalidData>(() => company.SearchSecurityOrderClientsAsync(new string('X', 101), 1, ct));

        var localBranchId = await company.AddBranchAsync("Filial de busca " + stamp, "Sabará", ct);
        var branch = await SignIn(db, "admin", admin.CompanyId, localBranchId);
        var branchAudit = new AccessService(db, branch);
        var branchCompany = new CompanyService(db, branch, branchAudit);
        var inBranch = await branchCompany.AddClientAsync(new(personName, cpf, "Outra referência", "", ""), ct);
        await new ClientDirectory(db, branch, branchAudit).SaveAddressAsync(null,
            new(inBranch, "Local", "34500-000", "Rua fictícia", "1", null, "Sabará", "MG"), ct);
        var local = Assert.Single((await branchCompany.SearchSecurityOrderClientsAsync(prefix, 1, ct)).Rows);
        Assert.Equal(inBranch, local.LocalId);
        Assert.Equal("Sabará/MG", Assert.Single(local.Cities).Label);

        await SignIn(db, "admin", admin.CompanyId, admin.BranchId);
        Assert.Equal("Belo Horizonte/MG", Assert.Single(Assert.Single((await company.SearchSecurityOrderClientsAsync(cpf, 1, ct)).Rows).Cities).Label);
        await company.SetClientActiveAsync(business, false, 1, ct);
        Assert.Empty((await company.SearchSecurityOrderClientsAsync(cnpj, 1, ct)).Rows);
        Assert.Empty((await company.SearchSecurityOrderClientsAsync(businessName, 1, ct)).Rows);
        var group = "Clientes de paginação " + stamp;
        for (var index = 1; index <= 26; index++)
            await company.AddClientAsync(new($"{group} {index:D2}", null, "Rua de referência", "", ""), ct);
        var first = await company.SearchSecurityOrderClientsAsync(group, 1, ct);
        var last = await company.SearchSecurityOrderClientsAsync(group, 2, ct);
        Assert.Equal(25, first.Rows.Count);
        Assert.True(first.HasNext);
        Assert.Equal(group + " 26", Assert.Single(last.Rows).Name);
        Assert.False(last.HasNext);

        technician = await SignIn(db, "tecnico", admin.CompanyId, admin.BranchId);
        var membership = await db.Memberships.SingleAsync(row => row.AccountId == technician.User.Id && row.BranchId == admin.BranchId, ct);
        membership.Permissions = [Permission.Operations];
        await db.SaveChangesAsync(ct);
        technician = await SignIn(db, "tecnico", admin.CompanyId, admin.BranchId);
        var technicianCompany = new CompanyService(db, technician, new(db, technician));
        var operational = Assert.Single((await technicianCompany.SearchSecurityOrderClientsAsync(personName, 1, ct)).Rows);
        Assert.Equal(person, operational.LocalId);
        Assert.Null(operational.Document);
        Assert.Equal("Belo Horizonte/MG", Assert.Single(operational.Cities).Label);
        Assert.Empty((await technicianCompany.SearchSecurityOrderClientsAsync(cpf, 1, ct)).Rows);

        membership.Permissions = [Permission.Clients];
        await db.SaveChangesAsync(ct);
        var noOperations = await SignIn(db, "tecnico", admin.CompanyId, admin.BranchId);
        await Assert.ThrowsAsync<AccessDenied>(() => new CompanyService(db, noOperations, new(db, noOperations))
            .SearchSecurityOrderClientsAsync(personName, 1, ct));
        await transaction.RollbackAsync(ct);
    }
}
