using System.Data;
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
    public async Task WorkshopCertificateSharesIssuedPdfAndInvalidatesOldCodes()
    {
        var product = Products.Find("extintores")!;
        await using var db = Open(product.Slug);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var admin = await SignIn(db, "admin");
        var audit = new AccessService(db, admin);
        var company = new CompanyService(db, admin, audit);
        var protection = new EphemeralDataProtectionProvider();
        var links = Service(admin);
        var stamp = Guid.NewGuid().ToString("N")[..8];
        var customer = "Cliente fictício de certificados " + stamp;
        var client = await company.AddClientAsync(new(customer, null, "Endereço fictício", "", ""), ct);
        var day = WorkshopCertificateLinks.Today.AddDays(7);
        var work = new WorkService(db, admin, audit, product);
        var order = await work.CreateAsync(new("Ordem fictícia de certificados", client, admin.User.Id, day), ct);
        var certificate = await AddDocument("certificados", "certificado-manutencao", "Certificado de manutenção");
        var delivery = await AddDocument("expedicao", "comprovante-entrega", "Comprovante de entrega");
        var unsupported = await AddDocument("cobranca", "recibo-interno", "Documento interno");
        var choices = await links.ChoicesAsync(certificate.Id, ct);
        Assert.Contains(choices, row => row.Id == certificate.Id);
        Assert.Contains(choices, row => row.Id == delivery.Id);
        Assert.DoesNotContain(choices, row => row.Id == unsupported.Id);

        var input = new WorkshopCertificateInput(certificate.Id, day, "Observação administrativa reservada");
        await Assert.ThrowsAsync<InvalidData>(() => links.SaveAsync(null, input with { ExpiresOn = WorkshopCertificateLinks.Today.AddDays(-1) }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => links.SaveAsync(null, input with { Document = unsupported.Id }, ct));
        var id = await links.SaveAsync(null, input, ct);
        Assert.Equal(id, await links.SaveAsync(null, input, ct));
        Assert.Equal(id, await links.ForDocumentAsync(certificate.Id, ct));
        Assert.DoesNotContain(await links.ChoicesAsync(certificate.Id, ct), row => row.Id == certificate.Id);
        var detail = await links.ReadAsync(id, ct);
        Assert.Equal(RecordCode.Format(detail.Number, WorkshopCertificateLinks.Prefix), detail.Code);
        Assert.Equal(id, Assert.Single((await links.ListAsync(customer, WorkshopCertificateLinks.Active, 1, ct)).Rows).Id);
        var code = await links.AddressCodeAsync(id, ct);
        var stored = await db.WorkshopCertificateLinks.SingleAsync(row => row.Id == id, ct);
        Assert.Equal(AccessService.Hash(code), stored.SecretHash);
        Assert.DoesNotContain(code, stored.ProtectedSecret);
        var anonymous = Service(new Access());
        await Assert.ThrowsAsync<MissingRecord>(() => anonymous.OpenAsync(detail.Code, ct));
        var opened = await anonymous.OpenAsync(code, ct);
        Assert.Equal((detail.Code, customer, "Certificado de manutenção"), (opened.Code, opened.Client, opened.Label));
        Assert.Equal(certificate.Content, (await anonymous.DownloadAsync(code, ct)).Content);
        Assert.Equal(1, (await links.ReadAsync(id, ct)).AccessCount);
        Assert.DoesNotContain(input.Observation!, System.Text.Json.JsonSerializer.Serialize(opened));

        await Assert.ThrowsAsync<InvalidData>(() => links.SaveAsync(id, input with { Document = delivery.Id, Version = 1 }, ct));
        await links.SaveAsync(id, input with { ExpiresOn = day.AddDays(2), Version = 1 }, ct);
        Assert.Equal(code, await links.AddressCodeAsync(id, ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => links.RotateAsync(id, 1, ct));
        await links.RotateAsync(id, 2, ct);
        var rotated = await links.AddressCodeAsync(id, ct);
        Assert.NotEqual(code, rotated);
        await Assert.ThrowsAsync<MissingRecord>(() => anonymous.DownloadAsync(code, ct));
        Assert.Equal(certificate.Content, (await anonymous.DownloadAsync(rotated, ct)).Content);

        var localClient = await db.ClientUnits.SingleAsync(row => row.Id == client, ct);
        await company.SetClientActiveAsync(client, false, localClient.Version, ct);
        Assert.Equal(WorkshopCertificateLinks.Unavailable, (await links.ReadAsync(id, ct)).Status);
        await Assert.ThrowsAsync<MissingRecord>(() => anonymous.DownloadAsync(rotated, ct));
        await company.SetClientActiveAsync(client, true, localClient.Version, ct);
        await links.SetRevokedAsync(id, 3, ct);
        await Assert.ThrowsAsync<MissingRecord>(() => anonymous.DownloadAsync(rotated, ct));
        Assert.Equal(id, Assert.Single((await links.ListAsync(detail.Code, WorkshopCertificateLinks.Revoked, 1, ct)).Rows).Id);
        await links.SaveAsync(id, input with { Version = 4 }, ct);
        var restored = await links.AddressCodeAsync(id, ct);
        Assert.NotEqual(rotated, restored);
        Assert.Equal(certificate.Content, (await anonymous.DownloadAsync(restored, ct)).Content);
        stored.ExpiresOn = WorkshopCertificateLinks.Today.AddDays(-1);
        await db.SaveChangesAsync(ct);
        Assert.Equal(WorkshopCertificateLinks.Expired, (await links.ReadAsync(id, ct)).Status);
        await Assert.ThrowsAsync<MissingRecord>(() => anonymous.DownloadAsync(restored, ct));

        var reads = await db.Audit.AsNoTracking().Where(row => row.EntityId == id && row.Action == "oficina.certificado_link_baixar").ToArrayAsync(ct);
        Assert.Equal(3, reads.Length);
        Assert.All(reads, row => Assert.Equal(Guid.Empty, row.ActorId));

        var deliveryLink = await links.SaveAsync(null, input with { Document = delivery.Id }, ct);
        var deliveryCode = await links.AddressCodeAsync(deliveryLink, ct);
        Assert.Equal(delivery.Name, (await anonymous.OpenAsync(deliveryCode, ct)).Label);
        var delivered = await anonymous.DownloadAsync(deliveryCode, ct);
        Assert.Equal(delivery.Content, delivered.Content);
        Assert.EndsWith("-comprovante-entrega.pdf", delivered.Name);
        var orderVersion = (await work.GetAsync(order, false, ct)).Order.Version;
        await work.SetArchivedAsync(order, true, orderVersion, ct);
        Assert.Equal(WorkshopCertificateLinks.Unavailable, (await links.ReadAsync(deliveryLink, ct)).Status);
        await Assert.ThrowsAsync<MissingRecord>(() => anonymous.DownloadAsync(deliveryCode, ct));

        var other = await db.Memberships.AsNoTracking().FirstAsync(row => row.AccountId == admin.User.Id && row.Active && row.BranchId != admin.BranchId, ct);
        var outside = Service(await SignIn(db, "admin", other.CompanyId, other.BranchId));
        await Assert.ThrowsAsync<MissingRecord>(() => outside.ReadAsync(id, ct));
        await Assert.ThrowsAsync<MissingRecord>(() => outside.AddressCodeAsync(id, ct));
        var technician = Service(await SignIn(db, "tecnico", admin.CompanyId, admin.BranchId));
        await Assert.ThrowsAsync<AccessDenied>(() => technician.ListAsync(null, null, 1, ct));
        await transaction.RollbackAsync(ct);

        WorkshopCertificateLinks Service(Access actor) => new(db, actor, new AccessService(db, actor), product, protection);

        async Task<IssuedStageDocument> AddDocument(string stage, string kind, string name)
        {
            var eventRow = new WorkEvent { CompanyId = admin.CompanyId, BranchId = admin.BranchId, OrderId = order, ActorId = admin.User.Id,
                OperationId = Guid.NewGuid(), Stage = stage, ResultVersion = 2, Created = DateTimeOffset.UtcNow };
            var document = new IssuedStageDocument { CompanyId = admin.CompanyId, BranchId = admin.BranchId, OrderId = order,
                EventId = eventRow.Id, AuthorId = admin.User.Id, Author = admin.User.Name, Kind = kind, Name = name,
                Content = PdfReport.Create(name, ["Dados fictícios de " + stamp]), Issued = DateTimeOffset.UtcNow };
            db.WorkEvents.Add(eventRow);
            db.IssuedStageDocuments.Add(document);
            await db.SaveChangesAsync(ct);
            return document;
        }
    }
}
