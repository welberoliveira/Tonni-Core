using System.Data;
using System.IO.Compression;
using System.Text;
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
    public async Task SstPcmsoReportsLatestClassificationsAndRestrictsResultsToClinicalAccess()
    {
        var product = Products.Find("sst")!;
        await using var db = Open(product.Slug);
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var ordinary = await SignIn(db, "admin");
        var admin = await TestWithClinicalGrant(db, ordinary);
        var (exams, pcmso, structure, relationships, audit) = Services(admin);
        var mark = Guid.NewGuid().ToString("N")[..10];
        var today = SstTrainings.Today;
        var prior = today.AddYears(-1);
        var employer = await new CompanyService(db, admin, audit).AddClientAsync(new("Empregador fictício " + mark,
            null, "Endereço de teste", "", ""), ct);
        var site = await structure.SaveAsync(SstStructure.Establishments, null,
            new() { Parent = employer, Name = "Estabelecimento fictício", Responsible = "Pessoa fictícia" }, ct);
        var role = await structure.SaveAsync(SstStructure.Roles, null,
            new() { Parent = site, Name = "Função fictícia", Sector = "Operação" }, ct);
        var doctor = await relationships.SavePersonAsync(null,
            new("Profissional fictício", "Medicina", "CRM fictício " + mark, "Ocupacional", today.AddDays(45), employer), ct);
        var procedure = "Exame complementar fictício " + mark;
        var program = await pcmso.SaveAsync(null, new(site, null, null, doctor, "PCMSO fictício " + mark, today, today.AddDays(30),
            null, null, null, null, false, [new("Periódico", "Procedimento previsto no protocolo", 12)]), ct);
        var revision = await pcmso.PublishAsync(program, new(1, Guid.NewGuid()), ct);
        var workers = new List<Guid>();
        for (var index = 0; index < 6; index++)
        {
            workers.Add(await structure.SaveAsync(SstStructure.Workers, null,
                new() { Parent = site, Role = role, Name = $"Trabalhador fictício {index}", Code = $"{mark}-{index}", Employment = "Próprio" }, ct));
        }
        var plan = await pcmso.ScheduleAsync(program, new(revision, 1, today, Workers: workers.ToArray()), ct);
        var current = await db.SstExams.AsNoTracking().Where(row => plan.Exams.Contains(row.Id)).ToDictionaryAsync(row => row.WorkerId, ct);
        var scheduled = current[workers[5]];
        await Assert.ThrowsAsync<InvalidData>(() => exams.ClassifyAsync(scheduled.Id, new(1, SstExams.ClinicalExam, null, null), ct));
        foreach (var worker in workers.Take(5))
            await exams.ChangeAsync(current[worker].Id, new(1, SstExams.Performed, today, null), ct);

        var amended = current[workers[0]].Id;
        await exams.ClassifyAsync(amended, new(2, SstExams.ComplementaryExam, procedure, SstExams.AbnormalOutcome), ct);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => exams.ClassifyAsync(amended, new(2, SstExams.ComplementaryExam, procedure, SstExams.NormalOutcome), ct));
        await exams.ClassifyAsync(amended, new(3, SstExams.ComplementaryExam, procedure, SstExams.NormalOutcome), ct);
        await exams.ClassifyAsync(amended, new(4, SstExams.ComplementaryExam, procedure, SstExams.NormalOutcome), ct);
        Assert.Equal(2, await db.SstExamClassifications.CountAsync(row => row.ExamId == amended, ct));
        var saved = await exams.ClassificationAsync(amended, ct);
        Assert.Equal((4, procedure, SstExams.NormalOutcome), (saved.Version, saved.Procedure, saved.Outcome));

        await exams.ClassifyAsync(current[workers[1]].Id, new(2, SstExams.ComplementaryExam, procedure.ToUpperInvariant(), SstExams.AbnormalOutcome), ct);
        await exams.ClassifyAsync(current[workers[2]].Id, new(2, SstExams.ComplementaryExam, procedure, null), ct);
        await exams.ClassifyAsync(current[workers[3]].Id, new(2, SstExams.ClinicalExam, null, null), ct);
        var legacy = await exams.SaveAsync(null, new(workers[0], null, doctor, "Periódico", prior, "Teste histórico", null), ct);
        await exams.ChangeAsync(legacy, new(1, SstExams.Performed, prior, null), ct);
        await exams.ClassifyAsync(legacy, new(2, SstExams.ComplementaryExam, procedure, SstExams.AbnormalOutcome), ct);
        db.SstPcmsoExams.Add(new SstPcmsoExam { CompanyId = admin.CompanyId, BranchId = admin.BranchId, RevisionId = revision,
            ExamId = legacy, Protocol = 1, ScheduledFor = prior });
        await db.SaveChangesAsync(ct);

        var report = await pcmso.AnnualAsync(program, today, today, null, ct);
        var summary = Assert.IsType<SstPcmsoClinicalSummary>(report.ClinicalResults);
        Assert.Equal((1, 1, 3, 1, 1, 1), (summary.Current.Clinical, summary.Current.UnknownNature, summary.Current.ComplementaryCount,
            summary.Current.Normal, summary.Current.Altered, summary.Current.Unclassified));
        var group = Assert.Single(summary.Current.Complementary);
        Assert.Equal(procedure, group.Procedure, ignoreCase: true);
        Assert.Equal("Função fictícia", group.Role);
        Assert.Equal(50m, group.AlteredPercent);
        var previous = Assert.IsType<SstPcmsoClinicalPeriod>(summary.Previous);
        Assert.Equal((prior, prior, 1, 100m), (previous.From, previous.To, previous.ComplementaryCount, previous.AlteredPercent));
        Assert.Equal(5, Assert.Single(report.Results).Performed);
        Assert.Equal(1, Assert.Single(report.Results).Scheduled);

        var pdf = await pcmso.AnnualFileAsync(program, today, today, null, false, ct);
        Assert.Contains("50%", Encoding.Latin1.GetString(pdf.Content));
        using var docx = new ZipArchive(new MemoryStream((await pcmso.AnnualFileAsync(program, today, today, null, true, ct)).Content));
        using var document = new StreamReader(docx.GetEntry("word/document.xml")!.Open());
        Assert.Contains("100%", await document.ReadToEndAsync(ct));
        Assert.All(await db.Audit.AsNoTracking().Where(row => row.EntityId == amended && row.Action.StartsWith("sst.exame_classificacao")).ToArrayAsync(ct),
            row => Assert.Null(row.Detail));

        var restricted = new Access();
        await new AccessService(db, restricted).ResolveLocalAsync(ordinary.User.Id, false, ordinary.CompanyId, ordinary.BranchId, ct);
        var (ordinaryExams, ordinaryPcmso, _, _, _) = Services(restricted);
        await Assert.ThrowsAsync<AccessDenied>(() => ordinaryExams.ClassificationAsync(amended, ct));
        await Assert.ThrowsAsync<AccessDenied>(() => ordinaryExams.ClassifyAsync(amended, new(4, SstExams.ClinicalExam, null, null), ct));
        Assert.Null((await ordinaryPcmso.AnnualAsync(program, today, today, null, ct)).ClinicalResults);
        Assert.DoesNotContain("50%", Encoding.Latin1.GetString((await ordinaryPcmso.AnnualFileAsync(program, today, today, null, false, ct)).Content));
        await tx.RollbackAsync(ct);

        (SstExams, SstPcmso, SstStructure, SstRelationships, AccessService) Services(Access access)
        {
            var log = new AccessService(db, access);
            var hierarchy = new SstStructure(db, access, log, product);
            var verifier = new FileVerification(null, 0, false);
            var links = new SstRelationships(db, hierarchy, access, log, new ArchiveTestStore(), verifier);
            var directory = new SstExams(db, access, log, hierarchy, links, new WorkService(db, access, log, product));
            var notices = new SstExamNotices(db, access, log, new EphemeralDataProtectionProvider(), product);
            return (directory, new SstPcmso(db, access, log, hierarchy, links, directory, notices, verifier), hierarchy, links, log);
        }
    }
}
