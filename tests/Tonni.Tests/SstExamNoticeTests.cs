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
    public async Task SstSchedulesInvitationsWithPcmsoAndRevalidatesContactAndExamBeforeSending()
    {
        var product = Products.Find("sst")!;
        await using var db = Open(product.Slug);
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var admin = await SignIn(db, "admin");
        var audit = new AccessService(db, admin);
        var protection = new EphemeralDataProtectionProvider();
        var notices = new SstExamNotices(db, admin, audit, protection, product);
        var structure = new SstStructure(db, admin, audit, product);
        var verifier = new FileVerification(null, 0, false);
        var relationships = new SstRelationships(db, structure, admin, audit, new ArchiveTestStore(), verifier);
        var exams = new SstExams(db, admin, audit, structure, relationships, new WorkService(db, admin, audit, product));
        var pcmso = new SstPcmso(db, admin, audit, structure, relationships, exams, notices, verifier);
        var mark = Guid.NewGuid().ToString("N")[..8];
        var today = SstTrainings.Today;
        var day = today.AddDays(3);
        var employer = await new CompanyService(db, admin, audit).AddClientAsync(new("Empregador fictício de convocação " + mark,
            null, "Endereço de teste", "", ""), ct);
        var site = await structure.SaveAsync(SstStructure.Establishments, null,
            new() { Parent = employer, Name = "Estabelecimento de teste", Responsible = "Pessoa fictícia" }, ct);
        var role = await structure.SaveAsync(SstStructure.Roles, null, new() { Parent = site, Name = "Função fictícia", Sector = "Operação" }, ct);
        var worker = await WorkerAsync("Pessoa fictícia com contato", "A" + mark);
        var withoutContact = await WorkerAsync("Pessoa fictícia sem contato", "B" + mark);
        var doctor = await relationships.SavePersonAsync(null, new("Profissional de teste", "Medicina", "CRM fictício " + mark,
            "Ocupacional", day.AddDays(30), employer), ct);
        const string initialEmail = "anterior@example.invalid";
        const string revisedEmail = "atual@example.invalid";
        await notices.SaveContactAsync(worker, new(initialEmail, 0), ct);
        var savedContact = await notices.ReadContactAsync(worker, ct);
        Assert.Equal(initialEmail, savedContact.Email);
        Assert.DoesNotContain(initialEmail, (await db.SstExamContacts.SingleAsync(row => row.WorkerId == worker, ct)).ProtectedEmail);

        var program = await pcmso.SaveAsync(null, new(site, null, null, doctor, "PCMSO de teste", today, day.AddDays(15),
            null, null, null, null, false, [new("Periódico", "Procedimento reservado de teste", 12)]), ct);
        var revision = await pcmso.PublishAsync(program, new(1, Guid.NewGuid()), ct);
        var input = new SstPcmsoPlanInput(revision, 1, day, Workers: [worker, withoutContact],
            Invitation: new(new TimeOnly(10, 15), "Local fictício de comparecimento"));
        var preview = await pcmso.PlanAsync(program, input, ct);
        Assert.True(Assert.Single(preview.Workers, row => row.Id == worker).HasContact);
        Assert.False(Assert.Single(preview.Workers, row => row.Id == withoutContact).HasContact);
        var plan = await pcmso.ScheduleAsync(program, input, ct);
        Assert.Equal((2, 1, 1), (plan.Created, plan.Invitations, plan.WithoutContact));
        Assert.Equal(0, (await pcmso.ScheduleAsync(program, input, ct)).Created);
        var created = await db.SstExams.AsNoTracking().Where(row => plan.Exams.Contains(row.Id)).ToArrayAsync(ct);
        var exam = Assert.Single(created, row => row.WorkerId == worker);
        var missing = Assert.Single(created, row => row.WorkerId == withoutContact);
        Assert.Equal(SstExams.Scheduled, missing.Status);
        var firstNotice = Assert.Single((await notices.ReadAsync(exam.Id, ct)).History);
        Assert.Equal("Na fila", firstNotice.Status);
        Assert.Empty((await notices.ReadAsync(missing.Id, ct)).History);
        var firstJob = await JobAsync(firstNotice.Id);

        await notices.SaveContactAsync(worker, new(revisedEmail, savedContact.Version), ct);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => notices.SaveContactAsync(worker, new(initialEmail, savedContact.Version), ct));
        var deliveries = new List<(IdentityMessage Message, Guid Id)>();
        Task Transport(IdentityMessage message, Guid id, CancellationToken token)
        {
            deliveries.Add((message, id));
            return Task.CompletedTask;
        }
        Assert.Null(await notices.DeliverAsync(firstJob, Transport, ct));
        Assert.Empty(deliveries);

        var manual = new SstExamNoticeInput(exam.Version, Guid.NewGuid(), new(10, 15), "Local fictício de comparecimento");
        var notice = await notices.QueueAsync(exam.Id, manual, ct);
        Assert.Equal(notice, await notices.QueueAsync(exam.Id, manual, ct));
        Assert.Equal(notice, await notices.QueueAsync(exam.Id, manual with { Operation = Guid.NewGuid() }, ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => notices.QueueAsync(exam.Id, manual with { Place = "Outro local" }, ct));
        var job = await JobAsync(notice);
        Assert.DoesNotContain(revisedEmail, job.Payload);
        Assert.DoesNotContain(exam.Procedure, job.Payload);
        await Assert.ThrowsAsync<IOException>(() => notices.DeliverAsync(job, async (message, id, token) =>
        {
            await Transport(message, id, token);
            throw new IOException("Falha transitória no transporte de teste.");
        }, ct));
        var sent = Assert.Single(deliveries);
        Assert.Equal((revisedEmail, notice), (sent.Message.Email, sent.Id));
        Assert.Contains("10:15", sent.Message.Message);
        Assert.Contains("Local fictício de comparecimento", sent.Message.Message);
        Assert.DoesNotContain(exam.Procedure, sent.Message.Message);
        Assert.DoesNotContain(exam.Worker, sent.Message.Message);
        Assert.DoesNotContain(exam.Kind, sent.Message.Title);
        Assert.Equal("Na fila", Assert.Single((await notices.ReadAsync(exam.Id, ct)).History, row => row.Id == notice).Status);
        Assert.Equal(SstExams.Scheduled, (await exams.ReadAsync(exam.Id, ct)).Record.Status);
        Assert.Equal(notice, await notices.QueueAsync(exam.Id, manual, ct));

        await notices.SaveContactAsync(withoutContact, new("ausente@example.invalid", 0), ct);
        var stale = await notices.QueueAsync(missing.Id, manual with { Operation = Guid.NewGuid() }, ct);
        var inputReschedule = new SstExamInput(withoutContact, null, doctor, missing.Kind, day.AddDays(1), missing.Origin, missing.Procedure, missing.Version);
        await exams.SaveAsync(missing.Id, inputReschedule, ct);
        Assert.Null(await notices.DeliverAsync(await JobAsync(stale), Transport, ct));
        Assert.Single(deliveries);

        var otherMembership = await db.Memberships.IgnoreQueryFilters()
            .FirstAsync(row => row.AccountId == admin.User.Id && row.Active && row.BranchId != admin.BranchId, ct);
        var outside = await SignIn(db, "admin", otherMembership.CompanyId, otherMembership.BranchId);
        var other = new SstExamNotices(db, outside, new AccessService(db, outside), protection, product);
        await Assert.ThrowsAsync<MissingRecord>(() => other.ReadContactAsync(worker, ct));
        await Assert.ThrowsAsync<MissingRecord>(() => other.ReadAsync(exam.Id, ct));
        await tx.RollbackAsync(ct);

        Task<Guid> WorkerAsync(string name, string registration) => structure.SaveAsync(SstStructure.Workers, null,
            new() { Parent = site, Role = role, Name = name, Code = registration, Employment = "Próprio" }, ct);

        async Task<QueuedJob> JobAsync(Guid id)
        {
            var jobId = await db.SstExamNotices.Where(row => row.Id == id).Select(row => row.JobId).SingleAsync(ct);
            return await db.Jobs.SingleAsync(row => row.Id == jobId, ct);
        }
    }
}
