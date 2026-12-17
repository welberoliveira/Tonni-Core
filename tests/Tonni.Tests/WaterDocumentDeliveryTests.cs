using System.Data;
using System.Text;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using SkiaSharp;
using Tonni.Application;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task WaterDocumentDeliveryQueuesIssuedPdfsAndRevalidatesRecipientsAndPermissions()
    {
        var product = Products.Find("agua-e-gas")!;
        await using var db = Open(product.Slug);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var admin = await SignIn(db, "admin");
        var audit = new AccessService(db, admin);
        var protection = new EphemeralDataProtectionProvider();
        var account = new WorkshopCompanyAccount(db, admin, audit, new(null, 0, false), product);
        using var logo = new MemoryStream(WaterLogoImage(SKColors.DarkOrange, SKEncodedImageFormat.Png));
        await account.SaveLogoAsync((await account.ReadAsync(ct)).LogoVersion, new("marca.png", logo, logo.Length), ct);
        var settings = new ConfigurationBuilder().AddInMemoryCollection().Build();
        var channels = new WaterDocumentChannels(settings);
        var delivery = new WaterDocumentDeliveries(db, admin, audit, product, protection, channels);
        var anonymous = new Access();
        var portal = new WaterDocumentDeliveries(db, anonymous, new(db, anonymous), product, protection, channels);
        var inventory = new WaterInventory(db, admin, audit, product);
        var vessels = new WaterVessels(db, admin, audit, inventory);
        var loans = new WaterLoans(db, admin, audit, inventory, vessels);
        var supply = new WaterSupplyContracts(db, admin, audit, inventory, vessels);
        var clients = new CompanyService(db, admin, audit);
        var directory = new ClientDirectory(db, admin, audit);
        var tag = Guid.NewGuid().ToString("N")[..8];
        var client = await clients.AddClientAsync(new("Cliente teste de documentos " + tag, null, "Endereço fictício", "", "principal@example.invalid"), ct);
        var other = await clients.AddClientAsync(new("Outro cliente de teste " + tag, null, "Endereço fictício", "", ""), ct);
        var contact = await directory.SaveContactAsync(null, new(client, "Contato fictício", null, "contato@example.invalid", "(31) 99999-0010", "E-mail"), ct);
        var unrelated = await directory.SaveContactAsync(null, new(other, "Outro contato", null, "outro@example.invalid", "(31) 99999-0020", "E-mail"), ct);
        var item = await new CatalogService(db, admin, audit, product).CreateAsync(new("AG-" + tag, "Água fictícia", null, 10, 16), ct);
        var vessel = await vessels.SaveTypeAsync(null, new("Vasilhame fictício " + tag, [item]), ct);
        var day = WaterPricing.Today;
        var loan = await loans.SaveAsync(null, new(Guid.NewGuid(), client, vessel, 2, day, day.AddMonths(1),
            "Responsável fictício", "45", "Conteúdo reservado do termo"), ct);
        var email = new WaterDocumentDeliveryInput(Guid.NewGuid(), 2, Guid.Empty, 1, WaterDocumentDeliveries.Email);
        var phone = new WaterDocumentDeliveryInput(Guid.NewGuid(), 2, contact, 1, WaterDocumentDeliveries.WhatsApp);

        Assert.False((await delivery.PanelAsync(WaterDocumentDeliveries.Loan, loan, ct)).Issued);
        await Assert.ThrowsAsync<InvalidData>(() => delivery.QueueAsync(WaterDocumentDeliveries.Loan, loan, email with { Version = 1 }, ct));
        var issue = new WaterLoanIssue(Guid.NewGuid(), 1);
        await loans.IssueAsync(loan, issue with { Confirmation = (await loans.PreviewIssueAsync(loan, issue, ct)).Signature }, ct);
        var contract = await supply.SaveAsync(null, new(Guid.NewGuid(), client, item, loan, 10, "16", "0", "160",
            WaterSupplyContracts.Monthly, day, day, day.AddMonths(2), "Conteúdo reservado do contrato"), ct);
        await supply.PublishAsync(contract, 1, ct);
        var term = await loans.DocumentAsync(loan, ct);
        var agreement = await supply.DocumentAsync(contract, ct);
        Assert.Contains("/Subtype /Image", Encoding.Latin1.GetString(term.Content));
        Assert.Contains("/Subtype /Image", Encoding.Latin1.GetString(agreement.Content));
        await account.RemoveLogoAsync((await account.ReadAsync(ct)).LogoVersion, ct);
        Assert.Equal(new[] { Guid.Empty, contact }, (await delivery.PanelAsync(WaterDocumentDeliveries.Loan, loan, ct)).Emails.Select(row => row.Id));
        await Assert.ThrowsAsync<InvalidData>(() => delivery.QueueAsync(WaterDocumentDeliveries.Contract, contract, phone, ct));

        var prefix = $"Tonni:WaterDocuments:Branches:{admin.BranchId:N}";
        settings[$"{prefix}:WhatsAppEnabled"] = "true";
        settings[$"{prefix}:WhatsAppEndpoint"] = "http://127.0.0.1:7396/whatsapp";
        settings[$"{prefix}:WhatsAppToken"] = "autorizacao-ficticia";
        Assert.NotNull(channels.Webhook(admin.BranchId, development: true));
        Assert.Null(channels.Webhook(admin.BranchId, development: false));
        Assert.Equal(contact, Assert.Single((await delivery.PanelAsync(WaterDocumentDeliveries.Contract, contract, ct)).Phones).Id);
        await Assert.ThrowsAsync<InvalidData>(() => delivery.QueueAsync(WaterDocumentDeliveries.Loan, loan, email with { Recipient = unrelated }, ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => delivery.QueueAsync(WaterDocumentDeliveries.Loan, loan, email with { Version = 1 }, ct));
        var termDispatch = await delivery.QueueAsync(WaterDocumentDeliveries.Loan, loan, email, ct);
        Assert.Equal(termDispatch, await delivery.QueueAsync(WaterDocumentDeliveries.Loan, loan, email, ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => delivery.QueueAsync(WaterDocumentDeliveries.Loan, loan, email with { Operation = Guid.NewGuid() }, ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => delivery.QueueAsync(WaterDocumentDeliveries.Contract, contract, email, ct));
        var contractDispatch = await delivery.QueueAsync(WaterDocumentDeliveries.Contract, contract, phone, ct);
        var termJob = await JobAsync(termDispatch);
        Assert.DoesNotContain("@example.invalid", termJob.Payload);
        var queued = Assert.Single((await delivery.PanelAsync(WaterDocumentDeliveries.Loan, loan, ct)).History);
        Assert.Equal(("p•••@example.invalid", "Na fila"), (queued.Recipient, queued.Status));
        await AssertSnapshotAsync(termDispatch, term);
        await AssertSnapshotAsync(contractDispatch, agreement);

        // This transaction uses the real web grant. Its fixture is not visible to a worker connection until commit.
        var termCode = await AttemptAsync(termJob, WaterDocumentDeliveries.Email, "principal@example.invalid");
        Assert.Equal(termCode, await AttemptAsync(termJob, WaterDocumentDeliveries.Email, "principal@example.invalid"));
        var contractJob = await JobAsync(contractDispatch);
        var contractCode = await AttemptAsync(contractJob, WaterDocumentDeliveries.WhatsApp, "5531999990010");
        Assert.NotEqual(termCode, contractCode);
        await Assert.ThrowsAsync<MissingRecord>(() => portal.OpenAsync(termCode, ct));
        await Assert.ThrowsAsync<MissingRecord>(() => portal.DownloadAsync(contractCode, ct));
        Assert.Equal("••• 0010", Assert.Single((await delivery.PanelAsync(WaterDocumentDeliveries.Contract, contract, ct)).History).Recipient);

        await directory.SaveContactAsync(contact, new(client, "Contato fictício", null, "mudou@example.invalid", "(31) 99999-0030", "E-mail", 1), ct);
        Assert.Null(await delivery.DeliverAsync(contractJob, "https://teste.example.invalid", false, NoTransport, ct));
        await delivery.RevokeAsync(WaterDocumentDeliveries.Loan, loan, termDispatch, ct);
        await Assert.ThrowsAsync<MissingRecord>(() => portal.DownloadAsync(termCode, ct));
        Assert.Equal("Revogado", Assert.Single((await delivery.PanelAsync(WaterDocumentDeliveries.Loan, loan, ct)).History).Status);

        var cancelled = await delivery.QueueAsync(WaterDocumentDeliveries.Loan, loan, email with { Operation = Guid.NewGuid() }, ct);
        await delivery.RevokeAsync(WaterDocumentDeliveries.Loan, loan, cancelled, ct);
        Assert.Null(await delivery.DeliverAsync(await JobAsync(cancelled), "https://teste.example.invalid", false, NoTransport, ct));

        var reserved = await delivery.QueueAsync(WaterDocumentDeliveries.Contract, contract,
            phone with { Operation = Guid.NewGuid(), RecipientVersion = 2 }, ct);
        var alternate = admin.Units.FirstOrDefault(unit => unit.BranchId != admin.BranchId && WaterDocumentDeliveries.CanManage(unit));
        if (alternate is not null)
        {
            var outside = await SignIn(db, "admin", alternate.CompanyId, alternate.BranchId);
            var wrongBranch = new WaterDocumentDeliveries(db, outside, new(db, outside), product, protection, channels);
            await Assert.ThrowsAsync<MissingRecord>(() => wrongBranch.PanelAsync(WaterDocumentDeliveries.Contract, contract, ct));
            await SignIn(db, "admin", admin.CompanyId, admin.BranchId);
        }
        var membership = await db.Memberships.SingleAsync(row => row.AccountId == admin.User.Id && row.CompanyId == admin.CompanyId
            && row.BranchId == admin.BranchId && row.Active, ct);
        membership.Permissions = membership.Permissions.Where(permission => permission != Permission.Clients).ToArray();
        membership.Version++;
        await db.SaveChangesAsync(ct);
        var reservedJob = await JobAsync(reserved);
        await Assert.ThrowsAsync<AccessDenied>(() => delivery.DeliverAsync(reservedJob, "https://teste.example.invalid", false, NoTransport, ct));
        await transaction.RollbackAsync(ct);

        Task<QueuedJob> JobAsync(Guid id) => db.Jobs.SingleAsync(row => row.Id == id, ct);
        static Task NoTransport(WaterDocumentOutgoing _, CancellationToken __) => throw new InvalidOperationException("Houve envio inesperado.");
        static string Token(WaterDocumentOutgoing message)
        {
            const string origin = "https://teste.example.invalid/agua-e-gas/receber-documento#acesso=";
            Assert.Contains(origin, message.Body);
            Assert.DoesNotContain("Conteúdo reservado", message.Body);
            return message.Body[(message.Body.IndexOf(origin, StringComparison.Ordinal) + origin.Length)..].Trim();
        }
        async Task AssertSnapshotAsync(Guid id, (byte[] Content, string Name) expected)
        {
            var row = await db.WaterDocumentDeliveries.AsNoTracking().SingleAsync(item => item.Id == id, ct);
            var protector = protection.CreateProtector("Tonni.AguaGas.Documento.Envio.v1")
                .CreateProtector($"{row.CompanyId:D}/{row.BranchId:D}/{row.Id:D}").CreateProtector("pdf");
            Assert.False(expected.Content.SequenceEqual(row.ProtectedPdf));
            Assert.Equal(expected.Content, protector.Unprotect(row.ProtectedPdf));
            Assert.Equal(expected.Name, row.FileName);
        }
        async Task<string> AttemptAsync(QueuedJob job, string channel, string address)
        {
            string token = "";
            await Assert.ThrowsAsync<IOException>(() => delivery.DeliverAsync(job, "https://teste.example.invalid", false, (message, _) =>
            {
                Assert.Equal((job.Id, channel, address), (message.Id, message.Channel, message.Address));
                token = Token(message);
                throw new IOException("Falha simulada no envio.");
            }, ct));
            Assert.Matches("^[0-9a-f]{64}$", token);
            return token;
        }
    }
}
