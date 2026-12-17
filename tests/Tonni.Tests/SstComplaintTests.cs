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
    public async Task ComplaintProtectsAnonymousIntakeAndSeparatesPrivateInvestigationFromPublicFollowUp()
    {
        var product = Products.Find("sst")!;
        await using var db = Open(product.Slug);
        await using var transaction = await db.Database.BeginTransactionAsync();
        var ct = CancellationToken.None;
        var candidate = await SignIn(db, "admin");
        var primary = candidate.Units.First(unit => unit.Active && unit.Administrator && unit.IsHeadquarters
            && candidate.Units.Any(other => other.Active && other.Administrator && other.CompanyId == unit.CompanyId && other.BranchId != unit.BranchId));
        var admin = await SignIn(db, "admin", primary.CompanyId, primary.BranchId);
        var membership = await db.Memberships.SingleAsync(row => row.CompanyId == admin.CompanyId && row.BranchId == admin.BranchId
            && row.AccountId == admin.User.Id, ct);
        membership.Permissions = [.. membership.Permissions.Append(Permission.Clinical).Distinct()];
        await db.SaveChangesAsync(ct);
        admin = await SignIn(db, "admin", admin.CompanyId, admin.BranchId);
        var protection = new EphemeralDataProtectionProvider();
        SstComplaints For(Access actor) => new(db, actor, new(db, actor), product, protection, TimeProvider.System, new(null, 0, false));
        var service = For(admin);
        var setup = (await service.ConfigurationAsync(ct)).Config;
        var stamp = Guid.NewGuid().ToString("N")[..8];
        await Assert.ThrowsAsync<AccessDenied>(() => service.ListAsync(new(), 1, ct));
        await Assert.ThrowsAsync<InvalidData>(() => service.ConfigureAsync(setup with { Name = "Canal fictício " + stamp,
            PublicIntake = true, Reviewers = [] }, ct));
        var config = setup with { Name = "Canal fictício " + stamp, PublicIntake = true, Reviewers = [admin.User.Id] };
        var channel = await service.ConfigureAsync(config, ct);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => service.ConfigureAsync(config, ct));
        var publicFlow = For(new Access());
        Assert.True((await publicFlow.PublicChannelAsync(channel, ct)).Open);
        var ticket = publicFlow.NewPublicTicket(channel);
        var privateText = "Relato de teste com conteúdo reservado " + stamp;
        await Assert.ThrowsAsync<InvalidData>(() => publicFlow.ReceivePublicAsync(channel, ticket, "Risco psicossocial", privateText, false, null, ct));
        var pdf = PdfReport.Create("Evidência fictícia", [privateText]);
        static Upload File(byte[] bytes) => new("identidade-a-ocultar.pdf", new MemoryStream(bytes), bytes.Length);
        await Assert.ThrowsAsync<InvalidData>(() => publicFlow.ReceivePublicAsync(channel, ticket, "Risco psicossocial", privateText, true, File([0, 1]), ct));
        var receipt = await publicFlow.ReceivePublicAsync(channel, ticket, "Risco psicossocial", privateText, true, File(pdf), ct);
        Assert.Equal(receipt, await publicFlow.ReceivePublicAsync(channel, ticket, "Outra situação", "Reenvio sem duplicidade", true, null, ct));
        var listed = await service.ListAsync(new(receipt.Code, "Risco psicossocial", SstComplaints.Received), 1, ct);
        var id = Assert.Single(listed.Rows).Id;
        Assert.Equal(1, Assert.Single(listed.Counts).Count);
        var stored = await db.SstComplaints.AsNoTracking().SingleAsync(row => row.Id == id, ct);
        Assert.Equal(RecordCode.Format(stored.Number, "DN"), receipt.Code);
        Assert.DoesNotContain(privateText, stored.ProtectedStatement);
        Assert.NotEqual(receipt.Key, stored.TrackingHash);
        var doc = await service.DetailAsync(id, ct);
        Assert.Equal(privateText, doc.Statement);
        Assert.Null((await db.SstComplaintEvents.AsNoTracking().SingleAsync(row => row.ComplaintId == id, ct)).ActorId);
        var attachmentId = Assert.Single(doc.Files).Id;
        var storedFile = await db.SstComplaintEvidence.AsNoTracking().SingleAsync(row => row.Id == attachmentId, ct);
        Assert.NotEqual(pdf, storedFile.ProtectedContent);
        var attachment = await service.EvidenceAsync(id, attachmentId, ct);
        Assert.Equal(pdf, attachment.Content);
        Assert.DoesNotContain("identidade", attachment.Name);
        await Assert.ThrowsAsync<InvalidData>(() => publicFlow.FollowPublicAsync(channel, receipt.Code, ct));
        Assert.Empty((await publicFlow.FollowPublicAsync(channel, receipt.Key, ct)).Messages);

        var edit = new SstComplaintInput(Guid.NewGuid(), doc.Version, "Outra situação", "Texto que não deve alterar o original", null, true);
        await service.SaveAsync(id, edit, null, ct);
        await service.SaveAsync(id, edit, null, ct);
        doc = await service.DetailAsync(id, ct);
        Assert.Equal(privateText, doc.Statement);
        Assert.Equal("Outra situação", doc.Summary.Category);
        SstComplaintAction Action(SstComplaintDetail row, string? note = null) => new(Guid.NewGuid(), row.Version, note, true);
        await service.ActAsync(id, SstComplaints.Start, Action(doc), null, ct);
        doc = await service.DetailAsync(id, ct);
        var confidential = "Anotação interna de teste " + stamp;
        var publicText = "Informação compartilhada de demonstração";
        await service.ActAsync(id, SstComplaints.Note, Action(doc, confidential), null, ct);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => service.ActAsync(id, SstComplaints.Close, Action(doc, "Revisão desatualizada"), null, ct));
        await service.ActAsync(id, SstComplaints.Reply, Action(await service.DetailAsync(id, ct), publicText), null, ct);
        var tracked = await publicFlow.FollowPublicAsync(channel, receipt.Key, ct);
        Assert.Equal(SstComplaints.Reviewing, tracked.Status);
        var shared = Assert.Single(tracked.Messages);
        Assert.Equal("Equipe de análise", shared.Author);
        Assert.Equal(publicText, shared.Text);
        Assert.DoesNotContain(confidential, System.Text.Json.JsonSerializer.Serialize(tracked));
        var extra = new SstComplaintAction(Guid.NewGuid(), tracked.Version, "Complemento anônimo fictício", true);
        await publicFlow.SupplementPublicAsync(channel, receipt.Key, extra, ct);
        await publicFlow.SupplementPublicAsync(channel, receipt.Key, extra, ct);
        Assert.Equal(2, (await publicFlow.FollowPublicAsync(channel, receipt.Key, ct)).Messages.Length);
        await service.ActAsync(id, SstComplaints.Close, Action(await service.DetailAsync(id, ct), "Conclusão reservada"), null, ct);
        var finished = await publicFlow.FollowPublicAsync(channel, receipt.Key, ct);
        Assert.Equal(SstComplaints.Closed, finished.Status);
        Assert.DoesNotContain("Conclusão reservada", System.Text.Json.JsonSerializer.Serialize(finished));
        await Assert.ThrowsAsync<InvalidData>(() => publicFlow.SupplementPublicAsync(channel, receipt.Key,
            extra with { Operation = Guid.NewGuid(), Version = finished.Version }, ct));
        var current = (await service.ConfigurationAsync(ct)).Config;
        await service.ConfigureAsync(current with { PublicIntake = false }, ct);
        await Assert.ThrowsAsync<InvalidData>(() => publicFlow.ReceivePublicAsync(channel, publicFlow.NewPublicTicket(channel),
            "Risco psicossocial", privateText, true, null, ct));
        Assert.Equal(SstComplaints.Closed, (await publicFlow.FollowPublicAsync(channel, receipt.Key, ct)).Status);

        var otherUnit = admin.Units.First(row => row.CompanyId == admin.CompanyId && row.BranchId != admin.BranchId);
        var other = await SignIn(db, "admin", otherUnit.CompanyId, otherUnit.BranchId);
        var otherService = For(other);
        var otherConfig = (await otherService.ConfigurationAsync(ct)).Config;
        var otherChannel = await otherService.ConfigureAsync(otherConfig with { Name = "Outro canal fictício " + stamp, PublicIntake = false }, ct);
        await Assert.ThrowsAsync<AccessDenied>(() => otherService.EvidenceAsync(id, attachmentId, ct));
        await Assert.ThrowsAsync<InvalidData>(() => publicFlow.FollowPublicAsync(otherChannel, receipt.Key, ct));
        await SignIn(db, "admin", admin.CompanyId, admin.BranchId);
        await service.ActAsync(id, SstComplaints.Reopen, Action(await service.DetailAsync(id, ct), "Retomada da apuração fictícia"), null, ct);
        var internalInput = new SstComplaintInput(Guid.NewGuid(), 0, "Assédio", "Registro interno fictício", null, true);
        Assert.False((await service.PreviewAsync(null, internalInput, ct)).Confirmed);
        var internalId = await service.SaveAsync(null, internalInput, null, ct);
        var internalDetail = await service.DetailAsync(internalId, ct);
        Assert.False(internalDetail.HasPublicTracking);
        var settings = (await service.ConfigurationAsync(ct)).Config;
        await service.ConfigureAsync(settings with { Reviewers = [], PublicIntake = false }, ct);
        await Assert.ThrowsAsync<AccessDenied>(() => service.DetailAsync(id, ct));
        await Assert.ThrowsAsync<AccessDenied>(() => service.EvidenceAsync(id, attachmentId, ct));
        Assert.DoesNotContain(stamp, string.Join("\n", await db.Set<Audit>().AsNoTracking().Where(row => row.EntityId == id)
            .Select(row => row.Detail).ToArrayAsync(ct)));
        await transaction.RollbackAsync(ct);
    }
}
