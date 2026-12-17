using System.IO.Compression;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Infrastructure;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task PgrUsesScopedPresentationAndPreservesBothFilesOfEachEdition()
    {
        await using var db = Open("sst");
        await using var transaction = await db.Database.BeginTransactionAsync();
        var ct = CancellationToken.None;
        var actor = await SignIn(db, "admin");
        var product = Products.Find("sst")!;
        var audit = new AccessService(db, actor);
        var structure = new SstStructure(db, actor, audit, product);
        var store = new ArchiveTestStore();
        var verifier = new FileVerification(null, 0, false);
        var service = new SstPrevention(db, actor, audit, product, store, verifier);
        var relationships = new SstRelationships(db, structure, actor, audit, store, verifier);
        var templates = new DocumentTemplates(db, actor, audit, product);
        var today = SstTrainings.Today;
        var stamp = Guid.NewGuid().ToString("N")[..8];
        var employerName = "Empregador fictício PGR " + stamp;
        var company = new CompanyService(db, actor, audit);
        var employer = await company.AddClientAsync(new(employerName, null, "Endereço fictício", "", ""), ct);
        var anotherEmployer = await company.AddClientAsync(new("Outro empregador " + stamp, null, "Endereço fictício", "", ""), ct);
        var site = await structure.SaveAsync(SstStructure.Establishments, null,
            new() { Parent = employer, Name = "Unidade fictícia", Responsible = "Responsável fictício" }, ct);
        var job = await structure.SaveAsync(SstStructure.Roles, null, new() { Parent = site, Name = "Função fictícia", Sector = "Setor de teste" }, ct);
        var worker = await structure.SaveAsync(SstStructure.Workers, null, new() { Parent = site, Role = job, Code = stamp,
            Name = "Trabalhador fictício PGR", Employment = "Próprio" }, ct);
        var group = await structure.SaveAsync(SstStructure.Groups, null, new() { Parent = site, Name = "GHE fictício PGR",
            Environment = "Ambiente fictício PGR", Roles = [job], Workers = [worker] }, ct);
        var accounted = await service.SaveAsync(SstPrevention.Risks, null, new() { Source = group, Name = "Risco com medida",
            Category = "Físico", Probability = 3, Severity = 2, Control = "Verificação fictícia" }, ct);
        var unaccounted = await service.SaveAsync(SstPrevention.Risks, null, new() { Source = group, Name = "Risco sem medida",
            Category = "Ergonômico" }, ct);
        await service.SaveAsync(SstPrevention.Actions, null, new() { Source = accounted, Name = "Ação de teste",
            Deadline = today.AddDays(15), Assignee = actor.User.Id, Control = "Controle fictício" }, ct);
        await service.SaveAsync(SstPrevention.Actions, null, new() { Source = unaccounted, Name = "Ação de teste sem medida",
            Deadline = today.AddDays(15), Assignee = actor.User.Id }, ct);
        var engineer = new SstProfessionalInput("Engenheira fictícia PGR", "Engenharia", "CREA fictício " + stamp, "Teste",
            today.AddDays(30), employer, Operation: Guid.NewGuid());
        var professional = await relationships.SavePersonAsync(null, engineer, ct);
        var anotherProfessional = await relationships.SavePersonAsync(null, engineer with
        {
            Employer = anotherEmployer, Credential = "Outro CREA " + stamp, Operation = Guid.NewGuid()
        }, ct);
        var published = new DocumentInput("Modelo de PGR " + stamp, "Relatório", "Programa de {{cliente}}",
            "Documento {{protocolo}}", null);
        var template = await templates.SaveAsync(null, published, true, ct);
        var version = (await templates.GetAsync(template, 1, ct)).Revision!;
        var appearance = await db.CompanyAppearances.SingleOrDefaultAsync(row => row.CompanyId == actor.CompanyId, ct);
        if (appearance is null)
        {
            appearance = new() { CompanyId = actor.CompanyId };
            db.CompanyAppearances.Add(appearance);
        }
        appearance.Logo = TestImage(SkiaSharp.SKColors.Navy);
        await db.SaveChangesAsync(ct);

        var input = new SstPreventionInput { Source = group, Operation = Guid.NewGuid(), Responsible = "Equipe fictícia",
            Deadline = today.AddYears(1), IncludeActions = true, Program = new() { Professional = professional,
                Template = version.Id, ReferenceDay = today, LegalRepresentative = "Representante fictício",
                IncludeWorkerCount = true, WarnUncoveredRisks = true, PsychosocialExternal = true, IncludeCompanyLogo = true,
                EnvironmentColor = "#123456", ActionColor = "#F5E8D3" } };
        Assert.Contains(await service.ProgramTemplatesAsync(null, ct), item => item.Id == version.Id);
        Assert.Contains(await service.ProgramProfessionalsAsync(null, ct), item => item.Id == professional);
        await Assert.ThrowsAsync<InvalidData>(() => service.SaveAsync(SstPrevention.Programs, null,
            input with { Program = input.Program with { ActionColor = "#zzzzzz" } }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => service.SaveAsync(SstPrevention.Programs, null,
            input with { Program = input.Program with { Professional = anotherProfessional } }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => service.SaveAsync(SstPrevention.Programs, null,
            input with { Program = input.Program with { Template = Guid.NewGuid() } }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => service.SaveAsync(SstPrevention.Programs, null,
            input with { Program = input.Program with { ReferenceDay = today.AddYears(2) } }, ct));
        var image = TestImage(SkiaSharp.SKColors.Orange);
        using (var incomplete = new MemoryStream(image[..19]))
            await Assert.ThrowsAsync<InvalidData>(() => service.SaveAsync(SstPrevention.Programs, null, input,
                new("capa.png", incomplete, incomplete.Length), ct));
        using var artwork = new MemoryStream(image);
        var id = await service.SaveAsync(SstPrevention.Programs, null, input, new("capa.png", artwork, artwork.Length), ct);
        Assert.Equal(id, await service.SaveAsync(SstPrevention.Programs, null, input, ct));
        var source = await service.PreviewAsync(id, ct);
        Assert.Equal("capa.png", source.Program.CoverName);
        Assert.NotNull(source.Cover?.Logo);
        Assert.NotNull(source.Cover?.Artwork);
        Assert.Equal(1, source.Document!.WorkerCount);
        Assert.Equal(employerName, source.Program.Employer);
        Assert.Equal("Programa de " + employerName, source.Document.Heading);
        Assert.Equal((await service.ReadAsync(SstPrevention.Risks, unaccounted, ct)).Code,
            Assert.Single(source.Document.RisksWithoutAction!).Code);
        Assert.Contains("Riscos sem medida no plano de ação: 1", Encoding.Latin1.GetString(SstPrevention.PreviewPdf(source).Content));
        Assert.Equal(WordReport.MediaType, SstPrevention.PreviewWord(source).MediaType);

        var oldEdition = new SstProgramRevision { CompanyId = actor.CompanyId, BranchId = actor.BranchId, ProgramId = id,
            Content = PdfReport.Create("Revisão antiga", ["Dados de teste"]), SourceVersion = 1, Number = 1,
            OperationId = Guid.NewGuid(), SourceHash = source.Fingerprint, Author = actor.User.Name, Created = DateTimeOffset.UtcNow };
        db.SstProgramRevisions.Add(oldEdition);
        await db.SaveChangesAsync(ct);
        Assert.False(Assert.Single(await service.RevisionsAsync(id, ct)).HasWord);
        await Assert.ThrowsAsync<MissingRecord>(() => service.IssuedFileAsync(id, oldEdition.Id, true, ct));
        Assert.Equal(oldEdition.Content, (await service.IssuedPdfAsync(id, oldEdition.Id, ct)).Content);
        var withWord = await service.IssueAsync(id, Guid.NewGuid(), source.Fingerprint, ct);
        Assert.NotEqual(oldEdition.Id, withWord);

        appearance.Logo = TestImage(SkiaSharp.SKColors.Teal);
        await db.SaveChangesAsync(ct);
        var operation = Guid.NewGuid();
        await Assert.ThrowsAsync<ConcurrentEdit>(() => service.IssueAsync(id, operation, source.Fingerprint, ct));
        var preview = await service.PreviewAsync(id, ct);
        var edition = await service.IssueAsync(id, operation, preview.Fingerprint, ct);
        Assert.Equal(edition, await service.IssueAsync(id, operation, preview.Fingerprint, ct));
        Assert.Equal(edition, await service.IssueAsync(id, Guid.NewGuid(), preview.Fingerprint, ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => service.IssueAsync(id, operation, source.Fingerprint, ct));
        Assert.Equal(new[] { true, true, false }, (await service.RevisionsAsync(id, ct)).Select(row => row.HasWord));
        var pdf = await service.IssuedPdfAsync(id, edition, ct);
        Assert.Contains("/Subtype /Image", Encoding.Latin1.GetString(pdf.Content));
        Assert.Contains("0.0706 0.2039 0.3373 rg", Encoding.Latin1.GetString(pdf.Content));
        var word = await service.IssuedFileAsync(id, edition, true, ct);
        using (var archive = new ZipArchive(new MemoryStream(word.Content)))
        {
            Assert.NotNull(archive.GetEntry("word/media/capa-1.jpg"));
            Assert.NotNull(archive.GetEntry("word/media/capa-2.jpg"));
            using var reader = new StreamReader(archive.GetEntry("word/document.xml")!.Open());
            var xml = await reader.ReadToEndAsync(ct);
            Assert.Contains("123456", xml);
            Assert.Contains("F5E8D3", xml);
            Assert.Contains(employerName, xml);
        }

        var detail = await service.ReadAsync(SstPrevention.Programs, id, ct);
        await service.SaveAsync(SstPrevention.Programs, id, detail.Form with { Program = null, Notes = "Edição JSON sem opções" }, ct);
        var updated = await service.ReadAsync(SstPrevention.Programs, id, ct);
        Assert.Equal(detail.Form.Program, updated.Form.Program);
        Assert.Equal("capa.png", updated.CoverName);
        await service.SaveAsync(SstPrevention.Programs, id, updated.Form with
        {
            Program = updated.Form.Program! with { RemoveCover = true, IncludeCompanyLogo = false },
            IncludeActions = false
        }, ct);
        var revised = await service.PreviewAsync(id, ct);
        Assert.Empty(revised.Actions);
        Assert.Single(revised.Document!.RisksWithoutAction!);
        Assert.Null(revised.Cover);
        Assert.Equal(pdf.Content, (await service.IssuedPdfAsync(id, edition, ct)).Content);
        Assert.Equal(word.Content, (await service.IssuedFileAsync(id, edition, true, ct)).Content);

        var unit = actor.Units.First(item => item.CompanyId == actor.CompanyId && item.BranchId != actor.BranchId);
        var outside = await SignIn(db, "admin", unit.CompanyId, unit.BranchId);
        var other = new SstPrevention(db, outside, new(db, outside), product, store, verifier);
        await Assert.ThrowsAsync<MissingRecord>(() => other.PreviewAsync(id, ct));
        await Assert.ThrowsAsync<MissingRecord>(() => other.IssuedFileAsync(id, edition, true, ct));
        await transaction.RollbackAsync(ct);
    }
}
