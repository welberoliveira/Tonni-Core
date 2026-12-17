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
    public async Task SstPcmsoUsesDatedFollowupAndCountsWorkersRatherThanDiagnoses()
    {
        var product = Products.Find("sst")!;
        await using var db = Open(product.Slug);
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var ordinary = await SignIn(db, "admin");
        var admin = await TestWithClinicalGrant(db, ordinary);
        var (pcmso, structure, relations, audit) = Services(admin);
        var today = SstTrainings.Today;
        var start = today.AddDays(-10);
        var end = today.AddDays(-1);
        var priorStart = start.AddYears(-1);
        var mark = Guid.NewGuid().ToString("N")[..10];
        var employer = await new CompanyService(db, admin, audit).AddClientAsync(new("Empregador fictício " + mark,
            null, "Endereço de teste", "", ""), ct);
        var site = await structure.SaveAsync(SstStructure.Establishments, null,
            new() { Parent = employer, Name = "Estabelecimento de teste", Responsible = "Pessoa fictícia" }, ct);
        var function = await structure.SaveAsync(SstStructure.Roles, null, new() { Parent = site, Sector = "Produção", Name = "Operador" }, ct);
        var transfer = await structure.SaveAsync(SstStructure.Roles, null, new() { Parent = site, Sector = "Expedição", Name = "Conferente" }, ct);
        var doctor = await relations.SavePersonAsync(null, new("Profissional fictício", "Medicina", "CRM fictício " + mark,
            "Ocupacional", today.AddDays(30), employer), ct);
        var program = await PublishAsync(null);
        var originalRole = await PublishAsync(function);
        var chronic = await WorkerAsync("A", function);
        var moved = await WorkerAsync("B", transfer);
        var entrant = await WorkerAsync("C", transfer);
        var healthy = await WorkerAsync("D", function);
        var uncovered = await WorkerAsync("E", transfer);

        await FollowupAsync(chronic, function, priorStart.AddDays(-10));
        await FollowupAsync(moved, function, start.AddDays(-2), start.AddDays(3));
        var joining = new SstPcmsoFollowupInput(Guid.NewGuid(), moved, transfer, From: start.AddDays(4));
        var following = await pcmso.SaveFollowupAsync(program, null, joining, ct);
        Assert.Equal(following, await pcmso.SaveFollowupAsync(program, null, joining, ct));
        await Assert.ThrowsAsync<InvalidData>(() => pcmso.SaveFollowupAsync(program, null,
            joining with { Operation = Guid.NewGuid(), From = start.AddDays(3) }, ct));
        await Assert.ThrowsAsync<AccessDenied>(() => MissingClinicalPermissionCheck());
        await FollowupAsync(entrant, transfer, start.AddDays(2));
        await FollowupAsync(healthy, function, start);

        await ConfirmAsync(chronic, priorStart.AddDays(-4), "M54.5");
        var newCase = new SstPcmsoDiseaseInput(Guid.NewGuid(), moved, "G56.0", start.AddDays(5), Confirmed: true);
        await Assert.ThrowsAsync<InvalidData>(() => pcmso.SaveDiseaseAsync(program, null, newCase with { Confirmed = false }, ct));
        var first = await pcmso.SaveDiseaseAsync(program, null, newCase, ct);
        Assert.Equal(first, await pcmso.SaveDiseaseAsync(program, null, newCase, ct));
        await Assert.ThrowsAsync<InvalidData>(() => pcmso.SaveDiseaseAsync(program, null, newCase with { Operation = Guid.NewGuid() }, ct));
        await ConfirmAsync(moved, start.AddDays(6), "M54.5");
        await ConfirmAsync(entrant, start.AddDays(3), "M54.5", end);
        await ConfirmAsync(uncovered, start.AddDays(3), "G56.0");
        Assert.Equal("G560", (await pcmso.ReadDiseaseAsync(program, first, ct)).Record.Cid);
        Assert.Equal(5, (await pcmso.DiseaseListAsync(program, false, 1, ct)).Rows.Count);
        Assert.Equal(5, (await pcmso.FollowupListAsync(program, false, 1, ct)).Rows.Count);
        Assert.All((await pcmso.SurveillanceOptionsAsync(program, false, mark, null, ct)).Workers,
            item => Assert.Contains(mark.ToUpperInvariant(), item.Label));

        var summary = (await pcmso.AnnualAsync(program, start, end, null, ct)).ClinicalResults!;
        var result = Assert.IsType<SstPcmsoDiseaseStatistics>(summary.Current.Diseases);
        Assert.Equal(new SstPcmsoDiseaseStatistic("Total do recorte", 2, 1, 4, 2), result.Total);
        Assert.Equal(50m, result.Total.Incidence);
        Assert.Equal(50m, result.Total.Prevalence);
        Assert.Equal(1, result.WorkersWithoutFollowup);
        Assert.Equal(new SstPcmsoDiseaseStatistic("Produção · Operador", 2, 1, 2, 1), result.Functions.Single(row => row.Function.StartsWith("Produção")));
        var endingRole = result.Functions.Single(row => row.Function.StartsWith("Expedição"));
        Assert.Equal((0, 0, 2, 1), (endingRole.AtRisk, endingRole.NewlyConfirmed, endingRole.FollowedAtEnd, endingRole.WithActiveDisease));
        Assert.Null(endingRole.Incidence);
        Assert.Equal(100m, summary.Previous!.Diseases!.Total.Prevalence);
        Assert.Null(summary.Previous.Diseases.Total.Incidence);
        var narrowed = (await pcmso.AnnualAsync(originalRole, start, end, null, ct)).ClinicalResults!.Current.Diseases!;
        Assert.Equal((2, 0, 2, 1), (narrowed.Total.AtRisk, narrowed.Total.NewlyConfirmed, narrowed.Total.FollowedAtEnd, narrowed.Total.WithActiveDisease));
        Assert.Null(narrowed.WorkersWithoutFollowup);
        Assert.Equal(today, (await pcmso.AnnualAsync(program, start, today.AddDays(20), null, ct)).ClinicalResults!.Current.Diseases!.Through);

        await pcmso.SetDiseaseActiveAsync(program, first, new(1, false), ct);
        Assert.Equal(first, Assert.Single((await pcmso.DiseaseListAsync(program, true, 1, ct)).Rows).Record.Id);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => pcmso.SetDiseaseActiveAsync(program, first, new(1, true), ct));
        await pcmso.SetDiseaseActiveAsync(program, first, new(2, true), ct);
        await pcmso.SaveDiseaseAsync(program, first, newCase with { Version = 3, EndedOn = end }, ct);
        Assert.Equal(end, (await pcmso.ReadDiseaseAsync(program, first, ct)).Record.EndedOn);
        Assert.Equal(2, (await pcmso.AnnualAsync(program, start, end, null, ct)).ClinicalResults!.Current.Diseases!.Total.WithActiveDisease);
        var file = Encoding.Latin1.GetString((await pcmso.AnnualFileAsync(program, start, end, null, false, ct)).Content);
        Assert.Contains("50%", file);
        Assert.DoesNotContain("G560", file);
        Assert.DoesNotContain("Pessoa sintética", file);
        using var word = new ZipArchive(new MemoryStream((await pcmso.AnnualFileAsync(program, start, end, null, true, ct)).Content));
        using var body = new StreamReader(word.GetEntry("word/document.xml")!.Open());
        var wordText = await body.ReadToEndAsync(ct);
        Assert.Contains("50%", wordText);
        Assert.DoesNotContain("G560", wordText);
        Assert.All(await db.Audit.Where(row => row.Action.StartsWith("sst.pcmso_doenca_")).ToArrayAsync(ct), row => Assert.Null(row.Detail));
        await tx.RollbackAsync(ct);

        async Task MissingClinicalPermissionCheck()
        {
            var restricted = new Access();
            await new AccessService(db, restricted).ResolveLocalAsync(ordinary.User.Id, false, ordinary.CompanyId, ordinary.BranchId, ct);
            try { await Services(restricted).Pcmso.DiseaseListAsync(program, false, 1, ct); }
            finally { await SignIn(db, "admin", admin.CompanyId, admin.BranchId); }
        }
        Task<Guid> WorkerAsync(string code, Guid role) => structure.SaveAsync(SstStructure.Workers, null,
            new() { Parent = site, Role = role, Name = "Pessoa sintética " + code, Code = mark + code, Employment = SstStructure.DirectEmployment }, ct);
        Task<Guid> FollowupAsync(Guid worker, Guid role, DateOnly from, DateOnly? through = null) =>
            pcmso.SaveFollowupAsync(program, null, new(Guid.NewGuid(), worker, role, From: from, Through: through), ct);
        Task<Guid> ConfirmAsync(Guid worker, DateOnly on, string cid, DateOnly? ended = null) =>
            pcmso.SaveDiseaseAsync(program, null, new(Guid.NewGuid(), worker, cid, on, ended, true), ct);
        async Task<Guid> PublishAsync(Guid? role)
        {
            var id = await pcmso.SaveAsync(null, new(site, null, role, doctor, "PCMSO fictício", today, today.AddDays(25),
                null, null, null, null, false, [new("Periódico", "Procedimento fictício", 12)]), ct);
            await pcmso.PublishAsync(id, new(1, Guid.NewGuid()), ct);
            return id;
        }
        (SstPcmso Pcmso, SstStructure Structure, SstRelationships Relations, AccessService Audit) Services(Access access)
        {
            var log = new AccessService(db, access);
            var hierarchy = new SstStructure(db, access, log, product);
            var verifier = new FileVerification(null, 0, false);
            var links = new SstRelationships(db, hierarchy, access, log, new ArchiveTestStore(), verifier);
            var exams = new SstExams(db, access, log, hierarchy, links, new WorkService(db, access, log, product));
            var notices = new SstExamNotices(db, access, log, new EphemeralDataProtectionProvider(), product);
            return (new SstPcmso(db, access, log, hierarchy, links, exams, notices, verifier), hierarchy, links, log);
        }
    }
}
