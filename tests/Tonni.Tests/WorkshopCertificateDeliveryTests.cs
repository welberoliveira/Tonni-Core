using System.Data;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Tonni.Application;
using Tonni.Infrastructure;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task WorkshopCertificateEmailRevalidatesAddressLinkAndPermissionsBeforeTransport()
    {
        var product = Products.Find("extintores")!;
        await using var db = Open(product.Slug);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var admin = await SignIn(db, "admin");
        var audit = new AccessService(db, admin);
        var protection = new EphemeralDataProtectionProvider();
        var settings = new ConfigurationBuilder().AddInMemoryCollection().Build();
        var branchSettings = $"Tonni:WorkshopCertificates:Branches:{admin.BranchId:N}";
        var whatsapp = new WorkshopCertificateWhatsApp(settings);
        var links = new WorkshopCertificateLinks(db, admin, audit, product, protection, whatsapp);
        var directory = new ClientDirectory(db, admin, audit);
        var clients = new CompanyService(db, admin, audit);
        var stamp = Guid.NewGuid().ToString("N")[..8];
        var client = await clients.AddClientAsync(new("Cliente fictício de envio " + stamp, null, "Endereço fictício", "", "principal@example.invalid"), ct);
        var outside = await clients.AddClientAsync(new("Outro cliente de teste " + stamp, null, "Endereço fictício", "", ""), ct);
        var contact = await directory.SaveContactAsync(null, new(client, "Contato fictício", null, "contato@example.invalid", "(31) 99999-0010", "E-mail"), ct);
        var unrelated = await directory.SaveContactAsync(null, new(outside, "Outro contato", null, "outro@example.invalid", "(31) 99999-0020", "E-mail"), ct);
        var day = WorkshopCertificateLinks.Today.AddDays(3);
        var order = await new WorkService(db, admin, audit, product).CreateAsync(new("Ordem fictícia de envio", client, admin.User.Id, day), ct);
        var source = new WorkEvent { CompanyId = admin.CompanyId, BranchId = admin.BranchId, OrderId = order, ActorId = admin.User.Id,
            OperationId = Guid.NewGuid(), Stage = "certificados", ResultVersion = 2, Created = DateTimeOffset.UtcNow };
        var issued = new IssuedStageDocument { CompanyId = admin.CompanyId, BranchId = admin.BranchId, OrderId = order, EventId = source.Id,
            AuthorId = admin.User.Id, Author = admin.User.Name, Kind = "certificado-manutencao", Name = "Certificado de manutenção",
            Content = PdfReport.Create("Certificado de teste", ["Dado reservado da emissão"]), Issued = DateTimeOffset.UtcNow };
        db.WorkEvents.Add(source);
        db.IssuedStageDocuments.Add(issued);
        await db.SaveChangesAsync(ct);
        var linkId = await links.SaveAsync(null, new(issued.Id, day, "Observação interna reservada"), ct);
        var options = await links.DeliveriesAsync(linkId, ct);
        Assert.Equal(new[] { Guid.Empty, contact }, options.Recipients.Select(row => row.Id));
        Assert.Empty(options.History);
        Assert.False(options.WhatsAppEnabled);
        Assert.Empty(options.WhatsAppRecipients);
        var consultation = await db.Audit.SingleAsync(row => row.EntityId == linkId && row.Action == "oficina.certificado_envio_consultar", ct);
        Assert.Equal(admin.User.Id, consultation.ActorId);
        Assert.Null(consultation.Detail);

        var input = new WorkshopCertificateDeliveryInput(Guid.NewGuid(), 1, Guid.Empty, 1);
        var phoneRequest = new WorkshopCertificateDeliveryInput(Guid.NewGuid(), 1, contact, 1, WorkshopCertificateLinks.WhatsApp);
        await Assert.ThrowsAsync<InvalidData>(() => links.QueueDeliveryAsync(linkId, phoneRequest, ct));
        settings[$"{branchSettings}:WhatsAppEnabled"] = "true";
        settings[$"{branchSettings}:WhatsAppEndpoint"] = "http://127.0.0.1:7396/whatsapp";
        settings[$"{branchSettings}:WhatsAppToken"] = "token-ficticio";
        Assert.Null(whatsapp.Webhook(admin.BranchId, development: false));
        Assert.NotNull(whatsapp.Webhook(admin.BranchId, development: true));
        var phone = Assert.Single((await links.DeliveriesAsync(linkId, ct)).WhatsAppRecipients);
        Assert.Equal((contact, "5531999990010"), (phone.Id, phone.Phone));
        await Assert.ThrowsAsync<InvalidData>(() => links.QueueDeliveryAsync(linkId, phoneRequest with { Recipient = unrelated }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => links.QueueDeliveryAsync(linkId, phoneRequest with { Recipient = Guid.Empty }, ct));
        var firstPhone = await links.QueueDeliveryAsync(linkId, phoneRequest, ct);
        Assert.Equal(firstPhone, await links.QueueDeliveryAsync(linkId, phoneRequest, ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => links.QueueDeliveryAsync(linkId, phoneRequest with { Channel = null }, ct));
        var phoneStorage = await db.WorkshopCertificateDeliveries.SingleAsync(row => row.Id == firstPhone, ct);
        Assert.Empty(phoneStorage.ProtectedEmail);
        Assert.DoesNotContain(phone.Phone, phoneStorage.ProtectedPhone);
        Assert.DoesNotContain(phone.Phone, (await JobAsync(firstPhone)).Payload);
        var masked = Assert.Single((await links.DeliveriesAsync(linkId, ct)).History);
        Assert.Equal(("••• 0010", WorkshopCertificateLinks.WhatsApp), (masked.Recipient, masked.Channel));

        await Assert.ThrowsAsync<InvalidData>(() => links.QueueDeliveryAsync(linkId, input with { Recipient = null }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => links.QueueDeliveryAsync(linkId, input with { Recipient = unrelated }, ct));
        var first = await links.QueueDeliveryAsync(linkId, input, ct);
        Assert.Equal(first, await links.QueueDeliveryAsync(linkId, input, ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => links.QueueDeliveryAsync(linkId, input with { Recipient = contact }, ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => links.QueueDeliveryAsync(linkId, input with { Operation = Guid.NewGuid() }, ct));
        var firstJob = await JobAsync(first);
        Assert.DoesNotContain("@example.invalid", firstJob.Payload);
        Assert.DoesNotContain("#acesso=", firstJob.Payload);
        var stored = await db.WorkshopCertificateDeliveries.SingleAsync(row => row.Id == first, ct);
        Assert.DoesNotContain("principal@example.invalid", stored.ProtectedEmail);
        var emailHistory = Assert.Single((await links.DeliveriesAsync(linkId, ct)).History, row => row.Id == first);
        Assert.Equal(("p•••@example.invalid", WorkshopCertificateLinks.Email), (emailHistory.Recipient, emailHistory.Channel));

        await links.RotateAsync(linkId, 1, ct);
        Assert.Null(await links.DeliverAsync(firstJob, "https://teste.example.invalid", false, NoTransport, ct));
        Assert.Null(await links.DeliverAsync(await JobAsync(firstPhone), "https://teste.example.invalid", false, NoTransport, ct));
        var contactRequest = new WorkshopCertificateDeliveryInput(Guid.NewGuid(), 2, contact, 1);
        var secondary = await links.QueueDeliveryAsync(linkId, contactRequest, ct);
        var pendingPhone = await links.QueueDeliveryAsync(linkId, phoneRequest with { Operation = Guid.NewGuid(), Version = 2 }, ct);
        await directory.SaveContactAsync(contact, new(client, "Contato fictício", null, "novo@example.invalid", "(31) 99999-0030", "E-mail", 1), ct);
        Assert.Null(await links.DeliverAsync(await JobAsync(secondary), "https://teste.example.invalid", false, NoTransport, ct));
        Assert.Null(await links.DeliverAsync(await JobAsync(pendingPhone), "https://teste.example.invalid", false, NoTransport, ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => links.QueueDeliveryAsync(linkId, contactRequest with { Operation = Guid.NewGuid() }, ct));

        var dispatch = await links.QueueDeliveryAsync(linkId, new(Guid.NewGuid(), 2, contact, 2), ct);
        var job = await JobAsync(dispatch);
        await Assert.ThrowsAsync<InvalidOperationException>(() => links.DeliverAsync(job, "http://teste.example.invalid", true, NoTransport, ct));
        var code = await links.AddressCodeAsync(linkId, ct);
        await Assert.ThrowsAsync<IOException>(() => links.DeliverAsync(job, "https://teste.example.invalid", false, (message, _) =>
        {
            Assert.Equal((dispatch, "novo@example.invalid", WorkshopCertificateLinks.Email), (message.Dispatch, message.Recipient, message.Channel));
            Assert.Contains($"https://teste.example.invalid/extintores/consultar-certificado#acesso={code}", message.Message);
            Assert.DoesNotContain("Observação interna", message.Message);
            Assert.DoesNotContain("Dado reservado", message.Message);
            throw new IOException("Falha fictícia de transporte.");
        }, ct));
        Assert.Null(Assert.Single((await links.DeliveriesAsync(linkId, ct)).History, row => row.Id == dispatch).Sent);

        var dispatchPhone = await links.QueueDeliveryAsync(linkId, phoneRequest with { Operation = Guid.NewGuid(), Version = 2, RecipientVersion = 2 }, ct);
        var phoneJob = await JobAsync(dispatchPhone);
        settings[$"{branchSettings}:WhatsAppEnabled"] = "false";
        await Assert.ThrowsAsync<AccessDenied>(() => links.DeliverAsync(phoneJob, "https://teste.example.invalid", false, NoTransport, ct));
        settings[$"{branchSettings}:WhatsAppEnabled"] = "true";
        await Assert.ThrowsAsync<IOException>(() => links.DeliverAsync(phoneJob, "https://teste.example.invalid", false, (message, _) =>
        {
            Assert.Equal((dispatchPhone, "5531999990030", WorkshopCertificateLinks.WhatsApp), (message.Dispatch, message.Recipient, message.Channel));
            Assert.Contains($"https://teste.example.invalid/extintores/consultar-certificado#acesso={code}", message.Message);
            Assert.DoesNotContain("Observação interna", message.Message);
            throw new IOException("Falha fictícia no provedor.");
        }, ct));

        var membership = await db.Memberships.SingleAsync(row => row.AccountId == admin.User.Id && row.CompanyId == admin.CompanyId
            && row.BranchId == admin.BranchId && row.Active, ct);
        membership.Permissions = membership.Permissions.Where(permission => permission != Permission.Clients).ToArray();
        membership.Version++;
        await db.SaveChangesAsync(ct);
        await Assert.ThrowsAsync<AccessDenied>(() => links.DeliverAsync(job, "https://teste.example.invalid", false, NoTransport, ct));

        var technician = await SignIn(db, "tecnico", admin.CompanyId, admin.BranchId);
        var restricted = new WorkshopCertificateLinks(db, technician, new(db, technician), product, protection);
        await Assert.ThrowsAsync<AccessDenied>(() => restricted.DeliveriesAsync(linkId, ct));
        await Assert.ThrowsAsync<AccessDenied>(() => restricted.QueueDeliveryAsync(linkId, input, ct));
        await transaction.RollbackAsync(ct);

        async Task<QueuedJob> JobAsync(Guid id)
        {
            var jobId = await db.WorkshopCertificateDeliveries.Where(row => row.Id == id).Select(row => row.JobId).SingleAsync(ct);
            return await db.Jobs.SingleAsync(row => row.Id == jobId, ct);
        }
        static Task NoTransport(WorkshopCertificateOutgoing message, CancellationToken ct) => throw new Xunit.Sdk.XunitException("O transporte não deveria ser chamado.");
    }
}
