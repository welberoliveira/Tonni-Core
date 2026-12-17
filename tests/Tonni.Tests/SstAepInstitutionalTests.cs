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
    public async Task AepUsesItsGroupAndRegistersTheSamePublishedPdfPrivatelyInTheArchive()
    {
        await using var db = Open("sst");
        await using var transaction = await db.Database.BeginTransactionAsync();
        var ct = CancellationToken.None;
        var technician = await SignIn(db, "tecnico");
        var actor = await SignIn(db, "admin", technician.CompanyId, technician.BranchId);
        var product = Products.Find("sst")!;
        var storage = new ArchiveTestStore();
        var verifier = new FileVerification(null, 0, false);
        var (service, library, prevention, structure, audit) = For(actor);
        var stamp = Guid.NewGuid().ToString("N")[..8];
        var employer = await new CompanyService(db, actor, audit).AddClientAsync(new("Empregador AEP fictício " + stamp, null, "Endereço fictício", "", ""), ct);
        var site = await structure.SaveAsync(SstStructure.Establishments, null,
            new() { Parent = employer, Name = "Estabelecimento de teste", Responsible = "Responsável de teste" }, ct);
        var role = await structure.SaveAsync(SstStructure.Roles, null, new() { Parent = site, Name = "Função de teste", Sector = "Setor de teste" }, ct);
        var group = await structure.SaveAsync(SstStructure.Groups, null,
            new() { Parent = site, Name = "GHE da AEP", Environment = "Ambiente da avaliação", Roles = [role] }, ct);
        var outsideGroup = await structure.SaveAsync(SstStructure.Groups, null,
            new() { Parent = site, Name = "GHE externo", Environment = "Outro ambiente", Roles = [role] }, ct);
        var people = new SstRelationships(db, structure, actor, audit, storage, verifier);
        var professional = await people.SavePersonAsync(null, new("Responsável fictício", "Engenharia", "CREA fictício " + stamp, "Ergonomia",
            SstTrainings.Today.AddMonths(1), employer), ct);
        var inventory = new SstPreventionInput { Source = group, Name = "Postura sustentada de teste",
            Category = "Ergonômico", Probability = 2, Severity = 2, Exposure = "Exposição fictícia", Control = "Controle inicial fictício" };
        var risk = await prevention.SaveAsync(SstPrevention.Risks, null, inventory, ct);
        await prevention.SaveAsync(SstPrevention.Risks, null, inventory with { Source = outsideGroup, Name = "Fator do outro grupo" }, ct);
        await prevention.SaveAsync(SstPrevention.Risks, null, inventory with { Category = "Físico", Name = "Risco físico do grupo" }, ct);
        var expired = await prevention.SaveAsync(SstPrevention.Risks, null, inventory with { Name = "Risco arquivado do grupo" }, ct);
        await prevention.SetActiveAsync(SstPrevention.Risks, expired, 1, false, ct);
        var input = new SstErgonomicInput { Operation = Guid.NewGuid(), Title = "Avaliação institucional de teste " + stamp, Kind = SstErgonomics.Aep,
            Day = SstTrainings.Today, Group = group, Professional = professional, Method = "Observação da atividade fictícia",
            Participation = "Consulta aos participantes fictícios", Conclusion = "Conclusão fictícia",
            Presentation = new() { EnvironmentColor = "#123456" },
            Findings = [new(Hazard: "Fator de teste", Category: "Ergonômico", Exposure: "Atividade fictícia")] };

        var picture = TestImage(SkiaSharp.SKColors.Orange);
        using (var incomplete = new MemoryStream(picture[..19]))
            await Assert.ThrowsAsync<InvalidData>(() => service.SaveAsync(null, input, new("capa.png", incomplete, incomplete.Length), ct));
        await Assert.ThrowsAsync<InvalidData>(() => service.SaveAsync(null, input with { Kind = SstErgonomics.Aet }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => service.SaveAsync(null, input with { Presentation = new() { EnvironmentColor = "#123XYZ" } }, ct));
        using var image = new MemoryStream(picture);
        var id = await service.SaveAsync(null, input, new("capa.png", image, image.Length), ct);
        Assert.Equal(id, await service.SaveAsync(null, input, ct));
        var before = await service.PreviewAsync(id, ct);
        Assert.NotNull(before.Cover?.Artwork);
        Assert.Equal("capa.png", before.Report.Layout!.CoverName);
        Assert.Contains(before.Report.StyledLines(), row => row.Text.StartsWith("Grupo e ambiente:") && row.Background?.Hex == "123456");
        Assert.Contains(before.Report.Lines, line => line.Contains("Postura sustentada de teste"));
        Assert.DoesNotContain(before.Report.Lines, line => line.Contains("Fator do outro grupo") || line.Contains("Risco físico do grupo") || line.Contains("Risco arquivado"));
        await Assert.ThrowsAsync<MissingRecord>(() => service.RegisterArchiveAsync(id, 1, ct));
        await prevention.SaveAsync(SstPrevention.Risks, risk, inventory with { Version = 1, Control = "Controle revisado fictício" }, ct);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => service.ExportAsync(id, null, false, ct, before.Fingerprint));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => service.PublishAsync(id, new(Guid.NewGuid(), before.Version, before.Fingerprint, true), ct));
        var preview = await service.PreviewAsync(id, ct);
        var confirmation = new SstErgonomicPublication(Guid.NewGuid(), preview.Version, preview.Fingerprint, true);
        var edition = await service.PublishAsync(id, confirmation, ct);
        Assert.Equal(edition, await service.PublishAsync(id, confirmation, ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => service.PublishAsync(id, confirmation with { Fingerprint = before.Fingerprint }, ct));

        var pdf = await service.ExportAsync(id, 1, false, ct);
        var word = await service.ExportAsync(id, 1, true, ct);
        Assert.Contains("/Subtype /Image", Encoding.Latin1.GetString(pdf.Content));
        using (var package = new ZipArchive(new MemoryStream(word.Content)))
        {
            Assert.NotNull(package.GetEntry("word/media/capa-1.jpg"));
            using var xml = new StreamReader(package.GetEntry("word/document.xml")!.Open());
            var document = await xml.ReadToEndAsync(ct);
            Assert.Contains("123456", document);
            Assert.Contains("Controle revisado fictício", document);
        }
        var destination = await service.RegisterArchiveAsync(id, 1, ct);
        Assert.Equal(destination, await service.RegisterArchiveAsync(id, 1, ct));
        Assert.Equal(destination, Assert.Single((await service.DetailAsync(id, ct)).Revisions).ArchiveId);
        var archived = await library.DetailAsync(destination, ct);
        Assert.Equal(id, archived.ErgonomicAssessment);
        Assert.False(archived.CanEdit);
        Assert.Equal(pdf.Content, (await library.FileAsync(destination, 1, false, ct)).Bytes);
        await Assert.ThrowsAsync<InvalidData>(() => library.SaveAsync(destination, archived.Record.Input(Guid.NewGuid()), null, ct));

        var original = await service.DetailAsync(id, ct);
        await service.SaveAsync(id, original.Input with { Operation = Guid.NewGuid(), Presentation = null }, ct);
        var preserved = await service.DetailAsync(id, ct);
        Assert.Equal("capa.png", preserved.CoverName);
        Assert.Equal("#123456", preserved.Input.Presentation!.EnvironmentColor);
        await service.SaveAsync(id, preserved.Input with { Operation = Guid.NewGuid(), Presentation = new() { RemoveCover = true, EnvironmentColor = "#F0E0D0" } }, ct);
        Assert.Null((await service.PreviewAsync(id, ct)).Cover);
        Assert.Equal(pdf.Content, (await service.ExportAsync(id, 1, false, ct)).Content);
        Assert.Equal(word.Content, (await service.ExportAsync(id, 1, true, ct)).Content);

        var membership = await db.Memberships.SingleAsync(row => row.AccountId == technician.User.Id && row.CompanyId == actor.CompanyId
            && row.BranchId == actor.BranchId, ct);
        membership.Permissions = [Permission.Operations, Permission.Reports];
        await db.SaveChangesAsync(ct);
        var (other, privateLibrary, _, _, _) = For(await SignIn(db, "tecnico", actor.CompanyId, actor.BranchId));
        await Assert.ThrowsAsync<AccessDenied>(() => other.RegisterArchiveAsync(id, 1, ct));
        await Assert.ThrowsAsync<MissingRecord>(() => privateLibrary.FileAsync(destination, 1, false, ct));
        Assert.Empty((await privateLibrary.ListAsync(new(Search: archived.Record.Code), 1, ct)).Rows);
        var outside = actor.Units.First(row => row.CompanyId == actor.CompanyId && row.BranchId != actor.BranchId);
        var (outsideService, outsideLibrary, _, _, _) = For(await SignIn(db, "admin", outside.CompanyId, outside.BranchId));
        await Assert.ThrowsAsync<MissingRecord>(() => outsideService.RegisterArchiveAsync(id, 1, ct));
        await Assert.ThrowsAsync<MissingRecord>(() => outsideLibrary.DetailAsync(destination, ct));
        await transaction.RollbackAsync(ct);

        (SstErgonomics Service, SstArchive Archive, SstPrevention Prevention, SstStructure Structure, AccessService Audit) For(Access user)
        {
            var log = new AccessService(db, user);
            var hierarchy = new SstStructure(db, user, log, product);
            var archive = new SstArchive(db, user, log, hierarchy, storage, verifier);
            var prevention = new SstPrevention(db, user, log, product, storage, verifier);
            return (new(db, user, log, product, prevention, new(db, user, log, product), archive, verifier), archive, prevention, hierarchy, log);
        }
    }
}
