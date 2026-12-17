using System.Data;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Infrastructure;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task SstProjectKeepsPrivatePhotosAndAcceptedCommercialTermsAcrossRevisions()
    {
        var product = Products.Find("sst")!;
        await using var db = Open(product.Slug);
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var admin = await SignIn(db, "admin");
        var audit = new AccessService(db, admin);
        var structure = new SstStructure(db, admin, audit, product);
        var store = new ArchiveTestStore();
        var verifier = new FileVerification(null, 0, false);
        var service = new SstRelationships(db, structure, admin, audit, store, verifier);
        var today = SstTrainings.Today;
        var label = "Projeto comercial fictício " + Guid.NewGuid().ToString("N")[..10];
        var employer = await new CompanyService(db, admin, audit).AddClientAsync(new(label, null, "Endereço fictício", "", ""), ct);
        var input = new SstProjectInput(employer, null, null, label, "Inspeções de teste", "Pessoa fictícia", today,
            today.AddDays(60), 500m, Operation: Guid.NewGuid());
        var picture = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+/Xv0AAAAASUVORK5CYII=");
        var document = PdfReport.Create("Contrato fictício", [label]);
        Upload Photo() => new("local.png", new MemoryStream(picture), picture.Length);
        Upload Pdf() => new("contrato.pdf", new MemoryStream(document), document.Length);

        var failingStore = new FailSecondProjectUpload();
        var failing = new SstRelationships(db, structure, admin, audit, failingStore, verifier);
        await Assert.ThrowsAsync<IOException>(() => failing.SaveProjectAsync(null, input, Pdf(), ct, Photo()));
        Assert.Empty(failingStore.Files);
        Assert.False(await db.SstProjects.AnyAsync(row => row.OperationId == input.Operation, ct));
        await Assert.ThrowsAsync<InvalidData>(() => service.SaveProjectAsync(null, input, null, ct, Pdf()));
        var id = await service.SaveProjectAsync(null, input, Pdf(), ct, Photo());
        Assert.Equal(id, await service.SaveProjectAsync(null, input, Pdf(), ct, Photo()));
        var original = await service.ProjectAsync(id, ct);
        var image = Assert.Single(original.Files, file => file.Photo);
        var legacyDownload = Assert.Single(original.Files, file => !file.Photo);
        Assert.Equal(image.Id, original.Record.PhotoId);
        Assert.Equal(2, store.Files.Count);
        var preview = await service.ProjectFileAsync(id, image.Id, ct, photoOnly: true);
        Assert.Equal("image/png", preview.MediaType);
        Assert.Equal(picture, preview.Bytes);
        Assert.Equal("application/pdf", (await service.ProjectFileAsync(id, legacyDownload.Id, ct)).MediaType);
        await Assert.ThrowsAsync<MissingRecord>(() => service.ProjectFileAsync(id, legacyDownload.Id, ct, photoOnly: true));

        var sent = new SstNegotiationInput(Guid.NewGuid(), 1, SstRelationships.NegotiationSent, "E-mail", "Envio fictício",
            today.AddDays(2));
        var sentId = await service.RecordNegotiationAsync(id, sent, ct);
        Assert.Equal(sentId, await service.RecordNegotiationAsync(id, sent, ct));
        var pipeline = await service.ProjectsAsync(label, employer, null, 1, ct, 10, true, SstRelationships.NegotiationSent);
        var awaiting = Assert.Single(pipeline.Rows);
        Assert.Equal((id, image.Id, sent.FollowUpOn), (awaiting.Id, awaiting.PhotoId, awaiting.FollowUpOn));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => service.RecordNegotiationAsync(id, sent with { Operation = Guid.NewGuid() }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => service.ChangeProjectAsync(id, new(2, SstRelationships.Current, null), ct));

        var accepted = new SstNegotiationInput(Guid.NewGuid(), 2, SstRelationships.NegotiationAccepted, "Reunião", "Aceite fictício", null);
        await Assert.ThrowsAsync<InvalidData>(() => service.RecordNegotiationAsync(id, accepted with { FollowUpOn = today.AddDays(1) }, ct));
        await service.RecordNegotiationAsync(id, accepted, ct);
        await Assert.ThrowsAsync<InvalidData>(() => service.SaveProjectAsync(id, input with { Version = 3, MonthlyFee = 550m }, null, ct));
        await service.RecordNegotiationAsync(id,
            new(Guid.NewGuid(), 3, SstRelationships.NegotiationPreparing, "Registro interno", "Nova vigência solicitada", null), ct);
        await service.SaveProjectAsync(id, input with { Version = 4, MonthlyFee = 550m, Operation = Guid.NewGuid() }, null, ct, Photo());
        await service.RecordNegotiationAsync(id, accepted with { Operation = Guid.NewGuid(), Version = 5 }, ct);
        await service.ChangeProjectAsync(id, new(6, SstRelationships.Current, null), ct);
        var active = await service.ProjectAsync(id, ct);
        Assert.Equal(SstRelationships.Current, active.Record.Status);
        Assert.Equal(550m, active.Record.MonthlyFee);
        Assert.NotEqual(image.Id, active.Record.PhotoId);
        Assert.Equal(3, active.Files.Count);
        Assert.Equal(new decimal?[] { 550m, 500m }, active.Negotiations.Where(entry => entry.AcceptedTerms is not null).Select(entry => entry.AcceptedTerms!.MonthlyFee));
        Assert.All(active.Negotiations, entry => Assert.Equal(admin.User.Name, entry.Author));

        var production = new SstProjectProduction(db, admin, audit, new(db, admin, audit, structure, store, verifier));
        var period = SstProjectProduction.PeriodStart(today);
        var competence = new SstProjectProductionInput(Guid.NewGuid(), active.Record.Version, period);
        var verified = await production.PreviewAsync(id, competence, ct);
        await production.RecordAsync(id, new(competence, verified.Fingerprint), ct);
        var charge = await production.IssueAsync(id, period, new(Guid.NewGuid(), today.AddDays(10), 550m), ct);
        var receivables = new WorkshopReceivables(db, admin, audit, product);
        var title = await receivables.GetAsync(charge, ct);
        Assert.Equal(id, title.Header.SstMonth!.Project);
        Assert.Equal(550m, title.Header.Amount);

        var unit = admin.Units.First(row => row.CompanyId == admin.CompanyId && row.BranchId != admin.BranchId && row.Active);
        var sibling = await SignIn(db, "admin", unit.CompanyId, unit.BranchId);
        var siblingAudit = new AccessService(db, sibling);
        var siblingService = new SstRelationships(db, new(db, sibling, siblingAudit, product), sibling, siblingAudit, store, verifier);
        await Assert.ThrowsAsync<MissingRecord>(() => siblingService.ProjectFileAsync(id, image.Id, ct));
        await Assert.ThrowsAsync<MissingRecord>(() => siblingService.RecordNegotiationAsync(id, accepted with { Operation = Guid.NewGuid() }, ct));

        var membership = await db.Memberships.SingleAsync(row => row.BranchId == admin.BranchId && row.AccountId == admin.User.Id, ct);
        membership.Permissions = membership.Permissions.Where(permission => permission is not (Permission.Finance or Permission.Reports)).ToArray();
        await db.SaveChangesAsync(ct);
        var limited = await SignIn(db, "admin", admin.CompanyId, admin.BranchId);
        var limitedAudit = new AccessService(db, limited);
        var limitedService = new SstRelationships(db, new(db, limited, limitedAudit, product), limited, limitedAudit, store, verifier);
        var restricted = await limitedService.ProjectAsync(id, ct);
        Assert.Null(restricted.Record.PhotoId);
        Assert.Null(restricted.Record.MonthlyFee);
        Assert.Empty(restricted.Files);
        Assert.Empty(restricted.Negotiations);
        await Assert.ThrowsAsync<AccessDenied>(() => limitedService.ProjectFileAsync(id, image.Id, ct));
        await Assert.ThrowsAsync<AccessDenied>(() => limitedService.ProjectsAsync(label, null, null, 1, ct, negotiations: true));
        await tx.RollbackAsync(ct);
    }

    private sealed class FailSecondProjectUpload : IObjectStore
    {
        private readonly ArchiveTestStore store = new();
        public Dictionary<string, byte[]> Files => store.Files;

        public Task PutAsync(string key, byte[] content, string mediaType, CancellationToken ct) => Files.Count == 1
            ? Task.FromException(new IOException("Falha fictícia no segundo envio")) : store.PutAsync(key, content, mediaType, ct);
        public Task<byte[]?> GetAsync(string key, CancellationToken ct) => store.GetAsync(key, ct);
        public Task DeleteAsync(string key, CancellationToken ct) => store.DeleteAsync(key, ct);
    }
}
