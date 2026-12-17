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
    public async Task SstAnnualIssuanceKeepsTheReviewedNumbersAndThePreviousReportAfterSourceEdits()
    {
        var product = Products.Find("sst")!;
        await using var db = Open(product.Slug);
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var admin = await TestWithClinicalGrant(db, await SignIn(db, "admin"));
        var protection = new EphemeralDataProtectionProvider();
        var today = SstTrainings.Today;
        var clock = new SstAnnualClock(new DateTimeOffset(today.ToDateTime(new TimeOnly(23, 0)), TimeSpan.FromHours(-3)).ToUniversalTime());
        var (service, pcmso, structure, relationships, log) = Services(admin);
        var marker = Guid.NewGuid().ToString("N")[..10];
        var start = today.AddDays(-3);
        var oldStart = start.AddYears(-1);
        var oldEnd = today.AddYears(-1);
        var employer = await new CompanyService(db, admin, log).AddClientAsync(new($"Empregador fictício {marker}", null,
            "Endereço de teste", "", ""), ct);
        var site = await structure.SaveAsync(SstStructure.Establishments, null, new()
            { Parent = employer, Name = "Estabelecimento fictício", Responsible = "Pessoa fictícia" }, ct);
        var role = await structure.SaveAsync(SstStructure.Roles, null, new() { Parent = site, Name = "Função de teste", Sector = "Operação" }, ct);
        var worker = await structure.SaveAsync(SstStructure.Workers, null, new()
            { Parent = site, Role = role, Name = "Trabalhador fictício", Code = marker, Employment = SstStructure.DirectEmployment }, ct);
        var credential = $"CRM fictício {marker}";
        var doctor = await relationships.SavePersonAsync(null, new("Médico fictício", "Medicina", credential, "Ocupacional", today.AddDays(60), null), ct);
        var program = await pcmso.SaveAsync(null, new(site, null, null, doctor, "PCMSO fictício", start, today.AddDays(30),
            null, null, null, null, false, [new("Periódico", "Procedimento fictício", 12)]), ct);
        var storage = new ArchiveTestStore();
        var files = new FileVerification(null, 0, false);
        var prevention = new SstPrevention(db, admin, log, product, storage, files);
        var agenda = new SstAgenda(db, structure, prevention, new(db, structure, prevention, admin, log, storage, files), admin, log);
        var deadlineFilter = new SstAgendaFilter(Site: site, Kind: SstAgenda.PcmsoAnnualKind, From: start, To: today.AddYears(1).AddDays(1));
        Assert.Empty((await agenda.ObligationsAsync(deadlineFilter, 1, 25, ct)).Rows);
        var revision = await pcmso.PublishAsync(program, new(1, Guid.NewGuid()), ct);
        var firstDeadline = Assert.Single((await agenda.ObligationsAsync(deadlineFilter, 1, 25, ct)).Rows);
        Assert.Equal(program, firstDeadline.Id);
        Assert.Equal(start, firstDeadline.LegalReferenceDay);
        Assert.Equal(start.AddYears(1), firstDeadline.Day);
        Assert.Contains("Previsão", firstDeadline.Title);
        var oldRequest = new SstPcmsoAnnualReviewInput(Guid.NewGuid(), oldStart, oldEnd, "Primeiro relatório fictício.", null);
        Assert.False(await service.CanReviewAsync(program, ct));
        await Assert.ThrowsAsync<AccessDenied>(() => service.ReviewAsync(program, oldRequest, ct));
        var lastGrant = await db.SstClinicalGrants.Where(row => row.BranchId == admin.BranchId).MaxAsync(row => (int?)row.Number, ct) ?? 0;
        db.SstClinicalGrants.Add(new SstClinicalGrant { CompanyId = admin.CompanyId, BranchId = admin.BranchId,
            AccountId = admin.User.Id, ProfessionalId = doctor, OperationId = Guid.NewGuid(), Number = (ushort)(lastGrant + 1),
            Professional = "Médico fictício", Credential = credential, Scope = "Acompanhamento fictício", Validator = "Validação de teste",
            ValidatedAt = DateTimeOffset.UtcNow, ExpiresOn = today.AddDays(60) });
        await db.SaveChangesAsync(ct);
        Assert.True(await service.CanReviewAsync(program, ct));
        await Assert.ThrowsAsync<InvalidData>(() => service.ReviewAsync(program, oldRequest with { To = today.AddDays(1) }, ct));
        await CatAsync(oldStart);
        var initial = await service.ReviewAsync(program, oldRequest, ct);
        Assert.Null(initial.Report.Comparison);
        var previousId = await service.IssueAsync(program, new(initial.Proof), ct);
        Assert.Equal(previousId, await service.IssueAsync(program, new(initial.Proof), ct));
        var first = await service.ReadAsync(program, previousId, ct);
        Assert.Equal("RA001", first.Edition.Code);
        Assert.Equal("Primeiro relatório fictício.", first.Report.Remarks);
        var initialPdf = await service.DownloadAsync(program, previousId, false, ct);
        var initialWord = await service.DownloadAsync(program, previousId, true, ct);
        Assert.Equal(revision, (await db.SstPcmsoAnnualIssues.AsNoTracking().SingleAsync(row => row.Id == previousId, ct)).ProgramRevisionId);
        await Assert.ThrowsAsync<InvalidData>(() => service.ReviewAsync(program, oldRequest with
            { Operation = Guid.NewGuid(), From = oldStart.AddDays(1) }, ct));

        await CatAsync(oldEnd);
        var current = new SstPcmsoAnnualReviewInput(Guid.NewGuid(), start, today, null, null);
        await Assert.ThrowsAsync<InvalidData>(() => service.ReviewAsync(program, current, ct));
        current = current with { Discussion = "Discussão do recorte fictício." };
        var outdated = await service.ReviewAsync(program, current, ct);
        Assert.Equal(previousId, outdated.Report.Comparison!.Previous.Id);
        Assert.Equal(1, outdated.Report.ClinicalResults!.Previous!.CatCount);
        await CatAsync(start);
        await CatAsync(today);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => service.IssueAsync(program, new(outdated.Proof), ct));
        var checkedReport = await service.ReviewAsync(program, current, ct);
        var reportId = await service.IssueAsync(program, new(checkedReport.Proof), ct);
        var published = await service.ReadAsync(program, reportId, ct);
        Assert.Equal(previousId, published.Edition.PreviousId);
        Assert.Equal(1m, published.Report.Comparison!.Rows.Single(row => row.Label.StartsWith("CATs")).Delta);
        Assert.Equal(current.Discussion, published.Report.Discussion);
        var pdf = Encoding.Latin1.GetString((await service.DownloadAsync(program, reportId, false, ct)).Content);
        Assert.Contains("RA001", pdf);
        Assert.Contains("Discuss", pdf);
        using var word = new ZipArchive(new MemoryStream((await service.DownloadAsync(program, reportId, true, ct)).Content));
        using var part = new StreamReader(word.GetEntry("word/document.xml")!.Open());
        Assert.Contains(current.Discussion!, await part.ReadToEndAsync(ct));

        var correction = await service.ReviewAsync(program, oldRequest with { Operation = Guid.NewGuid(), Discussion = "Incluída uma CAT fictícia." }, ct);
        Assert.Equal("RA001", correction.Corrects);
        clock.Current = clock.Current.AddHours(2);
        var correctedId = await service.IssueAsync(program, new(correction.Proof), ct);
        var history = await service.HistoryAsync(program, 1, ct);
        Assert.Equal([correctedId, reportId, previousId], history.Rows.Select(row => row.Id));
        Assert.Equal(previousId, history.Rows[0].SupersedesId);
        Assert.Equal("RA001", history.Rows[0].SupersedesCode);
        var nextDeadline = Assert.Single((await agenda.ObligationsAsync(deadlineFilter, 1, 25, ct)).Rows);
        Assert.Equal(SstAgenda.PcmsoAnnual, nextDeadline.Source);
        Assert.Equal(today, nextDeadline.LegalReferenceDay);
        Assert.Equal(today.AddYears(1), nextDeadline.Day);
        Assert.False(agenda.MayManageObligation(nextDeadline));
        Assert.Equal(correctedId, (await pcmso.AnnualAsync(program, start, today, null, ct)).Comparison!.Previous.Id);
        Assert.Equal(previousId, (await service.ReadAsync(program, reportId, ct)).Report.Comparison!.Previous.Id);
        Assert.Equal(initialPdf.Content, (await service.DownloadAsync(program, previousId, false, ct)).Content);
        Assert.Equal(initialWord.Content, (await service.DownloadAsync(program, previousId, true, ct)).Content);
        Assert.All(await db.Audit.Where(row => row.Action.StartsWith("sst.pcmso_emissao_anual_")).ToArrayAsync(ct), row => Assert.Null(row.Detail));

        var outside = admin.Units.First(unit => unit.BranchId != admin.BranchId && unit.CompanyId == admin.CompanyId && unit.Active);
        var (outsideService, _, _, _, _) = Services(await TestWithClinicalGrant(db, await SignIn(db, "admin", outside.CompanyId, outside.BranchId)));
        await Assert.ThrowsAsync<MissingRecord>(() => outsideService.DownloadAsync(program, reportId, false, ct));
        var ordinary = new Access();
        await new AccessService(db, ordinary).ResolveLocalAsync(admin.User.Id, false, admin.CompanyId, admin.BranchId, ct);
        var (regular, regularReports, _, _, _) = Services(ordinary);
        await Assert.ThrowsAsync<AccessDenied>(() => regular.ReadAsync(program, reportId, ct));
        Assert.Null((await regularReports.AnnualAsync(program, start, today, null, ct)).Comparison);
        await tx.RollbackAsync(ct);

        Task<Guid> CatAsync(DateOnly date) => pcmso.SaveCatAsync(program, null, new(Guid.NewGuid(), worker, role,
            Receipt: $"1.1.{Random.Shared.NextInt64(1, long.MaxValue):D19}", IssuedOn: date, Communication: SstPcmso.CatInitial,
            Occurrence: "Típico", Confirmed: true), ct);
        (SstPcmsoAnnualIssuance, SstPcmso, SstStructure, SstRelationships, AccessService) Services(Access access)
        {
            var audit = new AccessService(db, access);
            var hierarchy = new SstStructure(db, access, audit, product);
            var verifier = new FileVerification(null, 0, false);
            var links = new SstRelationships(db, hierarchy, access, audit, new ArchiveTestStore(), verifier);
            var exams = new SstExams(db, access, audit, hierarchy, links, new WorkService(db, access, audit, product));
            var notices = new SstExamNotices(db, access, audit, protection, product);
            var reports = new SstPcmso(db, access, audit, hierarchy, links, exams, notices, verifier);
            return (new(db, access, audit, reports, protection, clock), reports, hierarchy, links, audit);
        }
    }

    private sealed class SstAnnualClock(DateTimeOffset current) : TimeProvider
    {
        public DateTimeOffset Current { get; set; } = current;
        public override DateTimeOffset GetUtcNow() => Current;
    }
}
