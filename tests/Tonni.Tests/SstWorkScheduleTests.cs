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
    public async Task SstAbsenceRateUsesScheduledWorkerDaysAndScopedConfirmedAbsences()
    {
        await using var db = Open("sst");
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var plain = await SignIn(db, "admin");
        var admin = await TestWithClinicalGrant(db, plain);
        var product = Products.Find("sst")!;
        var audit = new AccessService(db, admin);
        var keys = new EphemeralDataProtectionProvider();
        var structure = new SstStructure(db, admin, audit, product, keys);
        var schedules = Schedules(plain);
        var storage = new ArchiveTestStore();
        var verification = new FileVerification(null, 0, false);
        var certificates = Certificates(admin);
        var stamp = Guid.NewGuid().ToString("N")[..8];
        var start = new DateOnly(2025, 5, 5);
        var end = start.AddDays(6);
        var employer = await new CompanyService(db, admin, audit).AddClientAsync(new("Empregador jornadas " + stamp, null, "Rua fictícia", "", ""), ct);
        var site = await structure.SaveAsync(SstStructure.Establishments, null,
            new() { Parent = employer, Name = "Estabelecimento de teste", Responsible = "Responsável fictício" }, ct);
        var role = await structure.SaveAsync(SstStructure.Roles, null, new() { Parent = site, Name = "Técnico", Sector = "Operação" }, ct);
        var first = await Worker("Alfa", start);
        var second = await Worker("Beta", start.AddDays(1));
        var missing = await Worker("Gama", start);
        var group = await structure.SaveAsync(SstStructure.Groups, null, new()
            { Parent = site, Name = "GHE de jornada", Environment = "Operação", Roles = [role], Workers = [first] }, ct);

        int[] weekdays = [1, 2, 3, 4, 5];
        var plan = new SstWorkScheduleInput(Guid.NewGuid(), first, start, end, weekdays, "07/05/2025", "2025-05-10");
        var firstSchedule = await schedules.SaveAsync(null, plan, ct);
        Assert.Equal(firstSchedule, await schedules.SaveAsync(null, plan, ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => schedules.SaveAsync(null, plan with { Operation = Guid.NewGuid() }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => schedules.SaveAsync(null, plan with { Operation = Guid.NewGuid(), Worker = second }, ct));
        var secondSchedule = await schedules.SaveAsync(null, new(Guid.NewGuid(), second, start.AddDays(1), end, weekdays), ct);
        db.ChangeTracker.Clear();
        var saved = await schedules.ReadAsync(firstSchedule, ct);
        Assert.Equal(weekdays, saved.Input.Weekdays);
        Assert.Equal("10/05/2025", saved.Input.ExtraDays);
        Assert.Equal(2, (await schedules.ListAsync(stamp, site, false, 1, ct)).Rows.Count);
        await Assert.ThrowsAsync<InvalidData>(() => schedules.SaveAsync(firstSchedule,
            saved.Input with { ExtraDays = "07/05/2025" }, ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => schedules.SaveAsync(firstSchedule, saved.Input with { Version = 0 }, ct));

        await Leave(first, start.AddDays(1), start.AddDays(2));
        await Leave(first, start.AddDays(4), end);
        await Leave(first, start.AddDays(4), start.AddDays(5));
        await Leave(missing, start, start);
        await Leave(second, start.AddDays(1), start.AddDays(1), confirmed: false);
        await Leave(second, start.AddDays(2), start.AddDays(2), counts: false);
        var filter = new SstCertificateFilter(Employer: employer, Site: site, From: start, To: end);
        var report = await certificates.DashboardAsync(filter, "datas", false, ct);
        Assert.Equal(6, report.CalendarDays);
        Assert.Equal((9, 3, 1, 2, 33.33m), (
            report.WorkDays!.PlannedDays, report.WorkDays.AbsenceDays, report.WorkDays.AbsenceDaysWithoutSchedule,
            report.WorkDays.WorkersWithPlannedDays, report.WorkDays.Rate));
        Assert.Equal(60m, (await certificates.DashboardAsync(filter with { Group = group }, "datas", true, ct)).WorkDays!.Rate);
        Assert.Equal(0m, (await certificates.DashboardAsync(filter with { Worker = second }, "datas", false, ct)).WorkDays!.Rate);
        Assert.Null((await certificates.DashboardAsync(filter with { Worker = missing }, "datas", false, ct)).WorkDays!.Rate);
        Assert.Null((await certificates.DashboardAsync(filter with { Search = stamp }, "datas", false, ct)).WorkDays);
        await Assert.ThrowsAsync<AccessDenied>(() => Certificates(plain).DashboardAsync(filter, "datas", false, ct));
        var tech = await SignIn(db, "tecnico", admin.CompanyId, admin.BranchId);
        await Assert.ThrowsAsync<AccessDenied>(() => Schedules(tech).ReadAsync(firstSchedule, ct));
        var unit = admin.Units.First(row => row.CompanyId == admin.CompanyId && row.BranchId != admin.BranchId);
        var anotherBranch = await TestWithClinicalGrant(db, await SignIn(db, "admin", unit.CompanyId, unit.BranchId));
        await Assert.ThrowsAsync<MissingRecord>(() => Schedules(anotherBranch).ReadAsync(firstSchedule, ct));
        Assert.Equal(0, (await Certificates(anotherBranch).DashboardAsync(filter, "datas", false, ct)).WorkDays!.PlannedDays);
        await new AccessService(db, admin).ResolveLocalAsync(admin.User.Id, true, admin.CompanyId, admin.BranchId, ct);
        await schedules.SetArchivedAsync(secondSchedule, 1, true, ct);
        Assert.Equal(60m, (await certificates.DashboardAsync(filter, "datas", false, ct)).WorkDays!.Rate);
        Assert.Single((await schedules.ListAsync(stamp, site, false, 1, ct)).Rows);
        await schedules.SetArchivedAsync(secondSchedule, 2, false, ct);

        var today = SstTrainings.Today;
        var destination = await structure.SaveAsync(SstStructure.Establishments, null,
            new() { Parent = employer, Name = "Destino de teste", Responsible = "Responsável fictício" }, ct);
        var destinationRole = await structure.SaveAsync(SstStructure.Roles, null, new() { Parent = destination, Name = "Técnico", Sector = "Operação" }, ct);
        int[] everyDay = [0, 1, 2, 3, 4, 5, 6];
        await schedules.SaveAsync(null, new(Guid.NewGuid(), first, today.AddDays(-1), today.AddDays(1), everyDay), ct);
        var transfer = new SstWorkerTransfers(db, structure, admin, audit, keys);
        var move = await transfer.PreviewAsync(new(site, destination, "Transferência fictícia de jornada",
            [new(first, 1, destinationRole, "Destino-" + stamp, "Próprio", null)]), ct);
        var moved = Assert.Single((await transfer.ConfirmAsync(move.Token, ct)).Workers!);
        await schedules.SaveAsync(null, new(Guid.NewGuid(), moved.DestinationWorker, today.AddDays(-1), today.AddDays(1), everyDay), ct);
        var latest = await certificates.DashboardAsync(new(Employer: employer, From: today.AddDays(-1), To: today.AddDays(1)), "datas", false, ct);
        Assert.Equal(today, latest.WorkDays!.Through);
        Assert.Equal(2, latest.WorkDays.PlannedDays);

        Task<Guid> Worker(string label, DateOnly admission) => structure.SaveAsync(SstStructure.Workers, null, new()
            { Parent = site, Role = role, Name = label + " " + stamp, Code = label + stamp, Employment = "Próprio", AdmittedOn = admission }, ct);
        Task<Guid> Leave(Guid worker, DateOnly from, DateOnly through, bool confirmed = true, bool counts = true) => certificates.SaveAsync(null,
            new(worker, null, SstCertificates.Kinds[0], from, through, from, "Profissional fictício", counts, null, null, ConfirmRegistration: confirmed), null, ct);
        SstWorkSchedules Schedules(Access actor) => new(db, actor, new(db, actor), new(db, actor, new(db, actor), product, keys));
        SstCertificates Certificates(Access actor)
        {
            var log = new AccessService(db, actor);
            var directory = new SstStructure(db, actor, log, product, keys);
            return new(db, actor, log, directory, new(db, actor, log, directory, new(db, actor, log, product), storage, verification, keys), storage, verification);
        }
    }
}
