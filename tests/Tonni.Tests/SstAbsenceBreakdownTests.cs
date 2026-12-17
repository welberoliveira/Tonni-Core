using System.Data;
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
    public async Task SstAbsenceBreakdownsPreserveTheRecordedOccupationAndResolveOverlaps()
    {
        await using var db = Open("sst");
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var product = Products.Find("sst")!;
        var ordinary = await SignIn(db, "admin");
        var admin = await TestWithClinicalGrant(db, ordinary);
        var keys = new EphemeralDataProtectionProvider();
        var audit = new AccessService(db, admin);
        var structure = new SstStructure(db, admin, audit, product, keys);
        var storage = new ArchiveTestStore();
        var verification = new FileVerification(null, 0, false);
        var certificates = Certificates(admin);
        var stamp = Guid.NewGuid().ToString("N")[..8];
        var employer = await new CompanyService(db, admin, audit).AddClientAsync(new("Empregador de análise " + stamp, null, "Rua fictícia", "", ""), ct);
        var main = await Site("Oficina principal");
        var secondary = await Site("Oficina secundária");
        var originalRole = await Role(main, "Mecânico");
        var latestRole = await Role(main, "Auxiliar");
        var secondSiteRole = await Role(secondary, "Auxiliar");
        var worker = await Worker(main, originalRole, "A");
        var legacy = await Worker(main, originalRole, "B");
        var outside = await Worker(secondary, secondSiteRole, "C");
        var previouslyLinked = await Group("Ruído", [originalRole], [worker]);
        var continuing = await Group("Calor", [originalRole, latestRole], [worker]);
        var monday = new DateOnly(2025, 5, 5);
        var sunday = monday.AddDays(6);
        var schedules = new SstWorkSchedules(db, admin, audit, structure);
        await schedules.SaveAsync(null, new(Guid.NewGuid(), worker, monday, sunday, [1, 2, 3, 4, 5], "08/05/2025"), ct);

        var original = await Leave(worker, monday, monday.AddDays(3), "Z00");
        var old = await Leave(legacy, monday.AddDays(1), monday.AddDays(1), "");
        // Registros anteriores ao esquema 82 não guardavam o contexto ocupacional.
        await db.SstCertificates.Where(row => row.Id == old).ExecuteUpdateAsync(change => change.SetProperty(row => row.OccupationalSnapshot, (string?)null), ct);
        var groupEdit = (await structure.GetAsync(SstStructure.Groups, previouslyLinked, ct)).Form;
        await structure.SaveAsync(SstStructure.Groups, previouslyLinked, groupEdit with { Name = "Ruído revisado", Roles = [originalRole], Workers = [] }, ct);
        var workerEdit = (await structure.GetAsync(SstStructure.Workers, worker, ct)).Form;
        await structure.SaveAsync(SstStructure.Workers, worker, workerEdit with { Role = latestRole }, ct);
        await Leave(worker, monday.AddDays(1), monday.AddDays(2), "M54");
        await Leave(worker, monday.AddDays(1), monday.AddDays(1), "S00");
        await Leave(outside, monday.AddDays(4), monday.AddDays(4), "Z01");
        db.ChangeTracker.Clear();

        var document = await certificates.ReadAsync(original, ct);
        Assert.Equal(originalRole, document.Occupation!.RoleId);
        Assert.Equal("Mecânico", document.Occupation.Role);
        Assert.Contains(document.Occupation.Groups, group => group.Id == previouslyLinked && group.Name == "Ruído");
        Assert.Null((await certificates.ReadAsync(old, ct)).Occupation);

        var filter = new SstCertificateFilter(Employer: employer, From: monday, To: sunday);
        var report = await certificates.DashboardAsync(filter, "datas", true, ct);
        Assert.Equal((6, 3, 2), (report.CalendarDays, report.WorkDays!.AbsenceDays, report.WorkDays.AbsenceDaysWithoutSchedule));
        Assert.Equal(5, Assert.Single(report.Breakdowns.Establishments, row => row.Id == main).CalendarDays);
        Assert.Equal(1, Assert.Single(report.Breakdowns.Establishments, row => row.Id == secondary).CalendarDays);
        Assert.Equal((2, 1, 0), Counts(Assert.Single(report.Breakdowns.Roles, row => row.Id == originalRole)));
        Assert.Equal((2, 2, 0), Counts(Assert.Single(report.Breakdowns.Roles, row => row.Id == latestRole)));
        Assert.Equal((1, 0, 1), Counts(Assert.Single(report.Breakdowns.Roles, row => row.Id is null)));
        Assert.Equal(2, report.Breakdowns.Roles.Count(row => row.Label == "Auxiliar"));
        Assert.Equal(4, Assert.Single(report.Breakdowns.ExposureGroups, row => row.Id == continuing).CalendarDays);
        var captured = Assert.Single(report.Breakdowns.ExposureGroups, row => row.Id == previouslyLinked);
        Assert.EndsWith("· Ruído", captured.Label);
        Assert.Equal(2, captured.CalendarDays);
        Assert.Equal(8, report.Breakdowns.ExposureGroups.Sum(row => row.CalendarDays));
        Assert.Equal(1, Assert.Single(report.Breakdowns.ExposureGroups, row => row.Label == "Sem GHE vinculado").CalendarDays);
        Assert.Equal(1, Assert.Single(report.Breakdowns.ExposureGroups, row => row.Label == "GHE não registrado no atestado").CalendarDays);
        Assert.Equal((2, 1, 0), Counts(Assert.Single(report.Breakdowns.PrimaryCodes, row => row.Label == "Z00")));
        Assert.Equal(1, Assert.Single(report.Breakdowns.PrimaryCodes, row => row.Label == "S00").CalendarDays);
        Assert.Equal(1, Assert.Single(report.Breakdowns.PrimaryCodes, row => row.Label == "M54").CalendarDays);
        Assert.Equal(1, Assert.Single(report.Codes, row => row.Label == "Z00").Count);
        Assert.Equal(5, (await certificates.DashboardAsync(filter with { Site = main }, "datas", false, ct)).CalendarDays);
        var search = await certificates.DashboardAsync(filter with { Search = document.Code }, "datas", false, ct);
        Assert.Equal(4, Assert.Single(search.Breakdowns.Roles).CalendarDays);
        Assert.Null(Assert.Single(search.Breakdowns.Roles).WorkDaysLost);
        await Assert.ThrowsAsync<AccessDenied>(() => Certificates(ordinary).DashboardAsync(filter, "datas", false, ct));
        var another = admin.Units.First(unit => unit.CompanyId == admin.CompanyId && unit.BranchId != admin.BranchId);
        var other = await TestWithClinicalGrant(db, await SignIn(db, "admin", another.CompanyId, another.BranchId));
        var scoped = Certificates(other);
        Assert.Empty((await scoped.DashboardAsync(filter, "datas", false, ct)).Breakdowns.Roles);
        await Assert.ThrowsAsync<MissingRecord>(() => scoped.ReadAsync(original, ct));

        static (int, int?, int?) Counts(SstAbsenceBreakdownRow row) => (row.CalendarDays, row.WorkDaysLost, row.DaysWithoutSchedule);
        Task<Guid> Site(string name) => structure.SaveAsync(SstStructure.Establishments, null,
            new() { Parent = employer, Name = name, Responsible = "Responsável fictício" }, ct);
        Task<Guid> Role(Guid site, string name) => structure.SaveAsync(SstStructure.Roles, null,
            new() { Parent = site, Name = name, Sector = "Operação" }, ct);
        Task<Guid> Worker(Guid site, Guid role, string suffix) => structure.SaveAsync(SstStructure.Workers, null,
            new() { Parent = site, Role = role, Name = $"Trabalhador {suffix}", Code = suffix + stamp, Employment = "Próprio" }, ct);
        Task<Guid> Group(string name, Guid[] roles, Guid[] workers) => structure.SaveAsync(SstStructure.Groups, null,
            new() { Parent = main, Name = name, Environment = "Oficina", Roles = roles, Workers = workers }, ct);
        Task<Guid> Leave(Guid person, DateOnly from, DateOnly through, string cid) => certificates.SaveAsync(null,
            new(person, null, SstCertificates.Kinds[0], from, through, from, "Profissional fictício", true, cid, null, ConfirmRegistration: true), null, ct);
        SstCertificates Certificates(Access actor)
        {
            var log = new AccessService(db, actor);
            var directory = new SstStructure(db, actor, log, product, keys);
            var clinical = new SstEncounters(db, actor, log, directory, new(db, actor, log, product), storage, verification, keys);
            return new(db, actor, log, directory, clinical, storage, verification);
        }
    }
}
