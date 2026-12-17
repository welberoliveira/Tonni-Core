using System.Data;
using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Infrastructure;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task PestClientReportKeepsTheBranchDateAndCountsEachCityOnce()
    {
        var product = Products.Find("dedetizacao")!;
        await using var db = Open(product.Slug);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var access = await SignIn(db, "admin");
        var audit = new AccessService(db, access);
        var companies = new CompanyService(db, access, audit);
        var addresses = new ClientDirectory(db, access, audit);
        var reports = ClientReports(db, access, audit, product);
        var today = PestMonitoring.Today;
        var yesterday = today.AddDays(-1);
        var stamp = Guid.NewGuid().ToString("N")[..10];
        var number = Random.Shared.NextInt64(10_000_000_000, 100_000_000_000).ToString(CultureInfo.InvariantCulture);
        var personInput = new ClientInput($"João fictício {stamp}", number, "Rua fictícia", "Contato da matriz", "matriz@tonni.test");
        var person = await companies.AddClientAsync(personInput, ct);
        var personUnit = await db.ClientUnits.SingleAsync(row => row.Id == person, ct);
        Assert.Equal(today, ClimateAgenda.LocalDay(personUnit.PestRegisteredAt!.Value));
        personUnit.PestRegisteredAt = ClimateAgenda.At(yesterday, new(10, 0));
        await db.SaveChangesAsync(ct);
        Assert.Equal(person, await companies.AddClientAsync(personInput with { Contact = "Contato atualizado da matriz" }, ct));
        Assert.Equal(yesterday, ClimateAgenda.LocalDay(personUnit.PestRegisteredAt!.Value));

        var business = await companies.AddClientAsync(new($"Empresa fictícia {stamp}", "999" + number, "Rua fictícia", "", ""), ct);
        var historical = await companies.AddClientAsync(new($"Ficha anterior {stamp}", null, "Rua fictícia", "", ""), ct);
        var legacy = await db.ClientUnits.SingleAsync(row => row.Id == historical, ct);
        legacy.PestRegisteredAt = null;
        await db.SaveChangesAsync(ct);

        var location = new AddressInput(person, "Sede", null, "Rua fictícia", "1", null, "Belo Horizonte", "MG");
        await addresses.SaveAddressAsync(null, location, ct);
        await addresses.SaveAddressAsync(null, location with { Name = "Filial na mesma cidade" }, ct);
        await addresses.SaveAddressAsync(null, location with { Name = "Segundo município", City = "Betim" }, ct);
        var archivedAddress = await addresses.SaveAddressAsync(null, location with { Name = "Endereço arquivado", City = "Contagem" }, ct);
        await addresses.SetActiveAsync<ClientAddress>(archivedAddress, false, 1, ct);
        await addresses.SaveAddressAsync(null, location with { ClientId = business, Name = "Escritório" }, ct);
        await companies.SetClientActiveAsync(person, false, personUnit.Version, ct);

        var filter = new PestClientReportFilter(yesterday, today, false, stamp, null, null, null);
        var report = await reports.ReadClientsAsync(filter, 1, false, ct);
        Assert.Equal(2, report.Count);
        Assert.Equal(new[] { business, person }, report.Rows.Select(row => row.Id));
        Assert.Equal(new[] { ("Belo Horizonte/MG", 2), ("Betim/MG", 1) },
            report.Cities.Select(group => (group.Name, group.Count)));
        Assert.Equal(new[] { 1, 1, 0 }, report.Types.Select(group => group.Count));
        Assert.Equal((yesterday, "Contato atualizado da matriz · matriz@tonni.test", false),
            (report.Rows[1].RegisteredOn!.Value, report.Rows[1].Contact, report.Rows[1].Active));
        var mostRecent = await reports.ReadClientsAsync(filter with { From = today }, 1, false, ct);
        Assert.Equal(business, Assert.Single(mostRecent.Rows).Id);

        var onlyPerson = filter with { Name = "joao ficticio " + stamp, Type = PestReports.Individual, City = "betim", State = "mg" };
        var exported = await reports.ReadClientsAsync(onlyPerson, 2, true, ct);
        Assert.Equal(person, Assert.Single(exported.Rows).Id);
        Assert.Equal("Betim/MG", Assert.Single(exported.Cities).Name);
        var withoutDate = await reports.ReadClientsAsync(filter with { All = true, Type = PestReports.Undocumented }, 1, true, ct);
        Assert.Equal(historical, Assert.Single(withoutDate.Rows).Id);
        Assert.Null(withoutDate.Rows[0].RegisteredOn);
        await Assert.ThrowsAsync<InvalidData>(() => reports.ReadClientsAsync(filter with { Type = "Outro" }, 1, false, ct));
        Assert.Contains(await db.Audit.AsNoTracking().Where(row => row.BranchId == access.BranchId).Select(row => row.Action).ToArrayAsync(ct),
            action => action == "dedet.clientes_relatorio_exportar");

        var siblingUnit = access.Units.First(row => row.CompanyId == access.CompanyId && row.BranchId != access.BranchId);
        var sibling = await SignIn(db, "admin", siblingUnit.CompanyId, siblingUnit.BranchId);
        var siblingAudit = new AccessService(db, sibling);
        var siblingCompany = new CompanyService(db, sibling, siblingAudit);
        var linked = await siblingCompany.AddClientAsync(personInput with { Contact = "Contato da filial", Email = "filial@tonni.test" }, ct);
        var siblingAddresses = new ClientDirectory(db, sibling, siblingAudit);
        await siblingAddresses.SaveAddressAsync(null, location with { ClientId = linked, City = "Nova Lima" }, ct);
        var other = Assert.Single((await ClientReports(db, sibling, siblingAudit, product).ReadClientsAsync(filter with { All = true }, 1, false, ct)).Rows);
        Assert.Equal((linked, today, "Contato da filial · filial@tonni.test"), (other.Id, other.RegisteredOn!.Value, other.Contact));
        Assert.Equal("Nova Lima/MG", Assert.Single(other.Locations).Label);

        var technician = await SignIn(db, "tecnico");
        var membership = await db.Memberships.SingleAsync(row => row.BranchId == technician.BranchId && row.AccountId == technician.User.Id, ct);
        foreach (var permission in new[] { Permission.Clients, Permission.Reports })
        {
            membership.Permissions = [permission];
            await db.SaveChangesAsync(ct);
            technician = await SignIn(db, "tecnico", technician.CompanyId, technician.BranchId);
            var limited = ClientReports(db, technician, new AccessService(db, technician), product);
            Assert.False(limited.MayReadClients);
            await Assert.ThrowsAsync<AccessDenied>(() => limited.ReadClientsAsync(filter, 1, true, ct));
        }
    }

    private static PestReports ClientReports(TonniDb db, Access access, AccessService audit, Product product)
    {
        var work = new WorkService(db, access, audit, product);
        var monitoring = new PestMonitoring(db, access, audit, product, work);
        return new(db, access, audit, product, new PestCommercial(db, access, audit, product, monitoring, work));
    }
}
