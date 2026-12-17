using System.Data;
using System.Text;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Tonni.Application;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task WaterOrderAgendaKeepsDueDateCountsFilteredOrdersAndRespectsAssignment()
    {
        var product = Products.Find("agua-e-gas")!;
        await using var db = Open(product.Slug);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var technician = await SignIn(db, "tecnico");
        var admin = await SignIn(db, "admin", technician.CompanyId, technician.BranchId);
        var audit = new AccessService(db, admin);
        var work = new WorkService(db, admin, audit, product);
        var agenda = new WaterOrderAgenda(db, admin, audit, product, work);
        var tag = Guid.NewGuid().ToString("N")[..8];
        var client = await new CompanyService(db, admin, audit).AddClientAsync(new("Cliente agenda " + tag, null, "Rua fictícia, 20", "", ""), ct);
        var day = WaterPricing.Today.AddDays(4);
        var due = day.AddDays(4);
        var appointment = new WaterAppointmentInput(day, new TimeOnly(21, 30));
        var assigned = new NewWork("Instalação " + tag, client, technician.User.Id, due, WaterAppointment: appointment);
        await Assert.ThrowsAsync<InvalidData>(() => work.CreateAsync(assigned with { WaterAppointment = appointment with { Time = null } }, ct));

        var order = await work.CreateAsync(assigned, ct);
        var old = await work.CreateAsync(assigned with { Title = "Sem horário " + tag, Assigned = null, WaterAppointment = null }, ct);
        var filter = new WaterAgendaFilter(tag, WaterOrderAgenda.Scheduled, day, day, false);
        var result = await agenda.ReadAsync(filter, ct);
        Assert.Equal(1, result.Total);
        var scheduled = Assert.Single(result.Rows);
        Assert.Equal((order, due, day.AddDays(1), new TimeOnly(0, 30)), (scheduled.Id, scheduled.Due,
            DateOnly.FromDateTime(scheduled.ScheduledAt!.Value.UtcDateTime), TimeOnly.FromDateTime(scheduled.ScheduledAt.Value.UtcDateTime)));
        Assert.False(scheduled.FiscalAvailable);
        Assert.Equal(order, Assert.Single((await agenda.ReadAsync(filter with { Search = scheduled.Code }, ct)).Rows).Id);
        Assert.Equal(0, (await agenda.ReadAsync(filter with { Start = day.AddDays(1), End = day.AddDays(1) }, ct)).Total);
        Assert.Equal(old, Assert.Single((await agenda.ReadAsync(new(tag, WaterOrderAgenda.Unscheduled, null, null, false), ct)).Rows).Id);
        await Assert.ThrowsAsync<InvalidData>(() => agenda.ReadAsync(filter with { Start = due, End = day }, ct));

        var edit = new EditWork(assigned.Title, client, technician.User.Id, due, 1);
        await work.EditAsync(order, edit, ct);
        Assert.Equal(scheduled.ScheduledAt, Assert.Single((await agenda.ReadAsync(filter, ct)).Rows).ScheduledAt);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => work.EditAsync(order, edit with { WaterAppointment = appointment }, ct));

        technician = await SignIn(db, "tecnico", admin.CompanyId, admin.BranchId);
        var technicianAudit = new AccessService(db, technician);
        var technicianWork = new WorkService(db, technician, technicianAudit, product);
        var technicianAgenda = new WaterOrderAgenda(db, technician, technicianAudit, product, technicianWork);
        Assert.Equal(order, Assert.Single((await technicianAgenda.ReadAsync(new(tag, null, null, null, false), ct)).Rows).Id);
        await Assert.ThrowsAsync<MissingRecord>(() => technicianAgenda.DocumentAsync(old, ct));
        var pdf = await technicianAgenda.DocumentAsync(order, ct);
        var content = Encoding.Latin1.GetString(pdf.Content);
        Assert.Contains("21:30", content);
        Assert.Contains(scheduled.Code, content);

        var alternate = Assert.Single(admin.Units.Where(unit => unit.CompanyId == admin.CompanyId && unit.BranchId != admin.BranchId).Take(1));
        var branchAccess = await SignIn(db, "admin", alternate.CompanyId, alternate.BranchId);
        var branchAudit = new AccessService(db, branchAccess);
        var otherAgenda = new WaterOrderAgenda(db, branchAccess, branchAudit, product, new(db, branchAccess, branchAudit, product));
        Assert.Equal(0, (await otherAgenda.ReadAsync(filter, ct)).Total);
        await Assert.ThrowsAsync<MissingRecord>(() => otherAgenda.DocumentAsync(order, ct));

        await SignIn(db, "admin", admin.CompanyId, admin.BranchId);
        await work.EditAsync(order, edit with { Version = 2, WaterAppointment = new(null, null) }, ct);
        Assert.Empty((await agenda.ReadAsync(filter, ct)).Rows);
        await work.SetArchivedAsync(old, true, 1, ct);
        var archived = Assert.Single((await agenda.ReadAsync(new(tag, null, null, null, true), ct)).Rows);
        Assert.Equal((old, WaterOrderAgenda.Archived, false), (archived.Id, archived.State, archived.Editable));
        Assert.Equal(1, await db.Audit.CountAsync(row => row.EntityId == order && row.Action == "agua.ordem_agendar", ct));
        Assert.Equal(1, await db.Audit.CountAsync(row => row.EntityId == order && row.Action == "agua.ordem_cancelar_agendamento", ct));
        Assert.Equal(1, await db.Audit.CountAsync(row => row.EntityId == order && row.Action == "agua.ordem_pdf", ct));
        await transaction.RollbackAsync(ct);
    }

    [Fact]
    public async Task WaterOrderAgendaSharesPdfThroughWaterChannelsAndBlocksArchivedLinks()
    {
        var product = Products.Find("agua-e-gas")!;
        await using var db = Open(product.Slug);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var admin = await SignIn(db, "admin");
        var audit = new AccessService(db, admin);
        var work = new WorkService(db, admin, audit, product);
        var agenda = new WaterOrderAgenda(db, admin, audit, product, work);
        var tag = Guid.NewGuid().ToString("N")[..8];
        var client = await new CompanyService(db, admin, audit).AddClientAsync(new("Cliente de envio " + tag, null, "Rua fictícia, 21", "", "agenda@example.invalid"), ct);
        var phone = await new ClientDirectory(db, admin, audit).SaveContactAsync(null,
            new(client, "Contato de teste", null, "", "(31) 99999-0010", "Telefone"), ct);
        var order = await work.CreateAsync(new("Entrega agendada " + tag, client, null, WaterPricing.Today), ct);
        var config = new ConfigurationBuilder().AddInMemoryCollection().Build();
        var channels = new WaterDocumentChannels(config);
        var protection = new EphemeralDataProtectionProvider();
        var delivery = new WaterDocumentDeliveries(db, admin, audit, product, protection, channels);
        var anonymous = new Access();
        var portal = new WaterDocumentDeliveries(db, anonymous, new(db, anonymous), product, protection, channels);
        var expected = await agenda.DocumentAsync(order, ct);
        Assert.True((await delivery.PanelAsync(WaterDocumentDeliveries.Order, order, ct)).Issued);
        var email = new WaterDocumentDeliveryInput(Guid.NewGuid(), 1, Guid.Empty, 1, WaterDocumentDeliveries.Email);
        var whatsapp = new WaterDocumentDeliveryInput(Guid.NewGuid(), 1, phone, 1, WaterDocumentDeliveries.WhatsApp);
        await Assert.ThrowsAsync<InvalidData>(() => delivery.QueueAsync(WaterDocumentDeliveries.Order, order, whatsapp, ct));
        config[$"Tonni:WaterDocuments:Branches:{admin.BranchId:N}:WhatsAppEnabled"] = "true";
        Assert.Equal(phone, Assert.Single((await delivery.PanelAsync(WaterDocumentDeliveries.Order, order, ct)).Phones).Id);

        var emailJob = await delivery.QueueAsync(WaterDocumentDeliveries.Order, order, email, ct);
        Assert.Equal(emailJob, await delivery.QueueAsync(WaterDocumentDeliveries.Order, order, email, ct));
        var whatsappJob = await delivery.QueueAsync(WaterDocumentDeliveries.Order, order, whatsapp, ct);
        var link = await CaptureAsync(emailJob, WaterDocumentDeliveries.Email, "agenda@example.invalid");
        Assert.NotEqual(link, await CaptureAsync(whatsappJob, WaterDocumentDeliveries.WhatsApp, "5531999990010"));
        var outgoing = await db.WaterDocumentDeliveries.AsNoTracking().SingleAsync(row => row.Id == emailJob, ct);
        var protector = protection.CreateProtector("Tonni.AguaGas.Documento.Envio.v1")
            .CreateProtector($"{outgoing.CompanyId:D}/{outgoing.BranchId:D}/{outgoing.Id:D}").CreateProtector("pdf");
        Assert.Equal(expected.Content, protector.Unprotect(outgoing.ProtectedPdf));
        await Assert.ThrowsAsync<MissingRecord>(() => portal.DownloadAsync(link, ct));
        await work.SetArchivedAsync(order, true, 1, ct);
        await Assert.ThrowsAsync<MissingRecord>(() => portal.DownloadAsync(link, ct));
        Assert.False((await delivery.PanelAsync(WaterDocumentDeliveries.Order, order, ct)).Issued);
        Assert.Null(await delivery.DeliverAsync(await db.Jobs.SingleAsync(row => row.Id == emailJob, ct),
            "https://teste.example.invalid", false, (_, _) => throw new InvalidOperationException("Envio inesperado"), ct));
        Assert.Equal("Na fila", (await delivery.PanelAsync(WaterDocumentDeliveries.Order, order, ct)).History.Single(row => row.Id == whatsappJob).Status);
        await transaction.RollbackAsync(ct);

        async Task<string> CaptureAsync(Guid id, string channel, string address)
        {
            string? token = null;
            var job = await db.Jobs.SingleAsync(row => row.Id == id, ct);
            await Assert.ThrowsAsync<IOException>(() => delivery.DeliverAsync(job, "https://teste.example.invalid", false, (message, _) =>
            {
                Assert.Equal((channel, address), (message.Channel, message.Address));
                token = message.Body.Split("#acesso=")[1].Trim();
                Assert.DoesNotContain(tag, message.Body);
                throw new IOException("Falha fictícia para reter o envio na fila.");
            }, ct));
            return Assert.IsType<string>(token);
        }
    }
}
