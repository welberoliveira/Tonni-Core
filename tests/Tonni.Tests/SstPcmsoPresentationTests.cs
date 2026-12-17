using System.IO.Compression;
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
    public async Task PcmsoReviewsScopedOccupationalRisksAndKeepsTheOriginalPdfAndWord()
    {
        await using var db = Open("sst");
        await using var transaction = await db.Database.BeginTransactionAsync();
        var ct = CancellationToken.None;
        var actor = await SignIn(db, "admin");
        var product = Products.Find("sst")!;
        var verifier = new FileVerification(null, 0, false);
        var audit = new AccessService(db, actor);
        var structure = new SstStructure(db, actor, audit, product);
        var store = new ArchiveTestStore();
        var people = new SstRelationships(db, structure, actor, audit, store, verifier);
        var prevention = new SstPrevention(db, actor, audit, product, store, verifier);
        var pcmso = For(actor);
        var today = SstTrainings.Today;
        var tag = Guid.NewGuid().ToString("N")[..8];
        var employer = await new CompanyService(db, actor, audit).AddClientAsync(new("Empregador fictício PCMSO " + tag, null, "Endereço fictício", "", ""), ct);
        var site = await structure.SaveAsync(SstStructure.Establishments, null, new() { Parent = employer, Name = "Estabelecimento de teste",
            Responsible = "Responsável fictício" }, ct);
        var otherSite = await structure.SaveAsync(SstStructure.Establishments, null, new() { Parent = employer, Name = "Outro estabelecimento",
            Responsible = "Responsável fictício" }, ct);
        var firstRole = await structure.SaveAsync(SstStructure.Roles, null, new() { Parent = site, Name = "Função escolhida", Sector = "Setor A" }, ct);
        var secondRole = await structure.SaveAsync(SstStructure.Roles, null, new() { Parent = site, Name = "Outra função", Sector = "Setor B" }, ct);
        var outsideRole = await structure.SaveAsync(SstStructure.Roles, null, new() { Parent = otherSite, Name = "Função externa", Sector = "Setor C" }, ct);
        var group = await structure.SaveAsync(SstStructure.Groups, null,
            new() { Parent = site, Name = "Grupo escolhido", Environment = "Ambiente A", Roles = [firstRole] }, ct);
        var otherGroup = await structure.SaveAsync(SstStructure.Groups, null,
            new() { Parent = site, Name = "Outro grupo", Environment = "Ambiente B", Roles = [secondRole] }, ct);
        var outsideGroup = await structure.SaveAsync(SstStructure.Groups, null,
            new() { Parent = otherSite, Name = "Grupo externo", Environment = "Ambiente C", Roles = [outsideRole] }, ct);
        var scopedRisk = new SstPreventionInput { Source = group, Name = "Ruído de teste no recorte", Category = "Físico",
            Probability = 2, Severity = 3, Control = "Controle fictício" };
        var risk = await prevention.SaveAsync(SstPrevention.Risks, null, scopedRisk, ct);
        await prevention.SaveAsync(SstPrevention.Risks, null, scopedRisk with { Source = otherGroup, Name = "Risco do outro GHE" }, ct);
        await prevention.SaveAsync(SstPrevention.Risks, null, scopedRisk with { Source = outsideGroup, Name = "Risco da outra unidade" }, ct);
        var archived = await prevention.SaveAsync(SstPrevention.Risks, null, scopedRisk with { Name = "Risco arquivado" }, ct);
        await prevention.SetActiveAsync(SstPrevention.Risks, archived, 1, false, ct);
        var doctor = await people.SavePersonAsync(null, new("Médica fictícia", "Medicina", "CRM fictício " + tag, "Ocupacional fictício",
            today.AddMonths(6), employer), ct);
        var settings = new SstPcmsoPresentation { GroupColor = "#123456", ExamColor = "#FEDBA0" };
        var input = new SstPcmsoInput(site, group, null, doctor, "Programa fictício " + tag, today, today.AddDays(90), "Representante fictício",
            "Descrição fictícia", "Considerações fictícias", "Detalhado", true, [new("Periódico", "Protocolo fictício", 12)],
            Operation: Guid.NewGuid(), Presentation: settings);

        var picture = TestImage(SkiaSharp.SKColors.Coral);
        await Assert.ThrowsAsync<InvalidData>(() => pcmso.SaveAsync(null, input with { Presentation = settings with { GroupColor = "#123XYZ" } }, ct));
        using (var bad = new MemoryStream(picture[..19]))
            await Assert.ThrowsAsync<InvalidData>(() => pcmso.SaveAsync(null, input, new("capa.png", bad, bad.Length), ct));
        using var upload = new MemoryStream(picture);
        var id = await pcmso.SaveAsync(null, input, new("capa.png", upload, upload.Length), ct);
        Assert.Equal(id, await pcmso.SaveAsync(null, input, ct));
        Assert.Equal("capa.png", (await pcmso.ReadAsync(id, ct)).Draft!.CoverName);
        Assert.DoesNotContain("CoverJpeg", JsonSerializer.Serialize((await pcmso.ReadAsync(id, ct)).Draft));
        var preview = await pcmso.ReviewProgramAsync(id, ct);
        Assert.NotNull(preview.Cover?.Artwork);
        Assert.True(preview.CanPublish);
        Assert.DoesNotContain("\"Cover\"", JsonSerializer.Serialize(preview));
        Assert.Contains(preview.Lines, line => line.Text.Contains(scopedRisk.Name!));
        Assert.DoesNotContain(preview.Lines, line => line.Text.Contains("Risco arquivado") || line.Text.Contains("Risco do outro GHE"));
        var roleProgram = await pcmso.SaveAsync(null, input with { Group = null, Role = firstRole, Operation = Guid.NewGuid() }, ct);
        Assert.Contains((await pcmso.ReviewProgramAsync(roleProgram, ct)).Lines, line => line.Text.Contains(scopedRisk.Name!));
        Assert.DoesNotContain((await pcmso.ReviewProgramAsync(roleProgram, ct)).Lines, line => line.Text.Contains("Risco do outro GHE"));
        var allProgram = await pcmso.SaveAsync(null, input with { Group = null, Operation = Guid.NewGuid() }, ct);
        var entireSite = await pcmso.ReviewProgramAsync(allProgram, ct);
        Assert.Contains(entireSite.Lines, line => line.Text.Contains("Risco do outro GHE"));
        Assert.DoesNotContain(entireSite.Lines, line => line.Text.Contains("Risco da outra unidade"));

        var attempt = new SstPcmsoPublication(preview.Version, Guid.NewGuid(), preview.Fingerprint);
        await prevention.SaveAsync(SstPrevention.Risks, risk, scopedRisk with { Version = 1, Control = "Controle atualizado" }, ct);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => pcmso.PublishAsync(id, attempt, ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => pcmso.PreviewAsync(id, true, ct, preview.Fingerprint));
        var current = await pcmso.ReviewProgramAsync(id, ct);
        var approved = attempt with { Fingerprint = current.Fingerprint };
        var edition = await pcmso.PublishAsync(id, approved, ct);
        Assert.Equal(edition, await pcmso.PublishAsync(id, approved, ct));
        Assert.False((await pcmso.ReviewProgramAsync(id, ct)).CanPublish);
        var pdf = (await pcmso.DownloadAsync(id, edition, ct)).Content;
        var word = (await pcmso.DownloadAsync(id, edition, true, ct)).Content;
        Assert.Contains("0.0706 0.2039 0.3373 rg", Encoding.Latin1.GetString(pdf));
        using (var archive = new ZipArchive(new MemoryStream(word)))
        {
            Assert.NotNull(archive.GetEntry("word/media/capa-1.jpg"));
            using var reader = new StreamReader(archive.GetEntry("word/document.xml")!.Open());
            var document = await reader.ReadToEndAsync(ct);
            Assert.Contains("123456", document);
            Assert.Contains("FEDBA0", document);
            Assert.Contains("Controle atualizado", document);
            Assert.Contains("Considerações fictícias", document);
        }
        await pcmso.SaveAsync(id, input with { Version = 1, Presentation = null, RevisionNote = "Edição JSON" }, ct);
        var edited = (await pcmso.ReadAsync(id, ct)).Draft!;
        Assert.Equal(settings.GroupColor, edited.GroupColor);
        Assert.Equal("capa.png", edited.CoverName);
        await pcmso.SaveAsync(id, input with { Version = edited.Version, Presentation = settings with { RemoveCover = true } }, ct);
        var revised = await pcmso.ReviewProgramAsync(id, ct);
        Assert.Null(revised.Cover);
        Assert.NotEqual(edition, await pcmso.PublishAsync(id, new(revised.Version, Guid.NewGuid(), revised.Fingerprint), ct));
        Assert.Equal(pdf, (await pcmso.DownloadAsync(id, edition, ct)).Content);
        Assert.Equal(word, (await pcmso.DownloadAsync(id, edition, true, ct)).Content);

        var legacy = new SstPcmsoRevision { CompanyId = actor.CompanyId, BranchId = actor.BranchId, ProgramId = roleProgram, DoctorId = doctor,
            SourceVersion = 1, Number = 1, OperationId = Guid.NewGuid(), StartsOn = today, EndsOn = today.AddDays(90),
            Content = PdfReport.Create("Programa anterior", ["Documento antigo de teste"]), Created = DateTimeOffset.UtcNow };
        db.SstPcmsoRevisions.Add(legacy);
        await db.SaveChangesAsync(ct);
        Assert.False((await pcmso.ReadAsync(roleProgram, ct)).Published!.HasWord);
        Assert.Equal(legacy.Content, (await pcmso.DownloadAsync(roleProgram, legacy.Id, ct)).Content);
        await Assert.ThrowsAsync<MissingRecord>(() => pcmso.DownloadAsync(roleProgram, legacy.Id, true, ct));

        var otherBranch = actor.Units.First(unit => unit.CompanyId == actor.CompanyId && unit.BranchId != actor.BranchId);
        var other = For(await SignIn(db, "admin", otherBranch.CompanyId, otherBranch.BranchId));
        await Assert.ThrowsAsync<MissingRecord>(() => other.ReviewProgramAsync(id, ct));
        await Assert.ThrowsAsync<MissingRecord>(() => other.DownloadAsync(id, edition, true, ct));
        await transaction.RollbackAsync(ct);

        SstPcmso For(Access user)
        {
            var log = new AccessService(db, user);
            var hierarchy = new SstStructure(db, user, log, product);
            var relationships = new SstRelationships(db, hierarchy, user, log, store, verifier);
            var exams = new SstExams(db, user, log, hierarchy, relationships, new WorkService(db, user, log, product));
            var notices = new SstExamNotices(db, user, log, new EphemeralDataProtectionProvider(), product);
            return new(db, user, log, hierarchy, relationships, exams, notices, verifier);
        }
    }
}
