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
    public async Task PcmsoConferenceMatchesThePublishedRuleAndQueuesConfiguredNoticesOnlyAfterScheduling()
    {
        await using var db = Open("sst");
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var product = Products.Find("sst")!;
        var admin = await SignIn(db, "admin");
        var protection = new EphemeralDataProtectionProvider();
        var audit = new AccessService(db, admin);
        var structure = new SstStructure(db, admin, audit, product);
        var notices = new SstExamNotices(db, admin, audit, protection, product);
        var verifier = new FileVerification(null, 0, false);
        var people = new SstRelationships(db, structure, admin, audit, new ArchiveTestStore(), verifier);
        var exams = new SstExams(db, admin, audit, structure, people, new WorkService(db, admin, audit, product));
        var pcmso = new SstPcmso(db, admin, audit, structure, people, exams, notices, verifier);
        var today = SstTrainings.Today;
        var stamp = Guid.NewGuid().ToString("N")[..8];
        var employer = await new CompanyService(db, admin, audit).AddClientAsync(new("Empregador fictício " + stamp, null, "Endereço de teste", "", ""), ct);
        var site = await structure.SaveAsync(SstStructure.Establishments, null,
            new() { Parent = employer, Name = "Unidade de conferência", Responsible = "Pessoa fictícia" }, ct);
        var role = await RoleAsync("Função no programa");
        var outsideRole = await RoleAsync("Outra função");
        var missing = await WorkerAsync("Sem realizado", role);
        var overdue = await WorkerAsync("Vencido", role);
        var soon = await WorkerAsync("Até 30", role);
        var next = await WorkerAsync("31 a 60", role);
        var current = await WorkerAsync("Em dia", role);
        var noRule = await WorkerAsync("Sem protocolo", outsideRole);
        var withoutNotice = await WorkerAsync("Somente agendar", role);
        var doctor = await people.SavePersonAsync(null, new("Médica fictícia", "Medicina", "CRM fictício " + stamp, "Ocupacional", today.AddMonths(6), employer), ct);
        const string procedure = "Exame fictício do programa";
        var input = new SstPcmsoInput(site, null, role, doctor, "Programa " + stamp, today.AddMonths(-2), today.AddMonths(5), null, null, null, null,
            false, [new(SstExams.Periodic, procedure, 12)], Operation: Guid.NewGuid());
        var program = await pcmso.SaveAsync(null, input, ct);
        var revision = await pcmso.PublishAsync(program, new(1, Guid.NewGuid()), ct);
        await pcmso.SaveAsync(program, input with { Protocols = [new(SstExams.Periodic, procedure, 2)], Version = 1 }, ct);

        await PerformAsync(overdue, today.AddYears(-1).AddDays(-2));
        await PerformAsync(soon, today.AddYears(-1).AddDays(20));
        await PerformAsync(next, today.AddYears(-1).AddDays(45));
        await PerformAsync(current, today.AddYears(-1).AddDays(80));
        await PerformAsync(missing, today.AddDays(-2), "Outro procedimento");
        var before = await pcmso.ConferenceAsync(new(site), ct);
        var unit = Assert.Single(before.Units);
        Assert.Equal((7, 1, 2, 1, 1, 1, 1, false), (unit.Active, unit.Overdue, unit.Missing, unit.Soon, unit.Next, unit.NoRule, unit.Current, unit.Automatic));
        var expired = Assert.Single((await pcmso.ConferenceAsync(new(site, SstPcmso.ConferenceOverdue), ct)).Workers);
        Assert.Equal(overdue, expired.Id);
        Assert.Equal(revision, expired.Obligation!.Revision);
        Assert.Equal(noRule, Assert.Single((await pcmso.ConferenceAsync(new(site, SstPcmso.ConferenceNoRule), ct)).Workers).Id);
        Assert.Equal(before.Units, await pcmso.ExportConferenceAsync(site, ct));
        var early = await pcmso.PlanAsync(program, new(revision, 1, today.AddDays(1), Worker: soon), ct);
        Assert.Equal((0, 1), (early.Eligible, early.BeforeInterval));

        await Assert.ThrowsAsync<InvalidData>(() => pcmso.SaveNoticeSettingAsync(site, new(true, null, "", 0), ct));
        await pcmso.SaveNoticeSettingAsync(site, new(true, new(9, 15), "Local fictício", 0), ct);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => pcmso.SaveNoticeSettingAsync(site, new(false, null, null, 0), ct));
        var config = await pcmso.ReadNoticeSettingAsync(site, ct);
        Assert.True(config.Enabled);
        await notices.SaveContactAsync(missing, new("pessoa@example.invalid", 0), ct);
        await notices.SaveContactAsync(withoutNotice, new("outra@example.invalid", 0), ct);
        var request = new SstPcmsoPlanInput(revision, 1, today.AddDays(1), Worker: missing, AutomaticVersion: config.Version);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => pcmso.ScheduleAsync(program, request with { AutomaticVersion = 0 }, ct));
        var scheduled = await pcmso.ScheduleAsync(program, request, ct);
        var exam = Assert.Single(scheduled.Exams);
        Assert.Equal((1, 1), (scheduled.Created, scheduled.Invitations));
        Assert.Equal(0, (await pcmso.ScheduleAsync(program, request, ct)).Created);
        var skip = await pcmso.ScheduleAsync(program, request with { Worker = withoutNotice, SkipAutomaticNotice = true }, ct);
        Assert.Equal((1, 0), (skip.Created, skip.Invitations));
        var notice = Assert.Single(await db.SstExamNotices.AsNoTracking().Where(row => row.ExamId == exam).ToArrayAsync(ct));
        Assert.Equal((new TimeOnly(9, 15), "Local fictício"), (notice.Time, notice.Place));
        var report = await pcmso.ConferenceAsync(new(site), ct);
        Assert.Equal("Na fila", Assert.Single(report.Notices).Status);
        Assert.Equal(2, Assert.Single(report.Units).Missing);
        Assert.True(Assert.Single(report.Units).Automatic);
        var now = DateTimeOffset.UtcNow;
        var failedJob = new QueuedJob { CompanyId = notice.CompanyId, BranchId = notice.BranchId, Kind = SstExamNotices.JobKind,
            Available = now, Failed = now };
        db.Jobs.Add(failedJob);
        db.SstExamNotices.Add(new() { CompanyId = notice.CompanyId, BranchId = notice.BranchId, ExamId = exam, JobId = failedJob.Id,
            ActorId = notice.ActorId, OperationId = Guid.NewGuid(), ContactVersion = notice.ContactVersion, ExamVersion = notice.ExamVersion,
            Day = notice.Day, Time = notice.Time, Place = notice.Place, Created = now });
        await db.SaveChangesAsync(ct);
        var failures = await pcmso.ConferenceAsync(new(site, Failed: true), ct);
        Assert.Equal((2, 1, "Falha de envio"), (failures.NoticeCount, failures.FailedCount, Assert.Single(failures.Notices).Status));
        await pcmso.SaveNoticeSettingAsync(site, new(false, null, null, config.Version), ct);
        Assert.False((await pcmso.ReadNoticeSettingAsync(site, ct)).Enabled);


        var disabled = await pcmso.ReadNoticeSettingAsync(site, ct);
        await Assert.ThrowsAsync<InvalidData>(() => pcmso.SaveNoticeSettingAsync(site,
            new(false, new(10, 0), "Posto fictício", disabled.Version, true, "Nome <nao-autorizado@example.invalid>"), ct));
        await pcmso.SaveNoticeSettingAsync(site,
            new(false, new(10, 0), "Posto fictício", disabled.Version, true, "empregador@example.invalid"), ct);
        var employerSettings = await pcmso.ReadNoticeSettingAsync(site, ct);
        Assert.False(employerSettings.Enabled);
        Assert.True(employerSettings.NotifyEmployer);
        Assert.Equal("empregador@example.invalid", employerSettings.EmployerEmail);
        Assert.DoesNotContain("empregador@example.invalid", (await db.SstPcmsoNoticeSettings.SingleAsync(row => row.EstablishmentId == site, ct)).ProtectedEmployerEmail!);
        var one = await WorkerAsync("Nome reservado " + stamp, role);
        var two = await WorkerAsync("Segundo nome reservado " + stamp, role);
        var batch = new SstPcmsoPlanInput(revision, 1, today.AddDays(2), Workers: [one, two], AutomaticVersion: employerSettings.Version);
        var preview = await pcmso.PlanAsync(program, batch, ct);
        Assert.Null(preview.AutomaticNotice!.EmployerEmail);
        Assert.Empty(await db.SstPcmsoEmployerNotices.Where(row => row.EstablishmentId == site).ToArrayAsync(ct));
        var batchResult = await pcmso.ScheduleAsync(program, batch, ct);
        Assert.Equal((2, 0, 0, true), (batchResult.Created, batchResult.Invitations, batchResult.WithoutContact, batchResult.EmployerNoticeQueued));
        Assert.False((await pcmso.ScheduleAsync(program, batch, ct)).EmployerNoticeQueued);
        var employerNotice = Assert.Single(await db.SstPcmsoEmployerNotices.Where(row => row.EstablishmentId == site).ToArrayAsync(ct));
        var employerJob = await db.Jobs.SingleAsync(row => row.Id == employerNotice.JobId, ct);
        Assert.Equal(SstExamNotices.EmployerJobKind, employerJob.Kind);
        Assert.DoesNotContain("empregador@example.invalid", employerJob.Payload);
        Assert.DoesNotContain(procedure, employerJob.Payload);
        var history = await pcmso.ConferenceAsync(new(site), ct);
        Assert.Equal("Na fila", Assert.Single(history.Notices, item => item.Recipient == "Empregador").Status);
        var noNotice = await WorkerAsync("Somente agendar desta vez", role);
        Assert.False((await pcmso.ScheduleAsync(program, batch with
            { Worker = noNotice, Workers = null, SkipAutomaticNotice = true }, ct)).EmployerNoticeQueued);

        var different = admin.Units.First(unit => unit.BranchId != admin.BranchId);
        var other = await SignIn(db, "admin", different.CompanyId, different.BranchId);
        var otherAudit = new AccessService(db, other);
        var otherStructure = new SstStructure(db, other, otherAudit, product);
        var otherPeople = new SstRelationships(db, otherStructure, other, otherAudit, new ArchiveTestStore(), verifier);
        var outside = new SstPcmso(db, other, otherAudit, otherStructure, otherPeople,
            new(db, other, otherAudit, otherStructure, otherPeople, new(db, other, otherAudit, product)), new(db, other, otherAudit, protection, product), verifier);
        var restricted = await outside.ConferenceAsync(new(site), ct);
        Assert.Empty(restricted.Units);
        Assert.Empty(restricted.Workers);
        Assert.Empty(restricted.Notices);

        Task<Guid> RoleAsync(string name) => structure.SaveAsync(SstStructure.Roles, null, new() { Parent = site, Name = name, Sector = "Operação" }, ct);
        Task<Guid> WorkerAsync(string name, Guid workerRole) => structure.SaveAsync(SstStructure.Workers, null,
            new() { Parent = site, Role = workerRole, Name = name, Code = Guid.NewGuid().ToString("N"), Employment = "Próprio" }, ct);
        async Task PerformAsync(Guid worker, DateOnly date, string title = procedure)
        {
            var id = await exams.SaveAsync(null, new(worker, null, doctor, SstExams.Periodic, date, "Registro de teste", title), ct);
            var examRow = await db.SstExams.SingleAsync(row => row.Id == id, ct);
            examRow.Status = SstExams.Performed;
            examRow.PerformedOn = date;
            await db.SaveChangesAsync(ct);
        }
    }

    [Fact]
    public async Task PcmsoAgeBandsUseBirthdayDeadlinesInBothConferenceAndPlanning()
    {
        await using var db = Open("sst");
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var product = Products.Find("sst")!;
        var admin = await SignIn(db, "admin");
        var protection = new EphemeralDataProtectionProvider();
        var audit = new AccessService(db, admin);
        var structure = new SstStructure(db, admin, audit, product, protection);
        var verifier = new FileVerification(null, 0, false);
        var people = new SstRelationships(db, structure, admin, audit, new ArchiveTestStore(), verifier);
        var exams = new SstExams(db, admin, audit, structure, people, new WorkService(db, admin, audit, product));
        var pcmso = new SstPcmso(db, admin, audit, structure, people, exams, new(db, admin, audit, protection, product), verifier);
        var today = SstTrainings.Today;
        var change = today.AddDays(10);
        var birthday = change.AddYears(-40);
        var stamp = Guid.NewGuid().ToString("N")[..8];
        var employer = await new CompanyService(db, admin, audit).AddClientAsync(new("Empregador periódico " + stamp, null, "Endereço fictício", "", ""), ct);
        var site = await structure.SaveAsync(SstStructure.Establishments, null, new() { Parent = employer, Name = "Unidade fictícia", Responsible = "Pessoa fictícia" }, ct);
        var role = await structure.SaveAsync(SstStructure.Roles, null, new() { Parent = site, Name = "Função fictícia", Sector = "Operação" }, ct);
        var crossing = await WorkerAsync("Aniversário em dez dias", birthday);
        var older = await WorkerAsync("Faixa de 40 anos", today.AddYears(-45));
        var missing = await WorkerAsync("Sem nascimento", null);
        var doctor = await people.SavePersonAsync(null, new("Médica fictícia", "Medicina", "CRM " + stamp, "Ocupacional", today.AddMonths(8), employer), ct);
        const string name = "Exame fictício por faixa";
        var bands = new SstPcmsoAgeBand[] { new(18, 39, 24), new(40, 65, 12) };
        var input = new SstPcmsoInput(site, null, role, doctor, "Programa etário " + stamp, today.AddMonths(-2), today.AddMonths(5),
            null, null, null, null, false, [new(SstExams.Periodic, name, null, bands)], Operation: Guid.NewGuid());
        await Assert.ThrowsAsync<InvalidData>(() => pcmso.SaveAsync(null,
            input with { Protocols = [new(SstExams.Periodic, name, null, [new(18, 40, 24), new(40, 65, 12)])] }, ct));
        var program = await pcmso.SaveAsync(null, input, ct);
        var revision = await pcmso.PublishAsync(program, new(1, Guid.NewGuid()), ct);

        foreach (var worker in new[] { crossing, older })
        {
            var prior = today.AddMonths(-15);
            var id = await exams.SaveAsync(null, new(worker, null, doctor, SstExams.Periodic, prior, "Exame fictício", name), ct);
            var completed = await db.SstExams.SingleAsync(row => row.Id == id, ct);
            completed.Status = SstExams.Performed;
            completed.PerformedOn = prior;
            await db.SaveChangesAsync(ct);
        }
        var data = await pcmso.ConferenceAsync(new(site), ct);
        var due = Assert.Single(data.Workers, row => row.Id == crossing);
        Assert.Equal((SstPcmso.ConferenceSoon, change), (due.Status, due.Obligation!.Due!.Value));
        Assert.Equal(SstPcmso.ConferenceOverdue, data.Workers.Single(row => row.Id == older).Status);
        Assert.Equal(SstPcmso.ConferenceNoRule, data.Workers.Single(row => row.Id == missing).Status);
        Assert.Equal((0, 1), Count(await pcmso.PlanAsync(program, new(revision, 1, change.AddDays(-1), Worker: crossing), ct)));
        Assert.Equal((1, 0), Count(await pcmso.PlanAsync(program, new(revision, 1, change, Worker: crossing), ct)));
        Assert.Equal(1, (await pcmso.PlanAsync(program, new(revision, 1, change, Worker: missing), ct)).WithoutAgeRule);

        var stored = await db.SstWorkers.AsNoTracking().SingleAsync(row => row.Id == crossing, ct);
        Assert.NotNull(stored.ProtectedBirthDate);
        Assert.DoesNotContain(birthday.ToString("yyyy-MM-dd"), stored.ProtectedBirthDate);
        Assert.Equal(birthday, (await structure.GetAsync(SstStructure.Workers, crossing, ct)).Form.BirthDate);
        Assert.All(await structure.ListAsync(SstStructure.Workers, "", site, false, 1, ct), item => Assert.Null(item.Form.BirthDate));
        var form = (await structure.GetAsync(SstStructure.Workers, crossing, ct)).Form;
        await structure.SaveAsync(SstStructure.Workers, crossing, form with { BirthDate = null }, ct);
        Assert.Equal(birthday, (await structure.GetAsync(SstStructure.Workers, crossing, ct)).Form.BirthDate);
        form = (await structure.GetAsync(SstStructure.Workers, crossing, ct)).Form;
        await structure.SaveAsync(SstStructure.Workers, crossing, form with { RemoveBirthDate = true }, ct);
        Assert.Null((await structure.GetAsync(SstStructure.Workers, crossing, ct)).Form.BirthDate);
        Assert.Equal(1, (await pcmso.PlanAsync(program, new(revision, 1, change, Worker: crossing), ct)).WithoutAgeRule);
        await transaction.RollbackAsync(ct);

        static (int Eligible, int Early) Count(SstPcmsoPlan plan) => (plan.Eligible, plan.BeforeInterval);
        Task<Guid> WorkerAsync(string title, DateOnly? birth) => structure.SaveAsync(SstStructure.Workers, null,
            new() { Parent = site, Role = role, Code = Guid.NewGuid().ToString("N"), Name = title, BirthDate = birth, Employment = "Próprio" }, ct);
    }
}
