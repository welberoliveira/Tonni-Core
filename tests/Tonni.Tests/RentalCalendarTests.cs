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
    [RentalCalendarIntegrationFact]
    public async Task RentalCalendarFollowsConfirmationExtensionDeliveryReturnAndPause()
    {
        var ct = CancellationToken.None;
        var product = Products.Find("locacao")!;
        var database = Environment.GetEnvironmentVariable("TONNI_TEST_CALENDAR_DATABASE")!;
        await using var db = new TonniDb(
            (DbContextOptions<TonniDb>)TonniDb.UseTonniMySql(new DbContextOptionsBuilder<TonniDb>(), database).Options, product);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var matrix = await SignIn(db, "admin");
        var branch = await new CompanyService(db, matrix, new(db, matrix)).AddBranchAsync("Filial fictícia de calendário", "Contagem", ct);
        var admin = await SignIn(db, "admin", matrix.CompanyId, branch);
        var audit = new AccessService(db, admin);
        var work = new WorkService(db, admin, audit, product, new FileVerification(null, 0, false));
        var company = new CompanyService(db, admin, audit);
        var pricing = new RentalPricing(db, admin, audit, product);
        var bookings = new RentalBookings(db, admin, audit, product, work, company, new(db, admin, audit, work, company, pricing), pricing);
        var changes = new RentalAmendments(db, admin, audit, product, bookings);
        var deliveries = new RentalDeliveries(db, admin, audit, product, work, new(db, admin, audit, product, new EphemeralDataProtectionProvider()));
        var target = $"{Guid.NewGuid():N}@group.calendar.google.com";
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            [$"{RentalCalendarDestinations.BranchKey(branch)}:CalendarId"] = target
        }).Build();
        var calendar = new RentalCalendar(db, admin, audit, new(config));
        var remote = new MemoryCalendar(branch, target);
        await work.ConfigureAsync(new([], product.CaseName), ct);
        Assert.False((await calendar.ReadAsync(ct)).Enabled);
        await calendar.ChangeAsync(new(true, 0), ct);
        var scan = await calendar.RequestScanAsync(ct);
        Assert.Equal(scan, await calendar.RequestScanAsync(ct));
        await DrainAsync();
        Assert.Empty(remote.Events);
        Assert.NotNull((await calendar.ReadAsync(ct)).LastChecked);

        var client = await company.AddClientAsync(new("Cliente fictício", null, "Endereço fictício", "", ""), ct);
        var marker = "CAL-QA-" + Guid.NewGuid().ToString("N")[..8];
        var asset = await new CatalogService(db, admin, audit, product).CreateAsync(new(marker, "Equipamento fictício", "", null, null), ct);
        var start = RentalAvailability.Today.AddDays(5);
        var end = start.AddDays(4);
        var booking = await bookings.SaveAsync(null, new(Guid.NewGuid(), client, null, [asset], start, end, null, "90"), ct);
        await DrainAsync();
        Assert.Empty(remote.Events);
        var confirmed = await bookings.ConfirmAsync(booking, 1, ct);
        await DrainAsync();
        var reservedEvent = Assert.Single(remote.Events, item => item.Value.Title.Contains("Locação"));
        var dueEvent = Assert.Single(remote.Events, item => item.Value.Title.Contains("Devolução prevista"));
        Assert.Equal((start, end), (reservedEvent.Value.StartDay, reservedEvent.Value.EndDay));
        Assert.Equal(end, dueEvent.Value.StartDay);
        await AdvanceAsync(confirmed.Order, "contratos");

        var amendId = await changes.SaveAsync(null, new(Guid.NewGuid(), confirmed.Order, RentalAmendments.Extension, end.AddDays(2), "Teste", "0"), ct);
        await changes.ApplyAsync(amendId, 1, ct);
        await DrainAsync();
        Assert.Equal(end.AddDays(2), remote.Events[reservedEvent.Key].EndDay);
        Assert.Equal(end.AddDays(2), remote.Events[dueEvent.Key].StartDay);

        var input = new RentalDeliveryInput(Guid.NewGuid(), confirmed.Order, "Rua fictícia, 10", start, new(9, 0), admin.User.Id);
        var delivery = await deliveries.SaveAsync(null, input, ct);
        await DrainAsync();
        var firstDelivery = Assert.Single(remote.Events, item => item.Value.Title.Contains("Entrega"));
        Assert.Equal(new TimeOnly(9, 0), ClimateAgenda.LocalTime(firstDelivery.Value.StartTime!.Value));
        Assert.DoesNotContain(input.Address!, firstDelivery.Value.Title);
        await deliveries.SaveAsync(delivery, input with { Time = new(10, 0), Version = 1 }, ct);
        await DrainAsync();
        Assert.Equal(new TimeOnly(10, 0), ClimateAgenda.LocalTime(remote.Events[firstDelivery.Key].StartTime!.Value));

        await calendar.ChangeAsync(new(false, 1), ct);
        await deliveries.CancelAsync(delivery, 2, "Cancelamento fictício.", ct);
        await Assert.ThrowsAsync<InvalidData>(() => calendar.RequestScanAsync(ct));
        await DrainAsync();
        Assert.Contains(firstDelivery.Key, remote.Events.Keys);
        await calendar.ChangeAsync(new(true, 2), ct);
        await DrainAsync();
        Assert.DoesNotContain(firstDelivery.Key, remote.Events.Keys);
        await deliveries.SaveAsync(delivery, input with { Version = 3 }, ct);
        await DrainAsync();
        var secondDelivery = Assert.Single(remote.Events, item => item.Value.Title.Contains("Entrega"));
        Assert.NotEqual(firstDelivery.Key, secondDelivery.Key);
        await deliveries.CancelAsync(delivery, 4, "Retirada em loja.", ct);

        await AdvanceAsync(confirmed.Order, "saidas", start);
        var actualReturn = end.AddDays(-1);
        await AdvanceAsync(confirmed.Order, "devolucoes", actualReturn);
        await DrainAsync();
        Assert.Contains("Devolução concluída", remote.Events[dueEvent.Key].Title);
        Assert.Equal(actualReturn, remote.Events[dueEvent.Key].StartDay);
        Assert.DoesNotContain(secondDelivery.Key, remote.Events.Keys);
        Assert.Equal(2, (await calendar.ReadAsync(ct)).Published);

        var external = matrix.Units.First(unit => unit.CompanyId == matrix.CompanyId && unit.BranchId != branch && unit.Administrator);
        var outside = await SignIn(db, "admin", external.CompanyId, external.BranchId);
        var other = new RentalCalendar(db, outside, new(db, outside), new(config));
        Assert.False((await other.ReadAsync(ct)).Ready);
        await Assert.ThrowsAsync<InvalidData>(() => other.ChangeAsync(new(true, 0), ct));
        var tech = await SignIn(db, "tecnico");
        await Assert.ThrowsAsync<AccessDenied>(() => new RentalCalendar(db, tech, new(db, tech), new(config)).ReadAsync(ct));
        await transaction.RollbackAsync(ct);

        async Task AdvanceAsync(Guid order, string stage, DateOnly? day = null)
        {
            var current = await work.GetAsync(order, false, ct);
            Assert.Equal(stage, current.Next?.Key);
            var values = Values(product.Slug, current.Next!);
            if (day.HasValue) values["data"] = day.Value.ToString("yyyy-MM-dd");
            await work.AdvanceAsync(order, new(Guid.NewGuid(), current.Order.Version, stage, values), false, ct);
        }

        async Task DrainAsync()
        {
            for (var i = 0; i < 30; i++)
            {
                var job = await db.Jobs.Where(row => row.BranchId == branch && row.Done == null
                    && (row.Kind == RentalCalendar.EventJob || row.Kind == RentalCalendar.ScanJob)).OrderBy(row => row.Available).FirstOrDefaultAsync(ct);
                if (job is null) return;
                await calendar.ProcessAsync(job, remote, ct);
                job.Done = DateTimeOffset.UtcNow;
                await db.SaveChangesAsync(ct);
            }
            throw new InvalidOperationException("A fila fictícia não terminou.");
        }
    }

    private sealed class MemoryCalendar(Guid branch, string target) : IRentalCalendarRemote
    {
        public Dictionary<string, RentalCalendarEvent> Events { get; } = [];
        private HashSet<string> Deleted { get; } = [];

        public Task ProbeAsync(Guid current, string calendar, CancellationToken ct)
        {
            Assert.Equal(branch, current);
            Assert.Equal(target, calendar);
            return Task.CompletedTask;
        }

        public async Task<RentalCalendarWrite> PutAsync(Guid current, string calendar, string id, RentalCalendarEvent data, CancellationToken ct)
        {
            await ProbeAsync(current, calendar, ct);
            if (Deleted.Contains(id)) return RentalCalendarWrite.Deleted;
            Events[id] = data;
            return RentalCalendarWrite.Saved;
        }

        public async Task RemoveAsync(Guid current, string calendar, string id, CancellationToken ct)
        {
            await ProbeAsync(current, calendar, ct);
            Events.Remove(id);
            Deleted.Add(id);
        }
    }
}

public sealed class RentalCalendarIntegrationFactAttribute : FactAttribute
{
    public RentalCalendarIntegrationFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("TONNI_TEST_CALENDAR_DATABASE")))
            Skip = "Configure a conexão administrativa do MySQL de testes para simular a aplicação das tarefas da agenda.";
    }
}
