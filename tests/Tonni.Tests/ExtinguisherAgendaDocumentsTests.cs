using System.Data;
using System.Text;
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
    public async Task ExtinguisherAgendaDocumentsPreservePdfAndRevalidateRecipientsAndFiscalOrigin()
    {
        var product = Products.Find("extintores")!;
        var options = TonniDb.UseTonniMySql(new DbContextOptionsBuilder<TonniDb>(),
            Environment.GetEnvironmentVariable("TONNI_TEST_BILLING_DATABASE")!).Options;
        await using var db = new TonniDb((DbContextOptions<TonniDb>)options, product);
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var keys = new EphemeralDataProtectionProvider();
        var technician = await SignIn(db, "tecnico");
        var admin = await SignIn(db, "admin", technician.CompanyId, technician.BranchId);
        var unit = admin.Unit;
        var sibling = admin.Units.First(item => item.CompanyId == unit.CompanyId && item.BranchId != unit.BranchId && item.Administrator);
        var audit = new AccessService(db, admin);
        var company = new CompanyService(db, admin, audit);
        var work = new WorkService(db, admin, audit, product);
        var directory = new ClientDirectory(db, admin, audit);
        var schedule = new ExtinguisherSchedule(db, admin, audit, work, product);
        var service = Documents(admin);
        var stamp = Guid.NewGuid().ToString("N")[..8];
        var title = "Recarga de extintores ficticia " + stamp;
        var client = await company.AddClientAsync(new("Cliente fictício " + stamp, null, "Rua de teste, 5", "", $"{stamp}@example.invalid"), ct);
        var other = await company.AddClientAsync(new("Outro cliente fictício " + stamp, null, "Outra rua", "", ""), ct);
        var contactInput = new ContactInput(client, "Contato fictício", null, $"contato-{stamp}@example.invalid", "(31) 99999-0000", ClientDirectory.WhatsApp);
        var contact = await directory.SaveContactAsync(null, contactInput, ct);
        var foreignContact = await directory.SaveContactAsync(null, contactInput with { ClientId = other, Name = "Outro contato" }, ct);
        var due = ExtinguisherBoard.Today.AddDays(4);
        var order = await work.CreateAsync(new(title, client, technician.User.Id, due), ct);
        var restricted = await work.CreateAsync(new("Ordem de outro responsável " + stamp, client, admin.User.Id, due), ct);
        var booking = new ExtinguisherAppointmentInput(Guid.NewGuid(), "Recarga", client, order, null, null, null, technician.User.Id,
            due, new TimeOnly(10, 30), 30, "Observação interna fictícia");
        var appointment = await schedule.SaveAsync(null, booking, ct);
        var restrictedAppointment = await schedule.SaveAsync(null, booking with { Operation = Guid.NewGuid(), OrderId = restricted, TechnicianId = admin.User.Id,
            Time = new TimeOnly(14, 0) }, ct);
        var open = await service.ReadAsync(appointment, ct);
        Assert.Equal(2, open.Email.Count);
        var phone = Assert.Single(open.WhatsApp);
        Assert.Equal(contact, phone.Id);
        Assert.Contains("10:30", open.Schedule);
        var pdf = await service.PdfAsync(appointment, ct);
        var text = Encoding.Latin1.GetString(pdf.Content);
        Assert.StartsWith("%PDF-", text);
        Assert.Contains(open.Code, pdf.Name);
        Assert.Contains(title, text);
        Assert.DoesNotContain("Observação interna fictícia", text);
        Assert.DoesNotContain("example.invalid", text);
        Assert.Single(await schedule.ListAsync(due, due, "Recarga", null, open.Code, 1, 25, ct, technician.User.Id));

        var request = Request(open, contact, phone.Version);
        var welcome = new Uri((await service.WhatsAppAsync(appointment, request, ct)).Url);
        Assert.Equal("wa.me", welcome.Host);
        Assert.Equal("/5531999990000", welcome.AbsolutePath);
        Assert.Contains("10:30", Uri.UnescapeDataString(welcome.Query));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => service.WhatsAppAsync(appointment, request with { Recipient = foreignContact }, ct));
        var queued = await service.QueueEmailAsync(appointment, request, ct);
        Assert.Equal(queued, await service.QueueEmailAsync(appointment, request, ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => service.QueueEmailAsync(appointment, request with { Operation = Guid.NewGuid() }, ct));
        Assert.Equal("Na fila", Assert.Single((await service.ReadAsync(appointment, ct)).Deliveries).Status);

        await schedule.SaveAsync(appointment, booking with { Version = open.AppointmentVersion, Time = new TimeOnly(11, 15) }, ct);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => service.WhatsAppAsync(appointment, request, ct));
        var oldJob = await Job(queued);
        Assert.Null(await service.DeliverAsync(oldJob, (_, _) => throw new InvalidOperationException("Envio obsoleto."), ct));
        oldJob.Done = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);
        var updated = await service.ReadAsync(appointment, ct);
        Assert.Contains("11:15", updated.Schedule);
        Assert.Equal("Desatualizado", Assert.Single(updated.Deliveries).Status);
        var next = Request(updated, contact, phone.Version);
        var delivery = await service.QueueEmailAsync(appointment, next, ct);
        var scheduledPdf = await service.PdfAsync(appointment, ct);
        var outgoing = new List<WorkshopDocumentEmail>();
        var newJob = await Job(delivery);
        Assert.Equal(delivery, await service.DeliverAsync(newJob, (mail, _) => { outgoing.Add(mail); return Task.CompletedTask; }, ct));
        Assert.Equal(delivery, await service.DeliverAsync(newJob, (_, _) => throw new InvalidOperationException("Envio duplicado."), ct));
        Assert.Equal(scheduledPdf.Content, Assert.Single(outgoing).Content);
        Assert.Equal(contactInput.Email, outgoing[0].Recipient);

        var clinical = await SignIn(db, "tecnico", unit.CompanyId, unit.BranchId);
        var limited = Documents(clinical);
        Assert.Empty((await limited.ReadAsync(appointment, ct)).Email);
        await Assert.ThrowsAsync<AccessDenied>(() => limited.QueueEmailAsync(appointment, next, ct));
        await Assert.ThrowsAsync<MissingRecord>(() => limited.PdfAsync(restrictedAppointment, ct));
        var wrongScope = Documents(await SignIn(db, "admin", sibling.CompanyId, sibling.BranchId));
        await Assert.ThrowsAsync<MissingRecord>(() => wrongScope.ReadAsync(appointment, ct));

        admin = await SignIn(db, "admin", unit.CompanyId, unit.BranchId);
        audit = new AccessService(db, admin);
        var fiscal = new FiscalDocuments(db, admin, audit, product);
        var billing = Event("cobranca");
        db.WorkEvents.AddRange(billing, Event("recargas"));
        var charge = new WorkshopReceivable { CompanyId = unit.CompanyId, BranchId = unit.BranchId, ClientUnitId = client,
            OrderId = order, BillingEventId = billing.Id, ClientName = stamp, Description = title, IssuedOn = due, DueOn = due, Amount = 100 };
        db.WorkshopReceivables.Add(charge);
        await db.SaveChangesAsync(ct);
        var control = new ExtinguisherSchedule(db, admin, audit, new(db, admin, audit, product), product);
        var complete = await control.GetAsync(appointment, ct);
        Assert.True(complete.Completed);
        Assert.Equal(charge.Id, (await fiscal.WorkshopAgendaChargesAsync([complete], ct))[order]);
        charge.CancelledAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);
        Assert.Empty(await fiscal.WorkshopAgendaChargesAsync([complete], ct));
        await tx.RollbackAsync(ct);

        ExtinguisherAgendaDocuments Documents(Access actor) => new(db, actor, new(db, actor), product, keys);
        static ExtinguisherAgendaContactInput Request(ExtinguisherAgendaReview item, Guid recipient, int revision) =>
            new(Guid.NewGuid(), recipient, revision, item.AppointmentVersion, item.OrderVersion, item.ClientVersion, item.UnitVersion);
        async Task<QueuedJob> Job(Guid id)
        {
            var item = await db.ExtinguisherAgendaDeliveries.SingleAsync(row => row.Id == id, ct);
            return await db.Jobs.SingleAsync(row => row.Id == item.JobId, ct);
        }
        WorkEvent Event(string stage) => new() { CompanyId = unit.CompanyId, BranchId = unit.BranchId, OrderId = order,
            ActorId = admin.User.Id, Stage = stage, OperationId = Guid.NewGuid(), Created = DateTimeOffset.UtcNow };
    }
}
