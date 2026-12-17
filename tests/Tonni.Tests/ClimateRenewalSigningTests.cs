using System.Security.Cryptography;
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
    public async Task ClimateRenewalSigningVerifiesRecipientAndPreservesOriginalDocument()
    {
        var product = Products.Find("climatizacao")!;
        await using var db = Open(product.Slug);
        await using var transaction = await db.Database.BeginTransactionAsync();
        var ct = CancellationToken.None;
        var admin = await SignIn(db, "admin");
        var audit = new AccessService(db, admin);
        var work = new WorkService(db, admin, audit, product);
        var plans = new ClimatePlans(db, admin, audit, work, product);
        var assets = new ClimateAssets(db, admin, audit, product);
        var protection = new EphemeralDataProtectionProvider();
        var signatures = new ClimateRenewalSignatures(db, admin, audit, protection, product);
        var anonymous = new Access();
        var signing = new ClimateRenewalSignatures(db, anonymous, new AccessService(db, anonymous), protection, product);
        var stamp = Guid.NewGuid().ToString("N")[..8];
        var client = await new CompanyService(db, admin, audit).AddClientAsync(new("Cliente fictício " + stamp, null, "Rua fictícia, 1", "", ""), ct);
        var place = await assets.SaveAsync("locais", null, new() { ParentId = client, Name = "Local fictício", Address = "Rua fictícia, 1" }, ct);
        var room = await assets.SaveAsync("ambientes", null, new() { ParentId = place, Name = "Sala", Kind = "Escritório" }, ct);
        var model = await assets.SaveAsync("modelos-equipamentos", null, new() { Name = "Modelo " + stamp, Manufacturer = "Fabricante fictício",
            Kind = "Split", Capacity = 12000 }, ct);
        var equipment = await assets.SaveAsync("equipamentos", null, new() { ParentId = room, ModelId = model, Code = "AS" + stamp,
            Serial = "Série " + stamp, Capacity = 12000 }, ct);
        var today = ClimatePortal.Today;
        var contract = await plans.SaveContractAsync(null, new(Guid.NewGuid(), client, "Contrato fictício " + stamp, "Manutenção fictícia",
            today.AddMonths(-1), today.AddMonths(1), 1, 100, [equipment], BillingDay: 5), ct);
        var input = new ClimateRenewalInput(Guid.NewGuid(), 1, today.AddMonths(3), 125, "Acordo fictício");
        var preview = await plans.PreviewRenewalAsync(contract, input, ct);
        var renewal = await plans.RenewContractAsync(contract, input with { Confirmation = preview.Confirmation }, ct);
        var original = await plans.RenewalPdfAsync(contract, renewal, ct);
        const string email = "assinatura@tonni.test";
        var invite = new ClimateSigningInput("Signatário fictício", email, today.AddDays(7));
        await Assert.ThrowsAsync<InvalidData>(() => signatures.CreateAsync(contract, renewal, invite with { ExpiresOn = today.AddDays(31) }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => signatures.CreateAsync(contract, renewal, invite with { Email = "sem-arroba" }, ct));
        await Assert.ThrowsAsync<MissingRecord>(() => signatures.CreateAsync(Guid.NewGuid(), renewal, invite, ct));
        var revoked = await signatures.CreateAsync(contract, renewal, invite, ct);
        var old = Assert.Single((await signatures.HistoryAsync(contract, renewal, ct)).Invites);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => signatures.CreateAsync(contract, renewal, invite, ct));
        await signing.SendCodeAsync(revoked, ct);
        var oldChallenge = await db.ClimateRenewalSignatures.Where(row => row.Id == old.Id).Select(row => row.ChallengeJobId).SingleAsync(ct);
        var oldJob = await db.Jobs.AsNoTracking().SingleAsync(row => row.Id == oldChallenge, ct);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => signatures.RevokeAsync(contract, renewal, old.Id, old.Version, ct));
        await signatures.RevokeAsync(contract, renewal, old.Id, old.Version + 1, ct);
        Assert.Null(await signing.DeliverAsync(oldJob, (_, _, _) => throw new InvalidOperationException("Convite revogado."), ct));
        await Assert.ThrowsAsync<MissingRecord>(() => signing.OpenAsync(revoked, ct));

        var link = await signatures.CreateAsync(contract, renewal, invite, ct);
        Assert.False((await signing.OpenAsync(link, ct)).HasCode);
        await Assert.ThrowsAsync<MissingRecord>(() => signing.DownloadAsync(link, null, false, ct));
        await Assert.ThrowsAsync<MissingRecord>(() => signing.AcceptAsync(link, "prova inválida", true, ct));
        await signing.SendCodeAsync(link, ct);
        Assert.Contains("um minuto", (await signing.SendCodeAsync(link, ct)).Message);
        var stored = await db.ClimateRenewalSignatures.SingleAsync(row => row.RenewalId == renewal && row.RevokedAt == null, ct);
        var job = await db.Jobs.AsNoTracking().SingleAsync(row => row.Id == stored.ChallengeJobId, ct);
        Assert.DoesNotContain(email, stored.Recipient);
        Assert.DoesNotContain(link, stored.SecretHash);
        string? code = null;
        Assert.Equal(stored.Id, await signing.DeliverAsync(job, (message, dispatch, _) =>
        {
            Assert.Equal(email, message.Email);
            Assert.Equal(job.Id, dispatch);
            code = Regex.Match(message.Message, @"\b[0-9]{6}\b").Value;
            Assert.NotEmpty(code);
            return Task.CompletedTask;
        }, ct));
        var wrong = code == "000000" ? "111111" : "000000";
        Assert.Null((await signing.VerifyAsync(link, wrong, ct)).Verification);
        var verified = Assert.IsType<ClimateSigningVerification>((await signing.VerifyAsync(link, code, ct)).Verification);
        Assert.Null((await signing.VerifyAsync(link, code, ct)).Verification);
        Assert.Equal(Convert.ToHexStringLower(SHA256.HashData(original.Content)), verified.Document.DocumentHash);
        Assert.Equal(original.Content, (await signing.DownloadAsync(link, verified.Proof, false, ct)).Content);
        await Assert.ThrowsAsync<MissingRecord>(() => signing.DownloadAsync(link, verified.Proof, true, ct));
        await Assert.ThrowsAsync<InvalidData>(() => signing.AcceptAsync(link, verified.Proof, false, ct));
        var signed = await signing.AcceptAsync(link, verified.Proof, true, ct);
        Assert.NotNull(signed.SignedAt);
        Assert.Equal(signed, await signing.AcceptAsync(link, verified.Proof, true, ct));
        var receipt = (await signatures.ReceiptAsync(contract, renewal, stored.Id, ct)).Content;
        Assert.StartsWith("%PDF", Encoding.Latin1.GetString(receipt));
        Assert.Contains(signed.DocumentHash, Encoding.Latin1.GetString(receipt));
        Assert.Equal(receipt, (await signing.DownloadAsync(link, verified.Proof, true, ct)).Content);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => signatures.CreateAsync(contract, renewal, invite, ct));
        await Assert.ThrowsAsync<InvalidData>(() => signatures.RevokeAsync(contract, renewal, stored.Id, stored.Version, ct));

        var anotherBranch = await db.Branches.AsNoTracking().Where(row => row.CompanyId == admin.CompanyId && row.Id != admin.BranchId)
            .Select(row => row.Id).FirstAsync(ct);
        var elsewhere = await SignIn(db, "admin", admin.CompanyId, anotherBranch);
        var otherSignatures = new ClimateRenewalSignatures(db, elsewhere, new AccessService(db, elsewhere), protection, product);
        await Assert.ThrowsAsync<MissingRecord>(() => otherSignatures.ReceiptAsync(contract, renewal, stored.Id, ct));
        await audit.ResolveLocalAsync(admin.User.Id, true, admin.CompanyId, admin.BranchId, ct);
        await plans.SetContractActiveAsync(contract, false, (await plans.ContractAsync(contract, ct)).Version, ct);
        await Assert.ThrowsAsync<MissingRecord>(() => signing.DownloadAsync(link, verified.Proof, true, ct));
        Assert.Equal(receipt, (await signatures.ReceiptAsync(contract, renewal, stored.Id, ct)).Content);
        var member = await db.Memberships.SingleAsync(row => row.AccountId == admin.User.Id && row.CompanyId == admin.CompanyId && row.BranchId == admin.BranchId, ct);
        member.Permissions = [Permission.Operations, Permission.Finance, ClimatePermissions.FinanceReadOnly];
        await db.SaveChangesAsync(ct);
        await audit.ResolveLocalAsync(admin.User.Id, true, admin.CompanyId, admin.BranchId, ct);
        Assert.False((await signatures.HistoryAsync(contract, renewal, ct)).CanCreate);
        Assert.Equal(receipt, (await signatures.ReceiptAsync(contract, renewal, stored.Id, ct)).Content);
        await Assert.ThrowsAsync<AccessDenied>(() => signatures.CreateAsync(contract, renewal, invite, ct));
        await Assert.ThrowsAsync<AccessDenied>(() => signatures.RevokeAsync(contract, renewal, stored.Id, stored.Version, ct));
        member.Permissions = [Permission.Operations];
        await db.SaveChangesAsync(ct);
        await audit.ResolveLocalAsync(admin.User.Id, true, admin.CompanyId, admin.BranchId, ct);
        await Assert.ThrowsAsync<AccessDenied>(() => signatures.ReceiptAsync(contract, renewal, stored.Id, ct));
        await transaction.RollbackAsync(ct);
    }
}
