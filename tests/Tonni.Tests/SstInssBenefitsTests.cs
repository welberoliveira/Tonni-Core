using System.Data;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Infrastructure;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task SstInssBenefitsKeepProtectedRevisionsAndMatchClinicalDashboardScopes()
    {
        var product = Products.Find("sst")!;
        await using var db = Open(product.Slug);
        var install = db.Database.GenerateCreateScript();
        Assert.Contains("CREATE TABLE `sst_beneficio_inss`", install);
        Assert.Contains("CREATE TABLE `sst_beneficio_inss_revisao`", install);
        Assert.Contains("sst_beneficio_inss_trabalhador_fk", install);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var ordinary = await SignIn(db, "admin");
        var admin = await TestWithClinicalGrant(db, ordinary);
        var keys = new EphemeralDataProtectionProvider();
        var audit = new AccessService(db, admin);
        var structure = new SstStructure(db, admin, audit, product, keys);
        var company = new CompanyService(db, admin, audit);
        var stamp = Guid.NewGuid().ToString("N")[..8];
        var groupName = "Grupo de benefícios " + stamp;
        var main = await Origin("A", groupName);
        var affiliate = await Origin("B", groupName);
        var externalGroup = await Origin("C", "Outro grupo " + stamp);
        var (service, dashboard) = For(admin);
        var start = new DateOnly(2025, 3, 5);
        var end = start.AddDays(7);
        const string nb = "0012345678";
        var input = Entry(main.Worker, "B91", start.AddDays(-2)) with { BenefitNumber = "001.234.567-8" };

        await Assert.ThrowsAsync<InvalidData>(() => service.SaveAsync(null, input with { Kind = "B90" }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => service.SaveAsync(null, input with { BenefitNumber = "0012/345678" }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => service.SaveAsync(null, input with { EndsOn = start.AddDays(-3) }, ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => service.SaveAsync(null, input with { Branch = Guid.NewGuid() }, ct));
        var mainId = await service.SaveAsync(null, input, ct);
        Assert.Equal(mainId, await service.SaveAsync(null, input with { BenefitNumber = nb }, ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => service.SaveAsync(null, input with { Kind = "B94" }, ct));
        var initial = await service.ReadAsync(mainId, ct);
        Assert.Matches("^[A-Z]{2}[0-9]{3}$", initial.Current.Code);
        Assert.EndsWith("5678", Assert.Single(initial.History).MaskedNumber);
        Assert.DoesNotContain(nb, JsonSerializer.Serialize(initial));
        Assert.Equal(nb, (await service.EditAsync(mainId, ct)).BenefitNumber);
        var encrypted = (await db.SstInssBenefitRevisions.SingleAsync(row => row.BenefitId == mainId, ct)).ProtectedNumber;
        Assert.NotNull(encrypted);
        Assert.DoesNotContain(nb, encrypted);

        var correction = input with { Operation = Guid.NewGuid(), Version = 1, EndsOn = start, BenefitNumber = nb };
        await Assert.ThrowsAsync<InvalidData>(() => service.SaveAsync(mainId, correction with { Worker = affiliate.Worker }, ct));
        Assert.Equal(mainId, await service.SaveAsync(mainId, correction, ct));
        Assert.Equal(mainId, await service.SaveAsync(mainId, correction, ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => service.SaveAsync(mainId, correction with { Operation = Guid.NewGuid() }, ct));
        var corrected = await service.ReadAsync(mainId, ct);
        Assert.Equal(new DateOnly?[] { start, null }, corrected.History.Select(row => row.EndsOn));
        Assert.Equal(new[] { 2, 1 }, corrected.History.Select(row => row.Version));

        var siblingId = await service.SaveAsync(null, Entry(affiliate.Worker, "B93", end), ct);
        await service.SaveAsync(null, Entry(externalGroup.Worker, "B92", start), ct);
        await service.SaveAsync(null, Entry(main.Worker, "B94", start.AddDays(-5)) with { EndsOn = start.AddDays(-1) }, ct);
        var historical = await service.SaveAsync(null, Entry(main.Worker, "B95", new DateOnly(1989, 1, 1)) with { EndsOn = new(1990, 12, 31) }, ct);
        Assert.Equal("B95", (await service.ReadAsync(historical, ct)).Current.Kind);
        var filter = new SstInssFilter(groupName, From: start, To: end);
        var group = await service.ReportAsync(filter, ct);
        Assert.Equal(2, group.Total);
        Assert.Equal(new[] { "B91", "B93" }, group.Counts.Select(row => row.Kind));
        Assert.Equal(siblingId, Assert.Single((await service.ListAsync(filter with { Kind = "B93" }, 1, ct)).Rows).Id);
        Assert.Equal(mainId, Assert.Single((await service.ListAsync(filter with { Search = initial.Current.Code, Worker = main.Worker }, 1, ct)).Rows).Id);
        var panelFilter = new SstCompanyDashboardFilter(groupName, null, null, "datas", start, end);
        Assert.Equal(2, (await dashboard.ReadAsync(panelFilter, ct)).Health!.Benefits.Total);
        Assert.Equal(1, (await dashboard.ReadAsync(panelFilter with { Establishment = main.Site, Employer = main.Employer }, ct)).Health!.Benefits.Total);

        var archive = new SstInssStatusInput(Guid.NewGuid(), admin.CompanyId, admin.BranchId, 2, true);
        await service.ChangeStatusAsync(mainId, archive, ct);
        await service.ChangeStatusAsync(mainId, archive, ct);
        Assert.Equal(1, (await dashboard.ReadAsync(panelFilter, ct)).Health!.Benefits.Total);
        Assert.Equal(mainId, Assert.Single((await service.ListAsync(filter with { Archived = true }, 1, ct)).Rows).Id);
        await Assert.ThrowsAsync<InvalidData>(() => service.EditAsync(mainId, ct));
        await service.ChangeStatusAsync(mainId, archive with { Operation = Guid.NewGuid(), Version = 3, Archived = false }, ct);
        Assert.Equal(4, (await service.ReadAsync(mainId, ct)).Current.Version);
        Assert.Equal(2, (await dashboard.ReadAsync(panelFilter, ct)).Health!.Benefits.Total);

        await Assert.ThrowsAsync<AccessDenied>(() => For(ordinary).Benefits.ReadAsync(mainId, ct));
        Assert.Null((await For(ordinary).Dashboard.ReadAsync(panelFilter, ct)).Health);
        var another = admin.Units.First(unit => unit.CompanyId == admin.CompanyId && unit.BranchId != admin.BranchId && unit.Administrator);
        var other = await TestWithClinicalGrant(db, await SignIn(db, "admin", another.CompanyId, another.BranchId));
        await Assert.ThrowsAsync<MissingRecord>(() => For(other).Benefits.ReadAsync(mainId, ct));
        Assert.Equal(0, (await For(other).Dashboard.ReadAsync(panelFilter, ct)).Health!.Benefits.Total);

        var account = new Account { Issuer = "tonni-local:sst", Subject = "beneficios-ficticios-" + stamp, Name = "Profissional fictício" };
        var membership = new Membership { CompanyId = admin.CompanyId, BranchId = admin.BranchId, AccountId = account.Id, Role = Roles.Technician,
            Permissions = [Permission.Operations, Permission.Clinical, Permission.Reports] };
        db.Accounts.Add(account);
        db.Credentials.Add(new() { AccountId = account.Id, Login = account.Subject, PasswordHash = IdentitySecurity.HashPassword(stamp + stamp) });
        db.Memberships.Add(membership);
        await db.SaveChangesAsync(ct);
        var technicianAccess = new Access();
        await new AccessService(db, technicianAccess).ResolveLocalAsync(account.Id, true, admin.CompanyId, admin.BranchId, ct);
        var (technician, technicianDashboard) = For(technicianAccess);
        var own = await technician.SaveAsync(null, Entry(main.Worker, "B92", start), ct);
        Assert.Equal(own, Assert.Single((await technician.ListAsync(filter, 1, ct)).Rows).Id);
        Assert.Equal(1, (await technicianDashboard.ReadAsync(panelFilter, ct)).Health!.Benefits.Total);
        await Assert.ThrowsAsync<MissingRecord>(() => technician.ReadAsync(mainId, ct));
        await Assert.ThrowsAsync<MissingRecord>(() => technician.SaveAsync(mainId, correction with { Operation = Guid.NewGuid(), Version = 4 }, ct));
        membership.Permissions = [Permission.Operations, Permission.Reports];
        await db.SaveChangesAsync(ct);
        await Assert.ThrowsAsync<AccessDenied>(() => technician.SaveAsync(null, Entry(main.Worker, "B91", start), ct));

        var events = await db.Audit.Where(row => row.BranchId == admin.BranchId && row.Action.StartsWith("sst.beneficio_inss")).ToArrayAsync(ct);
        Assert.Contains(events, row => row.Action == "sst.beneficio_inss_edicao_consultar");
        Assert.DoesNotContain(nb, JsonSerializer.Serialize(events));
        await transaction.RollbackAsync(ct);

        SstInssInput Entry(Guid worker, string kind, DateOnly day) => new(Guid.NewGuid(), admin.CompanyId, admin.BranchId, worker, kind, day);

        (SstInssBenefits Benefits, SstCompanyDashboard Dashboard) For(Access actor)
        {
            var log = new AccessService(db, actor);
            var people = new SstStructure(db, actor, log, product, keys);
            var storage = new ArchiveTestStore();
            var verifier = new FileVerification(null, 0, false);
            var prevention = new SstPrevention(db, actor, log, product, storage, verifier);
            var agenda = new SstAgenda(db, people, prevention, new(db, people, prevention, actor, log, storage, verifier), actor, log);
            var certificates = new SstCertificates(db, actor, log, people,
                new(db, actor, log, people, new(db, actor, log, product), storage, verifier, keys), storage, verifier);
            var accidents = new SstAccidents(db, people, prevention, actor, log, storage, verifier);
            var benefits = new SstInssBenefits(db, actor, log, people, agenda, keys);
            return (benefits, new(db, actor, log, agenda, certificates, accidents, new(db, actor, log, agenda), benefits, new(db, actor, log, agenda)));
        }

        async Task<(Guid Employer, Guid Site, Guid Worker)> Origin(string label, string groupName)
        {
            var employer = await company.AddClientAsync(new("Empregador " + label + " " + stamp, null, "Rua fictícia", "", "", groupName), ct);
            var site = await structure.SaveAsync(SstStructure.Establishments, null,
                new() { Parent = employer, Name = "Local " + label, Responsible = "Pessoa fictícia" }, ct);
            var role = await structure.SaveAsync(SstStructure.Roles, null, new() { Parent = site, Name = "Operador", Sector = "Operação" }, ct);
            var worker = await structure.SaveAsync(SstStructure.Workers, null, new()
                { Parent = site, Role = role, Name = "Trabalhador " + label, Code = stamp + label, Employment = "Próprio" }, ct);
            return (employer, site, worker);
        }
    }
}
