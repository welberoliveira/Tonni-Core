using System.Data;
using System.Text;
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
    public async Task SstPortalKeepsPublishedContentPrivateAndIssuesTrainingAfterLearningAndPractice()
    {
        await using var db = Open("sst");
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var product = Products.Find("sst")!;
        var tech = await SignIn(db, "tecnico");
        var admin = await SignIn(db, "admin", tech.CompanyId, tech.BranchId);
        var audit = new AccessService(db, admin);
        var structure = new SstStructure(db, admin, audit, product);
        var storage = new ArchiveTestStore();
        var verifier = new FileVerification(null, 0, false);
        var relationships = new SstRelationships(db, structure, admin, audit, storage, verifier);
        var trainings = new SstTrainings(db, structure, admin, audit, storage, verifier, relationships);
        var portal = new SstPortal(db, admin, audit, structure);
        var learner = new SstPortalLearning(db, product, new EphemeralDataProtectionProvider());
        var marker = "Portal fictício " + Guid.NewGuid().ToString("N")[..8];
        var initial = await portal.TotalsAsync(ct);
        var client = await new CompanyService(db, admin, audit).AddClientAsync(new(marker, null, "Endereço de teste", "", ""), ct);
        var site = await structure.SaveAsync(SstStructure.Establishments, null, new() { Parent = client, Name = marker, Responsible = "Pessoa fictícia" }, ct);
        var role = await structure.SaveAsync(SstStructure.Roles, null, new() { Parent = site, Name = "Técnica fictícia", Sector = "Operação" }, ct);
        var outsideRole = await structure.SaveAsync(SstStructure.Roles, null, new() { Parent = site, Name = "Outra função", Sector = "Operação" }, ct);
        var worker = await WorkerAsync("Participante fictícia", role);
        var peer = await WorkerAsync("Outra participante fictícia", role);
        var ineligible = await WorkerAsync("Fora da função", outsideRole);
        var group = await trainings.SaveGroupAsync(null, new(site, role, marker), ct);
        var catalog = await trainings.SaveCourseAsync(null, new(group, "FIC", marker, "Currículo da primeira versão", 3, 12), ct);
        var material = new SstPortalMaterial([new("Lição inicial", "Texto original", null), new("Lição final", null, "https://example.org/video")],
            [new("O que fazer?", ["Primeira opção", "Segunda opção", "Terceira opção"], 1)]);
        var input = new SstPortalCourseInput(catalog, marker, "Instrutora fictícia", 100, true, material, Operation: Guid.NewGuid());
        await Assert.ThrowsAsync<InvalidData>(() => portal.SaveAsync(null, input with
        {
            Material = material with { Lessons = [new("Endereço inválido", null, "http://example.org/video")] }
        }, ct));
        var course = await portal.SaveAsync(null, input, ct);
        Assert.Equal(course, await portal.SaveAsync(null, input, ct));
        Assert.DoesNotContain(await portal.PublishedAsync(ct), row => row.Id == course);
        await Assert.ThrowsAsync<InvalidData>(() => portal.EnrollAsync(new(course, worker), ct));
        var draft = await portal.DraftAsync(course, ct);
        await portal.PublishAsync(course, draft.Course.Version, ct);
        Assert.Contains(await portal.PublishedAsync(ct), row => row.Id == course);
        Assert.DoesNotContain(await portal.WorkersAsync(course, ct), row => row.Id == ineligible);
        await Assert.ThrowsAsync<InvalidData>(() => portal.EnrollAsync(new(course, ineligible), ct));
        var enrollInput = new SstPortalEnrollInput(course, worker, Operation: Guid.NewGuid());
        var access = await portal.EnrollAsync(enrollInput, ct);
        Assert.Equal(access.Id, (await portal.EnrollAsync(enrollInput, ct)).Id);
        Assert.Null((await portal.EnrollAsync(enrollInput, ct)).Code);
        await Assert.ThrowsAsync<InvalidData>(() => portal.EnrollAsync(new(course, worker), ct));
        Assert.DoesNotContain(await portal.WorkersAsync(course, ct), row => row.Id == worker);
        var original = await learner.OpenAsync(access.Code, ct);
        Assert.Empty(original.Questions);
        var row = await portal.EnrollmentAsync(access.Id, ct);
        await Assert.ThrowsAsync<InvalidData>(() => portal.PracticeAsync(row.Id, row.Version, "Teste fora da ordem", ct));
        await Assert.ThrowsAsync<InvalidData>(() => learner.GradeAsync(original.Ticket, original.Version, [1], ct));
        await Assert.ThrowsAsync<InvalidData>(() => learner.MarkLessonAsync(original.Ticket, original.Version, 1, ct));
        var renewed = await portal.ReissueAsync(row.Id, row.Version, 7, ct);
        await Assert.ThrowsAsync<InvalidData>(() => learner.OpenAsync(access.Code, ct));
        await Assert.ThrowsAsync<InvalidData>(() => learner.ReopenAsync(original.Ticket, ct));
        var opened = await learner.OpenAsync(renewed.Code!.ToLowerInvariant(), ct);

        var current = await portal.DraftAsync(course, ct);
        await trainings.SaveCourseAsync(catalog, new(group, "FIC", "Novo currículo", "Currículo atualizado", 8, 6, 1), ct);
        await portal.SaveAsync(course, input with { Version = current.Course.Version, RequiresPractice = false,
            Material = new([new("Conteúdo novo", "Segunda versão", null)], material.Questions) }, ct);
        current = await portal.DraftAsync(course, ct);
        Assert.True(current.Course.UnpublishedChanges);
        await portal.PublishAsync(course, current.Course.Version, ct);
        Assert.Equal(2, (await portal.DraftAsync(course, ct)).Revisions.Count);
        Assert.Equal("Texto original", (await learner.ReopenAsync(opened.Ticket, ct)).Lessons[0].Text);
        var lesson = await learner.MarkLessonAsync(opened.Ticket, opened.Version, 0, ct);
        Assert.Equal(1, (await learner.MarkLessonAsync(opened.Ticket, opened.Version, 0, ct)).LessonsDone);
        var assessment = await learner.MarkLessonAsync(lesson.Ticket, lesson.Version, 1, ct);
        Assert.Equal(3, Assert.Single(assessment.Questions).Choices.Length);
        Assert.DoesNotContain("\"Answer\"", JsonSerializer.Serialize(assessment));
        var failed = await learner.GradeAsync(assessment.Ticket, assessment.Version, [0], ct);
        Assert.False(failed.Passed);
        Assert.Equal(0, failed.LastScore);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => learner.GradeAsync(assessment.Ticket, assessment.Version, [1], ct));
        var passed = await learner.GradeAsync(failed.Ticket, failed.Version, [1], ct);
        Assert.True(passed.Passed);
        Assert.Equal("Falta a prática", passed.Status);
        Assert.Equal(initial.Practice + 1, (await portal.TotalsAsync(ct)).Practice);
        Assert.Null((await portal.EnrollmentAsync(row.Id, ct)).Training);
        await portal.PracticeAsync(row.Id, passed.Version, "Teste de execução documentado", ct);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => portal.PracticeAsync(row.Id, passed.Version, "Reenvio", ct));
        var complete = await portal.EnrollmentAsync(row.Id, ct);
        Assert.Equal("Concluída", complete.Status);
        var training = await db.SstTrainings.SingleAsync(item => item.Id == complete.Training, ct);
        Assert.Equal("Currículo da primeira versão", training.Curriculum);
        Assert.Equal(3, training.Hours);
        Assert.Equal(training.Day.AddMonths(12), training.ExpiresOn);
        var pdf = await trainings.CertificateAsync(training.Id, worker, ct);
        Assert.StartsWith("%PDF-", Encoding.ASCII.GetString(pdf.Content.AsSpan(0, 5)));
        var filtered = await portal.EnrollmentsAsync(marker, "Concluída", course, 1, ct);
        Assert.Equal(row.Id, Assert.Single(filtered).Id);

        var other = await portal.EnrollAsync(new(course, peer), ct);
        var newCourse = await learner.OpenAsync(other.Code, ct);
        Assert.Equal(2, newCourse.Revision);
        var newLesson = await learner.MarkLessonAsync(newCourse.Ticket, newCourse.Version, 0, ct);
        var automatically = await learner.GradeAsync(newLesson.Ticket, newLesson.Version, [1], ct);
        Assert.Equal("Concluída", automatically.Status);
        Assert.NotNull(automatically.TrainingNumber);
        Assert.Equal(1, (await learner.GradeAsync(newLesson.Ticket, newLesson.Version, [1], ct)).Attempts);
        Assert.Equal(initial.Completed + 2, (await portal.TotalsAsync(ct)).Completed);

        var again = await portal.EnrollAsync(new(course, worker), ct);
        var mutable = await db.SstPortalEnrollments.SingleAsync(item => item.Id == again.Id, ct);
        mutable.ExpiresAt = DateTimeOffset.UtcNow.AddSeconds(-1);
        await db.SaveChangesAsync(ct);
        await Assert.ThrowsAsync<InvalidData>(() => learner.OpenAsync(again.Code, ct));
        var againCode = await portal.ReissueAsync(again.Id, mutable.Version, 30, ct);
        var live = await learner.OpenAsync(againCode.Code, ct);
        await portal.CancelAsync(again.Id, live.Version, ct);
        await Assert.ThrowsAsync<InvalidData>(() => learner.ReopenAsync(live.Ticket, ct));
        Assert.Equal("Cancelada", (await portal.EnrollmentAsync(again.Id, ct)).Status);
        current = await portal.DraftAsync(course, ct);
        await portal.ArchiveAsync(course, current.Course.Version, true, ct);
        Assert.DoesNotContain(await portal.PublishedAsync(ct), item => item.Id == course);
        Assert.Contains(await portal.CoursesAsync(marker, true, 1, ct), item => item.Id == course);
        Assert.Equal("Concluída", (await learner.ReopenAsync(newCourse.Ticket, ct)).Status);

        await SignIn(db, "tecnico", tech.CompanyId, tech.BranchId);
        var techAudit = new AccessService(db, tech);
        var restricted = new SstPortal(db, tech, techAudit, new(db, tech, techAudit, product));
        await Assert.ThrowsAsync<AccessDenied>(() => restricted.EnrollmentAsync(access.Id, ct));
        var otherUnit = admin.Units.First(unit => unit.BranchId != admin.BranchId);
        var otherAdmin = await SignIn(db, "admin", otherUnit.CompanyId, otherUnit.BranchId);
        var otherAudit = new AccessService(db, otherAdmin);
        var otherPortal = new SstPortal(db, otherAdmin, otherAudit, new(db, otherAdmin, otherAudit, product));
        await Assert.ThrowsAsync<MissingRecord>(() => otherPortal.EnrollmentAsync(access.Id, ct));
        Assert.Empty(await otherPortal.CoursesAsync(marker, false, 1, ct));

        Task<Guid> WorkerAsync(string name, Guid function) => structure.SaveAsync(SstStructure.Workers, null,
            new() { Parent = site, Role = function, Name = name, Code = Guid.NewGuid().ToString("N"), Employment = "Próprio" }, ct);
    }
}
