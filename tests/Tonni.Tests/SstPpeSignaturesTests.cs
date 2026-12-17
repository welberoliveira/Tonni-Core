using System.Data;
using System.Text;
using System.Text.RegularExpressions;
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
    public async Task SstPpeVerifiesIndividualAndKitSignaturesAndReusesProtocolsInTheirScopedReport()
    {
        var product = Products.Find("sst")!;
        await using var db = Open(product.Slug);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var today = SstPpe.Today;
        var protection = new EphemeralDataProtectionProvider();
        var admin = await SignIn(db, "admin");
        var audit = new AccessService(db, admin);
        var hierarchy = new SstStructure(db, admin, audit, product);
        var contacts = new SstExamNotices(db, admin, audit, protection, product);
        var office = Service(admin);
        var publicSigning = Service(new());
        var ppe = new SstPpe(db, hierarchy, admin, audit);
        var stamp = Guid.NewGuid().ToString("N")[..8];
        var client = await new CompanyService(db, admin, audit).AddClientAsync(new("Empresa fictícia " + stamp, null, "Rua fictícia, 1", "", ""), ct);
        var site = await hierarchy.SaveAsync(SstStructure.Establishments, null, new() { Parent = client, Name = "Estabelecimento fictício", Responsible = "Pessoa fictícia" }, ct);
        var role = await hierarchy.SaveAsync(SstStructure.Roles, null, new() { Parent = site, Name = "Função fictícia", Sector = "Operação" }, ct);
        var worker = await hierarchy.SaveAsync(SstStructure.Workers, null, new() { Parent = site, Role = role, Name = "Trabalhador fictício",
            Code = stamp, Employment = SstStructure.DirectEmployment }, ct);
        var gloves = await ppe.SaveLotAsync(null, new("Luvas fictícias " + stamp, "12345", stamp, today.AddMonths(2)), ct);
        var goggles = await ppe.SaveLotAsync(null, new("Óculos fictícios " + stamp, "23456", stamp, today.AddMonths(2)), ct);
        await ppe.MoveStockAsync(gloves, new(8, "Entrada fictícia", 1, Guid.NewGuid()), ct);
        await ppe.MoveStockAsync(goggles, new(8, "Entrada fictícia", 1, Guid.NewGuid()), ct);
        var draft = new SstPpeDeliveryInput(worker, gloves, 2, today, null, false, null);
        var single = await ppe.SaveDeliveryAsync(null, draft, ct);
        await Assert.ThrowsAsync<MissingRecord>(() => office.CreateAsync(false, single, today, ct));
        await ppe.SaveDeliveryAsync(single, draft with { Confirm = true, Receiver = "Trabalhador fictício", Version = 1 }, ct);
        await Assert.ThrowsAsync<InvalidData>(() => office.CreateAsync(false, single, today, ct));
        await contacts.SaveContactAsync(worker, new("anterior@tonni.test", 0), ct);
        var old = await office.CreateAsync(false, single, today, ct);
        await publicSigning.SendCodeAsync(old, ct);
        var stale = await db.SstPpeSignatures.SingleAsync(row => row.DeliveryId == single, ct);
        var oldJob = await db.Jobs.AsNoTracking().SingleAsync(row => row.Id == stale.ChallengeJobId, ct);
        await contacts.SaveContactAsync(worker, new("epis@tonni.test", 1), ct);
        Assert.Null(await publicSigning.DeliverAsync(oldJob, (_, _, _) => throw new InvalidOperationException("Contato substituído."), ct));
        await Assert.ThrowsAsync<MissingRecord>(() => publicSigning.OpenAsync(old, ct));
        await office.RevokeAsync(false, single, stale.Id, stale.Version, ct);
        var link = await office.CreateAsync(false, single, today.AddDays(1), ct);
        Assert.False((await publicSigning.OpenAsync(link, ct)).HasCode);
        await Assert.ThrowsAsync<MissingRecord>(() => publicSigning.DownloadAsync(link, null, false, ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => office.CreateAsync(false, single, today.AddDays(1), ct));
        var stored = await db.SstPpeSignatures.SingleAsync(row => row.DeliveryId == single && row.RevokedAt == null, ct);
        var verification = await Verify(link, stored);
        var original = await publicSigning.DownloadAsync(link, verification.Proof, false, ct);
        Assert.Contains("Luvas fictícias", Encoding.Latin1.GetString(original.Content));
        await Assert.ThrowsAsync<InvalidData>(() => publicSigning.AcceptAsync(link, verification.Proof, false, ct));
        var signed = await publicSigning.AcceptAsync(link, verification.Proof, true, ct);
        Assert.NotNull(signed.SignedAt);
        Assert.Equal(signed, await publicSigning.AcceptAsync(link, verification.Proof, true, ct));
        var receipt = await office.ReceiptAsync(stored.Id, ct);
        var receiptText = Encoding.Latin1.GetString(receipt.Content);
        Assert.Contains(verification.Document.DocumentHash, receiptText);
        Assert.Contains("os equipamentos de proteção nela registrados.", receiptText);
        Assert.DoesNotContain("epis@tonni.test", receiptText);
        Assert.True(receipt.Content.AsSpan().IndexOf(original.Content) >= 0);
        Assert.Equal(receipt.Content, (await publicSigning.DownloadAsync(link, verification.Proof, true, ct)).Content);
        await Assert.ThrowsAsync<InvalidData>(() => office.RevokeAsync(false, single, stored.Id, stored.Version, ct));
        var confirmed = await ppe.DeliveryAsync(single, ct);
        await ppe.CloseAsync(single, new(confirmed.Version, "Devolução fictícia", true), ct);
        Assert.Equal(receipt.Content, (await office.ReceiptAsync(stored.Id, ct)).Content);

        var fabric = await ppe.SaveLotAsync(null, new("Uniforme fictício " + stamp, null, stamp, null), ct);
        await ppe.MoveStockAsync(fabric, new(5, "Entrada fictícia", 1, Guid.NewGuid()), ct);
        var kit = await ppe.SaveKitAsync(null, new("Kit fictício " + stamp, [new(gloves, 1), new(goggles, 2), new(fabric, 1)]), ct);
        var issue = await ppe.IssueKitAsync(kit, new(Guid.NewGuid(), 1, worker, today, "Trabalhador fictício"), ct);
        var kitDetail = await ppe.KitIssueAsync(issue, ct);
        await Assert.ThrowsAsync<MissingRecord>(() => office.CreateAsync(false, kitDetail.Deliveries[0].Id, today, ct));
        var kitLink = await office.CreateAsync(true, issue, today, ct);
        var kitInvite = await db.SstPpeSignatures.SingleAsync(row => row.KitIssueId == issue, ct);
        var kitVerification = await Verify(kitLink, kitInvite);
        await Assert.ThrowsAsync<MissingRecord>(() => publicSigning.AcceptAsync(kitLink, verification.Proof, true, ct));
        var kitOriginal = await publicSigning.DownloadAsync(kitLink, kitVerification.Proof, false, ct);
        Assert.Contains("Luvas fictícias", Encoding.Latin1.GetString(kitOriginal.Content));
        Assert.Contains("Óculos fictícios", Encoding.Latin1.GetString(kitOriginal.Content));
        Assert.Contains("Uniforme fictício", Encoding.Latin1.GetString(kitOriginal.Content));
        Assert.Equal(SstPpeSignatures.MaterialConsentText, kitVerification.Document.Consent);
        await publicSigning.AcceptAsync(kitLink, kitVerification.Proof, true, ct);
        var kitReceipt = await office.ReceiptAsync(kitInvite.Id, ct);
        var archive = new SstArchive(db, admin, audit, hierarchy, new ArchiveTestStore(), new(null, 0, false));
        var sheets = new SstPpeSheets(ppe, archive, office);
        var scope = new SstPpeSheet(site, [worker], false, default, today, today);
        var preview = await sheets.PreviewAsync(scope, false, ct, true);
        Assert.Equal(4, preview.Deliveries.Count);
        Assert.Equal(new[] { stored.Id, kitInvite.Id }.Order(), preview.Protocols.Select(row => row.Id).Order());
        var report = await sheets.PdfAsync(scope, false, ct, true);
        Assert.True(report.Content.AsSpan().IndexOf(receipt.Content) >= 0);
        Assert.True(report.Content.AsSpan().IndexOf(kitReceipt.Content) >= 0);
        Assert.Contains("os itens nela registrados.", Encoding.Latin1.GetString(kitReceipt.Content));
        var ppeScope = scope with { Material = SstPpe.PpeMaterials };
        var otherScope = scope with { Material = SstPpe.OtherMaterials };
        var ppePreview = await sheets.PreviewAsync(ppeScope, false, ct, true);
        Assert.Equal(stored.Id, Assert.Single(ppePreview.Protocols).Id);
        Assert.Equal(3, ppePreview.Deliveries.Count);
        var otherPreview = await sheets.PreviewAsync(otherScope, false, ct, true);
        Assert.Equal(fabric, Assert.Single(otherPreview.Deliveries).LotId);
        Assert.Empty(otherPreview.Protocols);
        var otherPdf = await sheets.PdfAsync(otherScope, false, ct, true);
        Assert.DoesNotContain("Luvas fictícias", Encoding.Latin1.GetString(otherPdf.Content));
        Assert.True(otherPdf.Content.AsSpan().IndexOf(kitReceipt.Content) < 0);
        Assert.Empty((await sheets.PreviewAsync(scope with { From = today.AddDays(-1), To = today.AddDays(-1) }, false, ct, true)).Protocols);
        Assert.Empty((await sheets.PreviewAsync(scope, false, ct)).Protocols);

        await contacts.SaveContactAsync(worker, new("troca@tonni.test", 2), ct);
        await Assert.ThrowsAsync<MissingRecord>(() => publicSigning.DownloadAsync(kitLink, kitVerification.Proof, true, ct));
        Assert.Equal(kitReceipt.Content, (await office.ReceiptAsync(kitInvite.Id, ct)).Content);
        var branch = await db.Branches.AsNoTracking().Where(row => row.CompanyId == admin.CompanyId && row.Id != admin.BranchId)
            .Select(row => row.Id).FirstAsync(ct);
        var outside = Service(await SignIn(db, "admin", admin.CompanyId, branch));
        await Assert.ThrowsAsync<MissingRecord>(() => outside.ReceiptAsync(stored.Id, ct));
        Assert.Empty(await outside.SignedAsync(worker, 1, ct));
        await transaction.RollbackAsync(ct);

        SstPpeSignatures Service(Access actor)
        {
            var log = new AccessService(db, actor);
            return new(db, actor, log, new(db, actor, log, protection, product), protection, product);
        }

        async Task<SstPpeSigningVerification> Verify(string secret, SstPpeSignature invite)
        {
            await publicSigning.SendCodeAsync(secret, ct);
            Assert.Contains("um minuto", (await publicSigning.SendCodeAsync(secret, ct)).Message);
            var job = await db.Jobs.AsNoTracking().SingleAsync(row => row.Id == invite.ChallengeJobId, ct);
            string? code = null;
            Assert.Equal(invite.Id, await publicSigning.DeliverAsync(job, (mail, _, _) =>
            {
                Assert.Equal("epis@tonni.test", mail.Email);
                Assert.DoesNotContain(stamp, mail.Message);
                code = Regex.Match(mail.Message, @"\b[0-9]{6}\b").Value;
                return Task.CompletedTask;
            }, ct));
            var wrong = code == "000000" ? "111111" : "000000";
            Assert.Null((await publicSigning.VerifyAsync(secret, wrong, ct)).Verification);
            var result = Assert.IsType<SstPpeSigningVerification>((await publicSigning.VerifyAsync(secret, code, ct)).Verification);
            Assert.Null((await publicSigning.VerifyAsync(secret, code, ct)).Verification);
            return result;
        }
    }
}
