using System.Data;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    private static readonly byte[] RentalReminderImage = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+jP1sAAAAASUVORK5CYII=");

    [Fact]
    public async Task RentalReminderKeepsItsDocumentAndShowsTheDueNoticeOnlyInItsBranch()
    {
        var product = Products.Find("locacao")!;
        await using var db = Open(product.Slug);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var access = await SignIn(db, "admin");
        var audit = new AccessService(db, access);
        var channels = new RentalReminderChannels(_ => false, _ => null);
        var reminders = new RentalReminders(db, access, audit, product, channels, new(null, 0, false));
        var clients = new CompanyService(db, access, audit);
        var work = new WorkService(db, access, audit, product);
        var notices = new AccountNotices(db, access, work, reminders);
        var marker = "QA-LEMBRETE-" + Guid.NewGuid().ToString("N")[..8];
        var client = await clients.AddClientAsync(new(marker, null, "Endereço fictício", "Contato fictício", "cliente@tonni.test"), ct);
        var another = await clients.AddClientAsync(new(marker + "-outro", null, "Endereço fictício", "Contato fictício", "outro@tonni.test"), ct);
        var due = DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(-3)).AddMinutes(-2);
        var day = DateOnly.FromDateTime(due.DateTime);
        var time = new TimeOnly(due.Hour, due.Minute);
        var order = await work.CreateAsync(new(marker, client, null, day.AddDays(2)), ct);
        var input = new RentalReminderInput(Guid.NewGuid(), 0, marker, "Revisar documento da locação fictícia.", day, time, RentalReminders.Panel,
            OrderId: order, FileKind: "Outro documento");
        var preview = await reminders.PreviewAsync(null, input, true, ct);
        Assert.Equal(client, preview.Client);
        Assert.Empty((await reminders.ListAsync(marker, null, client, order, 1, ct)).Rows);
        Upload Image(string name) => new(name, new MemoryStream(RentalReminderImage), RentalReminderImage.Length);
        await Assert.ThrowsAsync<InvalidData>(() => reminders.SaveAsync(null, input, Image("evidencia.pdf"), ct));
        var id = await reminders.SaveAsync(null, input, Image("evidencia.png"), ct);
        Assert.Equal(id, await reminders.SaveAsync(null, input, Image("evidencia.png"), ct));
        var detail = await reminders.GetAsync(id, ct);
        Assert.Equal(RentalReminders.Ready, detail.Row.Status);
        var reminderSequence = await db.RentalReminders.Where(row => row.Id == id).Select(row => row.SequenceNumber).SingleAsync(ct);
        Assert.Equal(RecordCode.Format(reminderSequence, "LM"), detail.Row.Number);
        var attachment = Assert.Single((await reminders.LibraryAsync(marker, client, order, false, 1, ct)).Rows);
        Assert.Equal(detail.Attachment, attachment.Id);
        Assert.Equal(RentalReminderImage, (await reminders.DownloadAsync(attachment.Id, ct)).Bytes);
        Assert.Contains((await reminders.OptionsAsync(null, order, null, ct)).Documents, row => row.Id == attachment.Id);
        var document = await reminders.AttachmentAsync(attachment.Id, ct);
        await Assert.ThrowsAsync<InvalidData>(() => reminders.ArchiveAttachmentAsync(attachment.Id, document.Version, false, ct));
        var currentOrder = (await work.GetAsync(order, false, ct)).Order;
        await Assert.ThrowsAsync<InvalidData>(() => work.EditAsync(order, new(marker, another, null, day.AddDays(2), currentOrder.Version), ct));
        Assert.Contains(await notices.ListAsync("nao-lidas", ct), notice => notice.Id == id && notice.Kind == "lembrete-locacao");
        await notices.MarkAsync("lembrete-locacao", id, ct);
        Assert.Contains(await notices.ListAsync("lidas", ct), notice => notice.Id == id && notice.Read);

        var otherBranch = access.Units.First(row => row.CompanyId == access.CompanyId && row.BranchId != access.BranchId);
        try
        {
            var other = await SignIn(db, "admin", otherBranch.CompanyId, otherBranch.BranchId);
            var otherReminders = new RentalReminders(db, other, new(db, other), product, channels);
            Assert.Empty((await otherReminders.ListAsync(marker, null, null, null, 1, ct)).Rows);
            await Assert.ThrowsAsync<MissingRecord>(() => otherReminders.GetAsync(id, ct));
            await Assert.ThrowsAsync<MissingRecord>(() => otherReminders.DownloadAsync(attachment.Id, ct));
        }
        finally
        {
            await audit.ResolveLocalAsync(access.User.Id, true, access.CompanyId, access.BranchId, ct);
        }

        await reminders.ChangeAsync(id, detail.Row.Version, true, ct);
        Assert.Equal(RentalReminders.Done, (await reminders.GetAsync(id, ct)).Row.Status);
        Assert.DoesNotContain(await notices.ListAsync(null, ct), notice => notice.Id == id);
        await reminders.ArchiveAttachmentAsync(attachment.Id, document.Version, false, ct);
        Assert.True(Assert.Single((await reminders.LibraryAsync(marker, client, order, true, 1, ct)).Rows).Archived);
    }

    [Fact]
    public async Task RentalReminderOnlySendsTheCurrentScheduleToTheVerifiedContact()
    {
        var product = Products.Find("locacao")!;
        await using var db = Open(product.Slug);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var access = await SignIn(db, "admin");
        var audit = new AccessService(db, access);
        var branch = access.BranchId;
        var channels = new RentalReminderChannels(id => id == branch,
            id => id == branch ? new(new Uri("https://mensagens.tonni.test/"), "token-ficticio") : null);
        var reminders = new RentalReminders(db, access, audit, product, channels);
        var companies = new CompanyService(db, access, audit);
        var directory = new ClientDirectory(db, access, audit);
        var marker = "QA-ENVIO-" + Guid.NewGuid().ToString("N")[..8];
        var client = await companies.AddClientAsync(new(marker, null, "Endereço fictício", "Contato fictício", "cliente@tonni.test"), ct);
        var info = new ContactInput(client, "Contato fictício", null, "contato@tonni.test", "31912345678", null);
        var contact = await directory.SaveContactAsync(null, info, ct);
        var due = DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(-3)).AddMinutes(-2);
        var email = new RentalReminderInput(Guid.NewGuid(), 0, marker, "Mensagem fictícia de renovação.",
            DateOnly.FromDateTime(due.DateTime), new TimeOnly(due.Hour, due.Minute), RentalReminders.Email, ClientId: client, ContactId: contact);
        var id = await reminders.SaveAsync(null, email, null, ct);
        async Task<QueuedJob> Job()
        {
            var queued = await db.RentalReminders.Where(row => row.Id == id).Select(row => row.JobId).SingleAsync(ct);
            return await db.Jobs.AsNoTracking().SingleAsync(job => job.Id == queued, ct);
        }
        var obsolete = await Job();
        Assert.Equal(ClimateAgenda.At(email.Day, email.Time), obsolete.Available);
        var draft = await reminders.GetAsync(id, ct);
        var replacement = email with { Version = draft.Row.Version, Channel = RentalReminders.WhatsApp };
        await reminders.SaveAsync(id, replacement, null, ct);
        var current = await Job();
        var sent = new List<RentalOutgoingReminder>();
        Task Capture(RentalOutgoingReminder message, CancellationToken _)
        {
            sent.Add(message);
            return Task.CompletedTask;
        }
        Assert.Null(await reminders.DeliverAsync(obsolete, Capture, ct));
        Assert.Empty(sent);
        await directory.SaveContactAsync(contact, info with { Phone = "31987654321", Version = 1 }, ct);
        await Assert.ThrowsAsync<InvalidData>(() => reminders.DeliverAsync(current, Capture, ct));
        Assert.Empty(sent);
        var revised = await reminders.GetAsync(id, ct);
        await reminders.SaveAsync(id, replacement with { Version = revised.Row.Version }, null, ct);
        current = await Job();
        Assert.Equal(id, await reminders.DeliverAsync(current, Capture, ct));
        Assert.Null(await reminders.DeliverAsync(current, Capture, ct));
        var message = Assert.Single(sent);
        Assert.Equal("5531987654321", message.Recipient);
        Assert.Equal(email.Note, message.Message);
        Assert.Equal(current.Id, message.Dispatch);
        Assert.Equal(RentalReminders.Sent, (await reminders.GetAsync(id, ct)).Row.Status);
        var sentDetail = await reminders.GetAsync(id, ct);
        Assert.Contains(sentDetail.History, entry => entry.Action == "Envio confirmado");
        await reminders.ChangeAsync(id, sentDetail.Row.Version, true, ct);
        var sentHistory = await reminders.DirectoryAsync(new(marker, RentalReminders.SentHistory, client, null, Channel: RentalReminders.WhatsApp), ct);
        Assert.Equal(new(1, 1, 0, 0), sentHistory.Counts);
        Assert.Equal(RentalReminders.Done, Assert.Single(sentHistory.Rows).Status);
        Assert.Contains((await reminders.GetAsync(id, ct)).History, entry => entry.Action == "Lembrete concluído");
    }

    [Fact]
    public async Task RentalReminderDirectoryCountsOnlyVisibleRowsAndTracksTheCurrentQueue()
    {
        var product = Products.Find("locacao")!;
        await using var db = Open(product.Slug);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var technicianId = (await SignIn(db, "tecnico")).User.Id;
        var access = await SignIn(db, "admin");
        var audit = new AccessService(db, access);
        var company = new CompanyService(db, access, audit);
        var work = new WorkService(db, access, audit, product);
        var channels = new RentalReminderChannels(id => id == access.BranchId, _ => null);
        var reminders = new RentalReminders(db, access, audit, product, channels);
        var marker = "QA-AVISOS-" + Guid.NewGuid().ToString("N")[..8];
        var client = await company.AddClientAsync(new(marker, null, "Endereço fictício", "Contato fictício", "avisos@example.invalid"), ct);
        var today = RentalAvailability.Today;
        var yesterday = today.AddDays(-1);
        if (!await db.Memberships.AnyAsync(row => row.CompanyId == access.CompanyId && row.BranchId == access.BranchId && row.AccountId == technicianId, ct))
        {
            db.Memberships.Add(new() { CompanyId = access.CompanyId, BranchId = access.BranchId, AccountId = technicianId,
                Role = Roles.Technician, Permissions = [Permission.Operations] });
            await db.SaveChangesAsync(ct);
        }
        var order = await work.CreateAsync(new(marker, client, technicianId, today.AddDays(2)), ct);
        var panel = Input("Painel", yesterday, RentalReminders.Panel) with { OrderId = order };
        var panelId = await reminders.SaveAsync(null, panel, null, ct);
        var failed = Input("Falha", today, RentalReminders.Email);
        var failedId = await reminders.SaveAsync(null, failed, null, ct);
        var cancelled = await reminders.SaveAsync(null, Input("Cancelado", today, RentalReminders.Email), null, ct);
        await reminders.ChangeAsync(cancelled, 1, false, ct);

        var entity = await db.RentalReminders.SingleAsync(row => row.Id == failedId, ct);
        var scheduled = await db.Jobs.AsNoTracking().SingleAsync(row => row.Id == entity.JobId, ct);
        var failedJob = new QueuedJob
        {
            CompanyId = scheduled.CompanyId, BranchId = scheduled.BranchId, Kind = scheduled.Kind, Payload = scheduled.Payload,
            Available = scheduled.Available, Failed = DateTimeOffset.UtcNow, Attempts = 6, LastError = "RetornoFicticio"
        };
        db.Jobs.Add(failedJob);
        entity.JobId = failedJob.Id;
        await db.SaveChangesAsync(ct);

        var directoryFilter = new RentalReminderFilter(marker, null, client, null);
        var all = await reminders.DirectoryAsync(directoryFilter, ct);
        Assert.Equal(new(3, 0, 1, 1), all.Counts);
        var panelDay = await reminders.DirectoryAsync(directoryFilter with { From = yesterday, To = yesterday, Channel = RentalReminders.Panel }, ct);
        Assert.Equal(new(1, 0, 1, 0), panelDay.Counts);
        Assert.Equal(panelId, Assert.Single(panelDay.Rows).Id);
        Assert.Equal(RentalReminders.Ready, panelDay.Rows[0].Status);
        var emails = await reminders.DirectoryAsync(directoryFilter with { From = today, To = today, Channel = RentalReminders.Email,
            Status = RentalReminders.HistoryFilter }, ct);
        Assert.Equal(new(2, 0, 0, 1), emails.Counts);
        Assert.Equal(2, emails.Rows.Count);
        var failure = await reminders.GetAsync(failedId, ct);
        Assert.Equal(RentalReminders.Failed, failure.Row.Status);
        Assert.Equal(6, failure.Delivery!.Attempts);
        Assert.NotNull(failure.Delivery.FailedAt);
        Assert.Null(failure.Delivery.NextAttempt);
        await Assert.ThrowsAsync<InvalidData>(() => reminders.DirectoryAsync(directoryFilter with { From = today, To = yesterday }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => reminders.ListAsync(directoryFilter with { Channel = "inválido" }, ct));

        await reminders.SaveAsync(failedId, failed with { Day = today.AddDays(1), Version = failure.Row.Version }, null, ct);
        var after = await reminders.DirectoryAsync(directoryFilter with { Status = RentalReminders.PendingDelivery }, ct);
        Assert.Equal(new(3, 0, 2, 0), after.Counts);
        Assert.Contains(after.Rows, row => row.Id == failedId && row.Status == RentalReminders.Scheduled);
        var current = await reminders.GetAsync(failedId, ct);
        Assert.Equal(0, current.Delivery!.Attempts);
        Assert.Null(current.Delivery.FailedAt);
        Assert.Equal(ClimateAgenda.At(today.AddDays(1), failed.Time), current.Delivery.NextAttempt);
        Assert.Contains(current.History, item => item.Action == "Agendamento atualizado");
        Assert.Contains(current.History, item => item.Action == "Falha no envio após 6 tentativas");
        Assert.Contains(reminders.ChannelStatus(), row => row.Channel == RentalReminders.WhatsApp && !row.Available);

        var otherBranch = access.Units.First(row => row.CompanyId == access.CompanyId && row.BranchId != access.BranchId);
        var other = await SignIn(db, "admin", otherBranch.CompanyId, otherBranch.BranchId);
        var outside = await new RentalReminders(db, other, new(db, other), product, channels).DirectoryAsync(directoryFilter, ct);
        Assert.Equal(new(0, 0, 0, 0), outside.Counts);
        var technician = await SignIn(db, "tecnico", access.CompanyId, access.BranchId);
        var limited = new RentalReminders(db, technician, new(db, technician), product, channels);
        var assigned = await limited.DirectoryAsync(directoryFilter with { Order = order }, ct);
        Assert.Equal(new(1, 0, 1, 0), assigned.Counts);
        Assert.Equal(panelId, Assert.Single(assigned.Rows).Id);
        Assert.Throws<AccessDenied>(() => limited.ChannelStatus());

        RentalReminderInput Input(string subject, DateOnly day, string channel) =>
            new(Guid.NewGuid(), 0, subject + " " + marker, "Mensagem fictícia de teste.", day, new(23, 30), channel, ClientId: client);
    }
}
