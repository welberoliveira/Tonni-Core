using System.Data;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task WorkerPpeTermRequiresConsentAndDoesNotCreateADeliveryOrShareItsScope()
    {
        var product = Products.Find("sst")!;
        await using var db = Open(product.Slug);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var admin = await SignIn(db, "admin");
        var protection = new EphemeralDataProtectionProvider();
        var audit = new AccessService(db, admin);
        var structure = new SstStructure(db, admin, audit, product);
        var contacts = new SstExamNotices(db, admin, audit, protection, product);
        var office = For(admin);
        var publicSigning = For(new());
        var stamp = Guid.NewGuid().ToString("N")[..8];
        var employer = await new CompanyService(db, admin, audit).AddClientAsync(new("Empregador do termo " + stamp, null, "Rua fictícia", "", ""), ct);
        var site = await structure.SaveAsync(SstStructure.Establishments, null,
            new() { Parent = employer, Name = "Estabelecimento do termo", Responsible = "Pessoa fictícia" }, ct);
        var role = await structure.SaveAsync(SstStructure.Roles, null, new() { Parent = site, Name = "Função fictícia", Sector = "Operação" }, ct);
        var worker = await structure.SaveAsync(SstStructure.Workers, null, new() { Parent = site, Role = role,
            Name = "Trabalhador fictício", Code = "TERMO" + stamp, Employment = SstStructure.DirectEmployment }, ct);
        const SstPpeSigningKind kind = SstPpeSigningKind.WorkerTerm;
        var today = SstPpe.Today;
        Assert.Empty(await office.WorkerTermStatusesAsync([worker], ct));
        var preview = await office.PreviewWorkerTermAsync(worker, ct);
        Assert.Equal("previa-termo-epi.pdf", preview.Name);
        Assert.Contains("Termo de responsabilidade por EPI", Encoding.Latin1.GetString(preview.Content));
        await Assert.ThrowsAsync<InvalidData>(() => office.CreateAsync(kind, worker, today, ct));
        await contacts.SaveContactAsync(worker, new("termo-qa@tonni.test", 0), ct);
        var oldSecret = await office.CreateAsync(kind, worker, today, ct);
        var first = Assert.Single((await office.HistoryAsync(kind, worker, ct)).Invites);
        await office.RevokeAsync(kind, worker, first.Id, first.Version, ct);
        await Assert.ThrowsAsync<MissingRecord>(() => publicSigning.OpenAsync(oldSecret, ct));
        Assert.Empty(await office.WorkerTermStatusesAsync([worker], ct));

        var secret = await office.CreateAsync(kind, worker, today.AddDays(1), ct);
        var active = (await office.WorkerTermStatusesAsync([worker], ct))[worker];
        Assert.Matches(@"^[A-Z]{2}\d{3}$", active.Code);
        Assert.Null(active.SignedAt);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => office.CreateAsync(kind, worker, today, ct));
        var issued = await office.PreviewWorkerTermAsync(worker, ct);
        Assert.Equal($"Termo-EPI-{active.Code}.pdf", issued.Name);
        Assert.True((await publicSigning.OpenAsync(secret, ct)).IsTerm);
        await Assert.ThrowsAsync<MissingRecord>(() => publicSigning.DownloadAsync(secret, null, false, ct));
        await publicSigning.SendCodeAsync(secret, ct);
        var invite = await db.SstPpeSignatures.SingleAsync(row => row.WorkerId == worker && row.TermNumber != null && row.RevokedAt == null, ct);
        Assert.Null(invite.DeliveryId);
        Assert.Null(invite.KitIssueId);
        var job = await db.Jobs.AsNoTracking().SingleAsync(row => row.Id == invite.ChallengeJobId, ct);
        string? otp = null;
        Assert.Equal(invite.Id, await publicSigning.DeliverAsync(job, (message, _, _) =>
        {
            Assert.Equal("termo-qa@tonni.test", message.Email);
            Assert.Contains("termo de EPI", message.Title);
            otp = Regex.Match(message.Message, @"\b[0-9]{6}\b").Value;
            return Task.CompletedTask;
        }, ct));
        var incorrect = otp == "000000" ? "111111" : "000000";
        Assert.Null((await publicSigning.VerifyAsync(secret, incorrect, ct)).Verification);
        var verified = Assert.IsType<SstPpeSigningVerification>((await publicSigning.VerifyAsync(secret, otp, ct)).Verification);
        Assert.True(verified.Document.IsTerm);
        Assert.Equal(issued.Content, (await publicSigning.DownloadAsync(secret, verified.Proof, false, ct)).Content);
        await Assert.ThrowsAsync<InvalidData>(() => publicSigning.AcceptAsync(secret, verified.Proof, false, ct));
        var signed = await publicSigning.AcceptAsync(secret, verified.Proof, true, ct);
        Assert.NotNull(signed.SignedAt);
        Assert.Equal(SstPpeSignatures.TermConsentText, invite.Consent);
        Assert.Equal(signed, await publicSigning.AcceptAsync(secret, verified.Proof, true, ct));
        var persisted = (await office.WorkerTermStatusesAsync([worker], ct))[worker].SignedAt;
        Assert.Equal(signed.SignedAt!.Value.UtcTicks / 10, persisted!.Value.UtcTicks / 10);
        Assert.Empty(await office.SignedAsync(worker, 1, ct));
        Assert.False(await db.SstPpeDeliveries.AnyAsync(row => row.WorkerId == worker, ct));
        var protocol = await office.ReceiptAsync(invite.Id, ct);
        Assert.True(protocol.Content.AsSpan().IndexOf(issued.Content) >= 0);
        Assert.Contains(signed.DocumentHash, Encoding.Latin1.GetString(protocol.Content));
        Assert.DoesNotContain("termo-qa@tonni.test", Encoding.Latin1.GetString(protocol.Content));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => office.CreateAsync(kind, worker, today, ct));
        await Assert.ThrowsAsync<InvalidData>(() => office.RevokeAsync(kind, worker, invite.Id, invite.Version, ct));

        var record = await structure.GetAsync(SstStructure.Workers, worker, ct);
        await structure.SaveAsync(SstStructure.Workers, worker, record.Form with { Name = "Nome após a assinatura" }, ct);
        Assert.Equal(issued.Content, (await office.PreviewWorkerTermAsync(worker, ct)).Content);
        await structure.SetActiveAsync(SstStructure.Workers, worker, record.Form.Version + 1, false, ct);
        Assert.Equal(protocol.Content, (await office.ReceiptAsync(invite.Id, ct)).Content);
        await Assert.ThrowsAsync<MissingRecord>(() => publicSigning.OpenAsync(secret, ct));
        var other = admin.Units.First(unit => unit.CompanyId == admin.CompanyId && unit.BranchId != admin.BranchId);
        var outside = For(await SignIn(db, "admin", other.CompanyId, other.BranchId));
        Assert.Empty(await outside.WorkerTermStatusesAsync([worker], ct));
        await Assert.ThrowsAsync<MissingRecord>(() => outside.PreviewWorkerTermAsync(worker, ct));
        await Assert.ThrowsAsync<MissingRecord>(() => outside.ReceiptAsync(invite.Id, ct));
        await transaction.RollbackAsync(ct);

        SstPpeSignatures For(Access actor)
        {
            var log = new AccessService(db, actor);
            return new(db, actor, log, new(db, actor, log, protection, product), protection, product);
        }
    }
}
