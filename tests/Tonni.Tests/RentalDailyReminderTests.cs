using System.Data;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task RentalDailyRemindersPlanOnceAndRecheckTheDueDateBalanceAndContact()
    {
        var product = Products.Find("locacao")!;
        await using var db = Open(product.Slug);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var matrix = await SignIn(db, "admin");
        var added = await new CompanyService(db, matrix, new(db, matrix)).AddBranchAsync("Filial fictícia de avisos diários", "Contagem", ct);
        var admin = await SignIn(db, "admin", matrix.CompanyId, added);
        var audit = new AccessService(db, admin);
        var clients = new CompanyService(db, admin, audit);
        var work = new WorkService(db, admin, audit, product);
        var catalog = new CatalogService(db, admin, audit, product);
        var pricing = new RentalPricing(db, admin, audit, product);
        var bookings = new RentalBookings(db, admin, audit, product, work, clients,
            new(db, admin, audit, work, clients, pricing), pricing);
        var charges = new WorkshopReceivables(db, admin, audit, product);
        var modules = new RentalModules(db, admin, audit);
        var directory = new ClientDirectory(db, admin, audit);
        var channels = new RentalReminderChannels(_ => false,
            branch => branch == added ? new(new Uri("https://mensagem.tonni.test"), "token-ficticio") : null);
        var today = RentalAvailability.Today;
        var clock = new ReceivableClock(new(today.ToDateTime(new(12, 30)), TimeSpan.Zero));
        var reminders = new RentalReminders(db, admin, audit, product, channels, clock: clock);
        var marker = Guid.NewGuid().ToString("N")[..8];
        var contacted = await Client("Contato fictício");
        var noRecipient = await Client("Cliente sem telefone fictício");
        var office = await Client("Cliente com contato alterado");
        var firstContact = new ContactInput(contacted, "WhatsApp de cobrança", null, "", "31912340000", null);
        await directory.SaveContactAsync(null, firstContact with { Name = "Contato secundário", Phone = "31912341111" }, ct);
        var primary = await directory.SaveContactAsync(null, firstContact with { PreferredChannel = RentalReminders.WhatsApp }, ct);
        var oldOffice = new ContactInput(office, "Contato inicial", null, "", "31987650000", null);
        var officeContact = await directory.SaveContactAsync(null, oldOffice, ct);

        var confirmed = await CreateBooking(contacted, "A", true);
        var noDispatch = await CreateBooking(contacted, "B", false);
        var returned = await CreateBooking(contacted, "C", true);
        await Advance(returned, "devolucoes", new() { ["data"] = Iso(today.AddDays(-1)), ["equipamentos_devolvidos"] = $"QA-{marker}-C" });
        var leaseRescheduled = await CreateBooking(contacted, "D", true);
        var partial = await Charge(contacted, "Pagamento parcial");
        await Receive(partial, 25m);
        var paid = await Charge(contacted, "Quitada");
        await Receive(paid, 100m);
        var superseded = await Charge(contacted, "Quitada após o planejamento");
        var missing = await Charge(noRecipient, "Sem contato");
        var changed = await Charge(office, "Destinatário desatualizado");
        var tomorrow = await Charge(contacted, "Vence amanhã", today.AddDays(1));

        var initial = await reminders.DailySettingsAsync(ct);
        Assert.False(initial.Input.Enabled);
        Assert.Null(initial.Next);
        var selected = initial.Input with { Enabled = true, Rentals = true, Payments = true, Channel = RentalReminders.WhatsApp, Time = new(9, 45) };
        await Assert.ThrowsAsync<InvalidData>(() => reminders.SaveDailySettingsAsync(selected with { Channel = RentalReminders.Email }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => reminders.SaveDailySettingsAsync(selected with { Rentals = false, Payments = false }, ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => reminders.SaveDailySettingsAsync(selected with { Branch = matrix.BranchId }, ct));
        await reminders.SaveDailySettingsAsync(selected, ct);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => reminders.SaveDailySettingsAsync(selected, ct));
        await Assert.ThrowsAsync<InvalidData>(() => modules.SetAsync(RentalModules.Reminders, new(false, 0), ct));
        var plans = db.Jobs.Where(row => row.BranchId == added && row.Kind == RentalReminders.DailyJobKind);
        var plan = await plans.SingleAsync(ct);
        Assert.Equal(new DateTimeOffset(today.ToDateTime(new(9, 45)), TimeSpan.FromHours(-3)), plan.Available);
        Assert.Null(await reminders.PlanDailyAsync(plan, ct));
        Assert.Empty(await db.RentalReminders.Where(row => row.BranchId == added).ToArrayAsync(ct));

        clock.Current = new(today.ToDateTime(new(13, 0)), TimeSpan.Zero);
        Assert.Equal(added, await reminders.PlanDailyAsync(plan, ct));
        Assert.Null(await reminders.PlanDailyAsync(plan, ct));
        var status = await reminders.DailySettingsAsync(ct);
        Assert.Equal((today, 6, 1), (status.LastDay, status.Created, status.Fallbacks));
        Assert.Equal(new DateTimeOffset(today.AddDays(1).ToDateTime(new(9, 45)), TimeSpan.FromHours(-3)), status.Next);
        Assert.Equal(2, await plans.CountAsync(ct));
        var all = await db.RentalReminders.Where(row => row.BranchId == added).ToArrayAsync(ct);
        Assert.Equal(6, all.Length);
        Assert.DoesNotContain(all, row => row.OrderId == noDispatch || row.OrderId == returned || row.ReceivableId == paid || row.ReceivableId == tomorrow);
        Assert.All(all, row => Assert.Equal(today, row.AutomaticOn));
        Assert.Equal(RentalReminders.Panel, Assert.Single(all, row => row.ReceivableId == missing).Channel);
        Assert.Equal(primary, Assert.Single(all, row => row.OrderId == confirmed).ContactId);
        Assert.All(all.Where(row => row.ReceivableId.HasValue), row => Assert.True(row.Financial));
        Assert.Contains((await reminders.GetAsync(all[0].Id, ct)).History, item => item.Action == "Gerado pela programação diária");

        await Receive(superseded, 100m);
        await directory.SaveContactAsync(officeContact, oldOffice with { Phone = "31987651111", Version = 1 }, ct);
        var moved = await db.RentalBookings.SingleAsync(row => row.OrderId == leaseRescheduled && row.BranchId == added, ct);
        moved.Ends = today.AddDays(1);
        await db.SaveChangesAsync(ct);
        var sent = new List<RentalOutgoingReminder>();
        foreach (var reminder in all.Where(row => row.JobId.HasValue))
        {
            var job = await db.Jobs.SingleAsync(row => row.Id == reminder.JobId, ct);
            var shouldSend = reminder.OrderId == confirmed || reminder.ReceivableId == partial;
            Assert.Equal(shouldSend ? reminder.Id : (Guid?)null, await reminders.DeliverAsync(job, Capture, ct));
            Assert.Null(await reminders.DeliverAsync(job, Capture, ct));
            if (!shouldSend) Assert.NotNull(reminder.Cancelled);
        }
        Assert.Equal(2, sent.Count);
        Assert.All(sent, item => Assert.Equal("5531912340000", item.Recipient));

        var version = (await reminders.DailySettingsAsync(ct)).Input;
        await reminders.SaveDailySettingsAsync(version with { Time = new(8, 30) }, ct);
        var beforeTomorrow = all.Length;
        Assert.Null(await reminders.PlanDailyAsync(plan, ct));
        Assert.Equal(beforeTomorrow, await db.RentalReminders.CountAsync(row => row.BranchId == added, ct));
        var newPlan = await plans.OrderByDescending(row => row.Available).Skip(1).FirstAsync(ct);
        clock.Current = clock.Current.AddDays(1);
        Assert.Equal(added, await reminders.PlanDailyAsync(newPlan, ct));
        Assert.True(await db.RentalReminders.AnyAsync(row => row.BranchId == added && row.ReceivableId == tomorrow, ct));
        await reminders.SaveDailySettingsAsync((await reminders.DailySettingsAsync(ct)).Input with { Enabled = false }, ct);
        var nextCharge = await db.RentalReminders.SingleAsync(row => row.ReceivableId == tomorrow, ct);
        Assert.NotNull(nextCharge.Cancelled);
        Assert.Null((await reminders.DailySettingsAsync(ct)).Next);
        Assert.Equal(2, sent.Count);

        var other = await SignIn(db, "admin", matrix.CompanyId, matrix.BranchId);
        var outside = new RentalReminders(db, other, new(db, other), product, channels, clock: clock);
        await Assert.ThrowsAsync<MissingRecord>(() => outside.ListAsync(null, null, null, confirmed, 1, ct));
        Assert.DoesNotContain((await outside.ListAsync(null, null, null, null, 1, ct)).Rows, row => row.OrderId == confirmed);
        await Assert.ThrowsAsync<MissingRecord>(() => outside.GetAsync(all[0].Id, ct));
        var tech = await SignIn(db, "tecnico");
        await Assert.ThrowsAsync<AccessDenied>(() => new RentalReminders(db, tech, new(db, tech), product, channels, clock: clock).DailySettingsAsync(ct));
        await transaction.RollbackAsync(ct);

        Task<Guid> Client(string label) => clients.AddClientAsync(new(label + " " + marker, null, "Rua fictícia", "", ""), ct);
        Task<Guid> Charge(Guid client, string label, DateOnly? due = null) =>
            charges.SaveAsync(null, new(client, label, null, null, today, due ?? today, 100m, Operation: Guid.NewGuid()), ct);
        async Task Receive(Guid charge, decimal amount) => await charges.ReceiveAsync(charge,
            new(Guid.NewGuid(), (await charges.GetAsync(charge, ct)).Header.Version, today, amount, "Dinheiro", null, 1), ct);

        async Task<Guid> CreateBooking(Guid client, string suffix, bool dispatch)
        {
            var asset = await catalog.CreateAsync(new($"QA-{marker}-{suffix}", "Equipamento fictício", null, null, null), ct);
            var id = await bookings.SaveAsync(null, new(Guid.NewGuid(), client, null, [asset], today.AddDays(-2), today, null, "100"), ct);
            var result = await bookings.ConfirmAsync(id, 1, ct);
            if (dispatch)
            {
                await Advance(result.Order, "contratos", new() { ["contrato"] = "Contrato fictício", ["responsavel"] = "Pessoa fictícia" });
                await Advance(result.Order, "saidas", new() { ["data"] = Iso(today.AddDays(-2)), ["recebedor"] = "Pessoa fictícia" });
            }
            return result.Order;
        }
        async Task Advance(Guid order, string stage, Dictionary<string, string?> data)
        {
            var current = await work.GetAsync(order, false, ct);
            await work.AdvanceAsync(order, new(Guid.NewGuid(), current.Order.Version, stage, data), false, ct);
        }
        static string Iso(DateOnly day) => day.ToString("yyyy-MM-dd");

        Task Capture(RentalOutgoingReminder outgoing, CancellationToken _)
        {
            sent.Add(outgoing);
            return Task.CompletedTask;
        }
    }
}
