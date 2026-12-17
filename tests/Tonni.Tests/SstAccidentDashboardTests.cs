using System.Data;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Infrastructure;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task AccidentDashboardSharesEmployerSiteAndDateScopeWithTheVisibleList()
    {
        var product = Products.Find("sst")!;
        await using var db = Open(product.Slug);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var admin = await SignIn(db, "admin");
        var structure = new SstStructure(db, admin, new(db, admin), product);
        var companies = new CompanyService(db, admin, new(db, admin));
        var stamp = Guid.NewGuid().ToString("N")[..8];
        var family = "Grupo Norte " + stamp;
        var independentGroup = "Grupo Sul " + stamp;
        var north = await Employer("Norte", family);
        var affiliate = await Employer("Filial do cliente", family);
        var south = await Employer("Sul", independentGroup);
        var main = await Site(north, "Oficina");
        var second = await Site(north, "Depósito");
        var affiliateSite = await Site(affiliate, "Pátio");
        var otherSite = await Site(south, "Administração");
        var reader = new Account { Issuer = "tonni-local:sst", Subject = "teste-acidentes-" + stamp, Name = "Técnico fictício" };
        var membership = new Membership { CompanyId = admin.CompanyId, BranchId = admin.BranchId, AccountId = reader.Id,
            Role = Roles.Technician, Permissions = [Permission.Operations, Permission.Reports] };
        db.Accounts.Add(reader);
        db.Credentials.Add(new() { AccountId = reader.Id, Login = reader.Subject, PasswordHash = IdentitySecurity.HashPassword(stamp + stamp) });
        db.Memberships.Add(membership);
        await db.SaveChangesAsync(ct);

        var service = For(admin);
        var day = SstEsocialProfiles.Today.AddDays(-5);
        var startOfDay = new DateTimeOffset(day.ToDateTime(TimeOnly.MinValue), TimeSpan.FromHours(-3));
        var assigned = await Accident(main, reader.Id, startOfDay, "a");
        var inProgress = await Accident(second, admin.User.Id, startOfDay.AddHours(18), "b");
        await service.SaveAsync(inProgress.Id, inProgress.Input with { Status = SstAccidents.Investigating, Version = 1 }, null, ct);
        var affiliated = await Accident(affiliateSite, admin.User.Id, startOfDay.AddHours(1), "c");
        await Accident(otherSite, admin.User.Id, startOfDay.AddHours(2), "d");
        var previousDay = await Accident(main, admin.User.Id, startOfDay.AddMinutes(-1), "e");
        var nextDay = await Accident(main, admin.User.Id, startOfDay.AddDays(1), "f");
        var archived = await Accident(main, admin.User.Id, startOfDay.AddHours(2), "g");
        await service.SetActiveAsync(archived.Id, 1, false, ct);

        var filter = new SstAccidentFilter(null, null, null, false, day, day, EmployerGroup: family);
        var totals = await service.TotalsAsync(null, day, day, ct, employerGroup: family);
        Assert.Equal(new[] { 2, 1, 0 }, totals.Select(row => row.Count));
        var groupRows = await List(service, filter);
        Assert.True(groupRows.ToHashSet().SetEquals([assigned.Id, inProgress.Id, affiliated.Id]));
        Assert.Equal(inProgress.Id, Assert.Single(await List(service, filter with { Status = SstAccidents.Investigating })));
        Assert.Equal(2, (await service.TotalsAsync(null, day, day, ct, north, family)).Sum(row => row.Count));
        var exact = filter with { Establishment = main, Employer = north };
        Assert.Equal(assigned.Id, Assert.Single(await List(service, exact)));
        Assert.Equal(1, (await service.TotalsAsync(main, day, day, ct, north, family)).Sum(row => row.Count));
        Assert.Empty(await List(service, exact with { Employer = affiliate }));
        Assert.All(await service.TotalsAsync(main, day, day, ct, south, family), row => Assert.Equal(0, row.Count));
        Assert.Equal(archived.Id, Assert.Single(await List(service, exact with { Archived = true })));
        Assert.Contains(previousDay.Id, await List(service, exact with { From = day.AddDays(-1) }));
        Assert.Contains(nextDay.Id, await List(service, exact with { To = day.AddDays(1) }));
        Assert.Contains(await service.SiteOptionsAsync(ct), option => option.Id == main && option.EmployerId == north && option.EmployerGroup == family);
        await Assert.ThrowsAsync<InvalidData>(() => service.TotalsAsync(null, day, day.AddDays(-1), ct));
        await Assert.ThrowsAsync<InvalidData>(() => service.TotalsAsync(null, day, day, ct, employerGroup: new string('x', 101)));

        var technician = new Access();
        await new AccessService(db, technician).ResolveLocalAsync(reader.Id, true, admin.CompanyId, admin.BranchId, ct);
        var technical = For(technician);
        Assert.Equal(assigned.Id, Assert.Single(await List(technical, filter)));
        Assert.Equal(1, (await technical.TotalsAsync(null, day, day, ct, employerGroup: family)).Sum(row => row.Count));
        await Assert.ThrowsAsync<MissingRecord>(() => technical.ReadAsync(inProgress.Id, ct));
        membership.Permissions = [Permission.Operations];
        await db.SaveChangesAsync(ct);
        await new AccessService(db, technician).ResolveLocalAsync(reader.Id, true, admin.CompanyId, admin.BranchId, ct);
        await Assert.ThrowsAsync<AccessDenied>(() => technical.TotalsAsync(null, day, day, ct));

        var sibling = admin.Units.First(unit => unit.CompanyId == admin.CompanyId && unit.BranchId != admin.BranchId && unit.Administrator);
        var outside = For(await SignIn(db, "admin", sibling.CompanyId, sibling.BranchId));
        Assert.Empty(await List(outside, exact));
        Assert.All(await outside.TotalsAsync(main, day, day, ct, north, family), row => Assert.Equal(0, row.Count));
        Assert.DoesNotContain(await outside.SiteOptionsAsync(ct), option => option.Id == main);
        Assert.True(await db.Audit.AnyAsync(row => row.BranchId == admin.BranchId && row.Action == "sst.acidente_painel", ct));
        await transaction.RollbackAsync(ct);

        SstAccidents For(Access actor)
        {
            var audit = new AccessService(db, actor);
            var storage = new ArchiveTestStore();
            var verifier = new FileVerification(null, 0, false);
            return new(db, new(db, actor, audit, product), new(db, actor, audit, product, storage, verifier), actor, audit, storage, verifier);
        }

        async Task<Guid[]> List(SstAccidents actor, SstAccidentFilter selection) =>
            (await actor.BrowseAsync(selection, 1, ct)).Rows.Select(row => row.Record.Id).ToArray();
        Task<Guid> Employer(string name, string group) =>
            companies.AddClientAsync(new(name + " " + stamp, null, "Rua fictícia", "", "", group), ct);
        Task<Guid> Site(Guid employer, string name) => structure.SaveAsync(SstStructure.Establishments, null,
            new() { Parent = employer, Name = name, Responsible = "Responsável fictício" }, ct);

        async Task<(Guid Id, SstAccidentInput Input)> Accident(Guid site, Guid assignedUser, DateTimeOffset time, string marker)
        {
            var role = await structure.SaveAsync(SstStructure.Roles, null, new() { Parent = site, Name = "Técnico " + marker, Sector = "Operação" }, ct);
            var worker = await structure.SaveAsync(SstStructure.Workers, null, new()
                { Parent = site, Role = role, Code = stamp + marker, Name = "Pessoa fictícia " + marker, Employment = "Próprio" }, ct);
            var input = new SstAccidentInput(site, worker, null, assignedUser, time, "Ocorrência fictícia", "", SstAccidents.Open,
                Operation: Guid.NewGuid(), AccidentType: "Típico");
            return (await service.SaveAsync(null, input, null, ct), input);
        }
    }
}
