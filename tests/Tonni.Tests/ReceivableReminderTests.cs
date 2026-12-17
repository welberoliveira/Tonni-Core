using System.Data;
using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Infrastructure;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [ReceivableReminderTheory]
    [InlineData("extintores", ReceivableReminders.Email, "aviso@example.invalid")]
    [InlineData("agua-e-gas", ReceivableReminders.WhatsApp, "5531999990000")]
    public async Task ReceivableReminderRevalidatesPaymentsCancellationContactAndScope(string slug, string channel, string destination)
    {
        var connection = new DbConnectionStringBuilder
        {
            ConnectionString = Environment.GetEnvironmentVariable(ReceivableReminderTheoryAttribute.Database)
        };
        Assert.Equal("127.0.0.1", connection["Server"] as string);
        var schema = connection["Database"] as string;
        Assert.True(schema == "tonni_core" || schema?.StartsWith("tonni_qa_", StringComparison.Ordinal) == true,
            "Configure o esquema local de testes ou um esquema isolado com prefixo tonni_qa_.");
        var product = Products.Find(slug)!;
        await using var db = new TonniDb((DbContextOptions<TonniDb>)TonniDb.UseTonniMySql(
            new DbContextOptionsBuilder<TonniDb>(), connection.ConnectionString!).Options, product);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var matrix = await SignIn(db, "admin");
        var company = matrix.CompanyId;
        var branch = await new CompanyService(db, matrix, new(db, matrix)).AddBranchAsync("Filial fictícia de cobrança", "Contagem", ct);
        var admin = await SignIn(db, "admin", company, branch);
        var audit = new AccessService(db, admin);
        var clients = new CompanyService(db, admin, audit);
        var receipts = new WorkshopReceivables(db, admin, audit, product);
        var channels = new ReceivableReminderChannels(id => id == branch,
            id => id == branch ? new(new("http://127.0.0.1/fixture"), "token-ficticio") : null);
        var today = WorkshopPayables.Today;
        var clock = new ReceivableClock(new(today.ToDateTime(new(15, 0)), TimeSpan.Zero));
        var reminders = new ReceivableReminders(db, admin, audit, product, channels, clock);
        var commercial = new WorkshopCommercialSettings(db, admin, audit, product);
        var current = await commercial.GetAsync(ct);
        await commercial.SaveAsync(current with { Contacts = new(NoticeWhatsApp: "(31) 99999-0001") }, ct);
        var unchanged = new ClientInput("Cliente de aviso fictício", null, "Rua fictícia, 1", "(31) 99999-0000", "aviso@example.invalid");
        var moved = unchanged with { Name = "Cliente com telefone atualizado" };
        var client = await clients.AddClientAsync(unchanged, ct);
        var changeContact = await clients.AddClientAsync(moved, ct);
        var noContact = await clients.AddClientAsync(new("Cliente sem contato", null, "Rua fictícia, 2", "", ""), ct);
        var paid = await Charge(client, "Recebimento integral");
        var partial = await Charge(client, "Recebimento parcial");
        var cancelled = await Charge(client, "Cancelada");
        var eligible = await Charge(client, "Elegível na véspera", today.AddDays(1));
        var changed = await Charge(changeContact, "Contato alterado");
        var unreachable = await Charge(noContact, "Sem contato");
        var later = await Charge(client, "Fora do recorte", today.AddDays(2));

        Assert.False((await reminders.SettingsAsync(ct)).Input.Enabled);
        var input = new ReceivableReminderInput(true, channel, new(9, 0), [0, -1]);
        await Assert.ThrowsAsync<InvalidData>(() => reminders.PreviewAsync(input with { Offsets = [0, 0] }, ct));
        var preview = await reminders.PreviewAsync(input, ct);
        Assert.Equal((5, 1, 0), (preview.Eligible, preview.WithoutContact, preview.AlreadyPlanned));
        Assert.Empty(await db.Jobs.AsNoTracking().Where(job => job.BranchId == branch && job.Kind == ReceivableReminders.PlanJob).ToArrayAsync(ct));

        await reminders.SaveAsync(input, ct);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => reminders.SaveAsync(input, ct));
        Assert.Equal(new[] { -1, 0 }, (await reminders.SettingsAsync(ct)).Input.Offsets);
        var plans = db.Jobs.Where(job => job.BranchId == branch && job.Kind == ReceivableReminders.PlanJob);
        var plan = await plans.SingleAsync(ct);
        Assert.Equal(branch, await reminders.PlanAsync(plan, ct));
        Assert.Equal(branch, await reminders.PlanAsync(plan, ct));
        Assert.Equal(2, await plans.CountAsync(ct));
        var history = await reminders.HistoryAsync(null, null, 1, ct);
        Assert.Equal(6, history.Entries.Count);
        Assert.Null(history.FailureContact);
        Assert.DoesNotContain(history.Entries, row => row.ReceivableId == later);
        Assert.Equal(ReceivableReminders.Skipped, history.Entries.Single(row => row.ReceivableId == unreachable).Status);
        var replayPreview = await reminders.PreviewAsync(input, ct);
        Assert.Equal((0, 0, 6), (replayPreview.Eligible, replayPreview.WithoutContact, replayPreview.AlreadyPlanned));

        await Receive(paid, 100m);
        await Receive(partial, 25m);
        await receipts.SetCancelledAsync(cancelled, (await receipts.GetAsync(cancelled, ct)).Header.Version, true, "Cancelamento fictício.", ct);
        var edited = await clients.ClientAsync(changeContact, ct);
        await clients.EditClientAsync(changeContact, moved with { Email = "outro@example.invalid", Contact = "(31) 99999-0001" },
            edited.Version, edited.CompanyVersion, ct);

        var sent = new List<ReceivableReminderOutgoing>();
        foreach (var row in history.Entries)
        {
            var delivery = await db.Jobs.SingleAsync(job => job.Id == row.Id, ct);
            Assert.Equal(row.ReceivableId == eligible ? row.Id : (Guid?)null, await reminders.DeliverAsync(delivery, Capture, ct));
            if (row.ReceivableId == eligible) Assert.Equal(row.Id, await reminders.DeliverAsync(delivery, Capture, ct));
        }
        var outgoing = Assert.Single(sent);
        Assert.Equal(channel, outgoing.Channel);
        Assert.Equal(destination, outgoing.Address);
        Assert.Contains("100,00", outgoing.Message);
        Assert.Equal(5, (await reminders.HistoryAsync(null, ReceivableReminders.Skipped, 1, ct)).Entries.Count);
        var delivered = Assert.Single((await reminders.HistoryAsync(eligible, ReceivableReminders.Sent, 1, ct)).Entries);
        Assert.Equal(outgoing.Id, delivered.Id);
        Assert.Equal(clock.GetUtcNow(), delivered.SentAt);
        Assert.Empty((await reminders.HistoryAsync(eligible, ReceivableReminders.Pending, 1, ct)).Entries);

        clock.Current = clock.Current.AddDays(1);
        var next = await plans.SingleAsync(job => job.Id != plan.Id, ct);
        await reminders.PlanAsync(next, ct);
        var newNotice = Assert.Single((await reminders.HistoryAsync(later, ReceivableReminders.Pending, 1, ct)).Entries);
        var failed = await db.Jobs.SingleAsync(job => job.Id == newNotice.Id, ct);
        failed.Failed = clock.GetUtcNow();
        await db.SaveChangesAsync(ct);
        var failures = await reminders.HistoryAsync(later, ReceivableReminders.Failed, 1, ct);
        Assert.Single(failures.Entries);
        Assert.Equal("5531999990001", failures.FailureContact);
        failed.Failed = null;
        await db.SaveChangesAsync(ct);
        await reminders.SaveAsync((await reminders.SettingsAsync(ct)).Input with { Enabled = false }, ct);
        Assert.Null(await reminders.DeliverAsync(await db.Jobs.SingleAsync(job => job.Id == newNotice.Id, ct), Capture, ct));
        Assert.Contains("pausada", Assert.Single((await reminders.HistoryAsync(later, ReceivableReminders.Skipped, 1, ct)).Entries).Reason);
        Assert.Single(sent);

        var other = await SignIn(db, "admin", matrix.CompanyId, matrix.BranchId);
        var outside = new ReceivableReminders(db, other, new(db, other), product, channels, clock);
        var inaccessible = await outside.HistoryAsync(eligible, null, 1, ct);
        Assert.Empty(inaccessible.Entries);
        Assert.Null(inaccessible.FailureContact);
        Assert.DoesNotContain((await outside.SettingsAsync(ct)).Channels, row => row.Available);
        var tech = await SignIn(db, "tecnico");
        await Assert.ThrowsAsync<AccessDenied>(() => new ReceivableReminders(db, tech, new(db, tech), product, channels, clock).SettingsAsync(ct));
        await transaction.RollbackAsync(ct);

        Task<Guid> Charge(Guid customer, string label, DateOnly? due = null) => receipts.SaveAsync(null,
            new(customer, label, null, null, today, due ?? today, 100m, Operation: Guid.NewGuid()), ct);
        async Task Receive(Guid id, decimal amount) => await receipts.ReceiveAsync(id,
            new(Guid.NewGuid(), (await receipts.GetAsync(id, ct)).Header.Version, today, amount, "Dinheiro", null, 1), ct);
        Task Capture(ReceivableReminderOutgoing outgoing, CancellationToken _)
        {
            sent.Add(outgoing);
            return Task.CompletedTask;
        }
    }

    private sealed class ReceivableClock(DateTimeOffset current) : TimeProvider
    {
        public DateTimeOffset Current { get; set; } = current;
        public override DateTimeOffset GetUtcNow() => Current;
    }
}

public sealed class ReceivableReminderTheoryAttribute : TheoryAttribute
{
    public const string Database = "TONNI_TEST_COLLECTION_DATABASE";

    public ReceivableReminderTheoryAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(Database)))
            Skip = "Configure a conexão MySQL de testes para exercitar a fila da régua em transação.";
    }
}
