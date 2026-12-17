using System.Data;
using System.Globalization;
using System.Net.Mail;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record RentalDailyReminderInput(bool Enabled, bool Rentals, bool Payments, string? Channel, TimeOnly Time, int Version = 0,
    Guid Company = default, Guid Branch = default);
public sealed record RentalDailyReminderStatus(RentalDailyReminderInput Input, IReadOnlyList<RentalReminderChannelStatus> Channels,
    DateTimeOffset? Next, DateOnly? LastDay, int Created, int Fallbacks, string? LastResult);

public sealed partial class RentalReminders
{
    public const string DailyPath = "/lembretes/avisos-diarios";
    public const string DailyTitle = "Avisos diários de vencimento";
    public const string DailyJobKind = "locacao.planejar_avisos_diarios";
    private const string DailyCreated = "locacao.lembrete_diario_gerar";
    private const string DailyExpired = "locacao.lembrete_diario_expirar";
    private static readonly CultureInfo Brazilian = CultureInfo.GetCultureInfo("pt-BR");
    private static readonly TimeSpan Brasilia = TimeSpan.FromHours(-3);
    private DateTimeOffset ReminderNow => (clock ?? TimeProvider.System).GetUtcNow();

    private sealed record DailyPlan(int Version, DateOnly Day);
    private sealed record DueItem(Guid Client, Guid? Order, Guid? Receivable, int? Part, string Code);
    private sealed record DailyRecipient(Guid? Contact, string Address);

    public async Task<RentalDailyReminderStatus> DailySettingsAsync(CancellationToken ct)
    {
        Require(manage: true);
        var row = await DailySettings(Company, Branch).AsNoTracking().SingleOrDefaultAsync(ct);
        var input = row is null ? new(false, true, false, Panel, new(9, 0), Company: Company, Branch: Branch)
            : new RentalDailyReminderInput(row.Enabled, row.Rentals, row.Payments, row.Channel,
                TimeOnly.MinValue.AddMinutes(row.MinuteOfDay), row.Version, Company, Branch);
        var next = row is { Enabled: true } ? DailyNext(row, ReminderNow) : (DateTimeOffset?)null;
        return new(input, ChannelStatus(), next, row?.LastDay, row?.LastCreated ?? 0, row?.LastFallbacks ?? 0, row?.LastResult);
    }

    public async Task SaveDailySettingsAsync(RentalDailyReminderInput input, CancellationToken ct)
    {
        Require(manage: true);
        if (input.Company != Company || input.Branch != Branch)
            throw new ConcurrentEdit("Reabra a programação na empresa e na filial em que começou.");
        if (input.Channel is not (Panel or Email or WhatsApp) || input.Time.Ticks % TimeSpan.TicksPerMinute != 0
            || input.Enabled && !input.Rentals && !input.Payments)
            throw new InvalidData("Escolha o horário, o canal e pelo menos um tipo de aviso para ativar a programação.");
        if (input.Enabled && input.Payments) access.Require(Permission.Finance);
        if (input.Enabled && input.Channel != Panel) access.Require(Permission.Clients);

        await using var own = db.Database.CurrentTransaction is null
            ? await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct) : null;
        await LockAsync(ct);
        RentalModules.RequireEnabled(RentalModules.Reminders,
            await RentalModules.EnabledAsync(db, Company, Branch, RentalModules.Reminders, ct));
        if (input.Enabled && !channels.Supports(Branch, input.Channel))
            throw new InvalidData("Habilite o canal para esta filial ou selecione Painel.");
        var current = await DailySettings(Company, Branch).SingleOrDefaultAsync(ct);
        if ((current?.Version ?? 0) != input.Version) throw new ConcurrentEdit();
        if (input.Enabled && current is { Enabled: true, Payments: true }) access.Require(Permission.Finance);

        var minute = input.Time.Hour * 60 + input.Time.Minute;
        if (current is null)
        {
            current = new() { CompanyId = Company, BranchId = Branch };
            db.RentalDailyReminderSettings.Add(current);
        }
        else current.Version++;
        current.OwnerId = access.User.Id;
        current.Enabled = input.Enabled;
        current.Rentals = input.Rentals;
        current.Payments = input.Payments;
        current.Channel = input.Channel;
        current.MinuteOfDay = minute;
        if (current.Enabled)
        {
            var next = DailyNext(current, ReminderNow);
            await EnqueueDailyAsync(current, LocalDay(next), next, ct);
        }
        else
        {
            var pending = await Local(db.RentalReminders).Where(row => row.AutomaticOn != null && row.JobId != null
                && row.Cancelled == null && row.Delivered == null && row.Completed == null).ToArrayAsync(ct);
            foreach (var reminder in pending) ExpireDaily(reminder, "Programação diária pausada.");
        }
        audit.Log(Branch, "locacao.lembrete_diario_configurar", detail: current.Enabled ? current.Channel : "Pausada");
        await db.SaveChangesAsync(ct);
        if (own is not null) await own.CommitAsync(ct);
    }

    public async Task<Guid?> PlanDailyAsync(QueuedJob job, CancellationToken ct)
    {
        if (product.Slug != "locacao" || job.Kind != DailyJobKind) throw new AccessDenied();
        var plan = JsonSerializer.Deserialize<DailyPlan>(job.Payload) ?? throw new InvalidData("Programação diária inválida.");
        if (!await DbScope.LockActiveBranchAsync(db, job.CompanyId, job.BranchId, ct, shared: true)) return null;
        var table = db.Table("aviso_diario_locacao");
        var sql = $"SELECT * FROM `{table}` WHERE company_id = {{0}} AND branch_id = {{1}} FOR UPDATE";
        var policy = (await db.RentalDailyReminderSettings.FromSqlRaw(sql, job.CompanyId.ToString("D"), job.BranchId.ToString("D"))
            .IgnoreQueryFilters().ToListAsync(ct)).SingleOrDefault();
        if (policy is not { Enabled: true } || policy.Version != plan.Version
            || !await RentalModules.EnabledAsync(db, job.CompanyId, job.BranchId, RentalModules.Reminders, ct)) return null;
        var now = ReminderNow;
        var today = LocalDay(now);
        if (plan.Day > today) return null;
        var scheduled = DailyTime(policy, today);
        if (policy.LastDay >= today || now < scheduled)
        {
            var next = DailyNext(policy, now);
            await EnqueueDailyAsync(policy, LocalDay(next), next, ct);
            await db.SaveChangesAsync(ct);
            return null;
        }

        policy.LastDay = today;
        policy.LastCreated = 0;
        policy.LastFallbacks = 0;
        policy.LastResult = null;
        var following = today.AddDays(1);
        await EnqueueDailyAsync(policy, following, DailyTime(policy, following), ct);

        try
        {
            await audit.ResolveBranchAutomationAsync(policy.OwnerId, policy.CompanyId, policy.BranchId, ct);
        }
        catch (AccessDenied)
        {
            policy.LastResult = "Revise a programação com um administrador autorizado nesta filial.";
            await db.SaveChangesAsync(ct);
            return job.BranchId;
        }

        if (policy.Rentals)
        {
            var bookings = await DueRentals(today).OrderBy(row => row.Number).Select(row =>
                new { row.ClientUnitId, row.OrderId, row.Number }).ToArrayAsync(ct);
            foreach (var booking in bookings.DistinctBy(row => row.OrderId))
                await AddDailyReminderAsync(policy, today, now,
                    new(booking.ClientUnitId, booking.OrderId, null, null, RentalBookings.Code(booking.Number)), ct);
        }
        if (policy.Payments && Finance)
        {
            var charges = await DuePayments(today).OrderBy(row => row.Sequence).ThenBy(row => row.Part).ToArrayAsync(ct);
            foreach (var charge in charges)
                await AddDailyReminderAsync(policy, today, now, new(charge.Client, charge.Order, charge.Receivable,
                    charge.Part, RecordCode.Format(charge.Sequence, WorkshopReceivables.Prefix)), ct);
        }
        if (policy.Payments && !Finance)
            policy.LastResult = "Os avisos de cobrança exigem autorização financeira do administrador responsável.";
        audit.Log(Branch, "locacao.lembrete_diario_processar");
        await db.SaveChangesAsync(ct);
        return Branch;
    }

    private IQueryable<RentalBooking> DueRentals(DateOnly day)
    {
        var returns = RentalReturnLedger.Confirmed(db, Company, Branch);
        return Local(db.RentalBookings).AsNoTracking().Where(row =>
            row.Ends == day && row.Confirmed != null && row.Cancelled == null && row.OrderId.HasValue
            && Units.Any(unit => unit.Id == row.ClientUnitId && unit.Active)
            && Orders.Any(order => order.Id == row.OrderId && order.ClientUnitId == row.ClientUnitId && !order.Archived && order.Closed == null)
            && Local(db.WorkEvents).Any(entry => entry.OrderId == row.OrderId && entry.Stage == RentalDeliveries.StageKey && !entry.Held)
            && Local(db.Reservations).Count(unit => unit.OrderId == row.OrderId)
                > (returns.Where(entry => entry.Order == row.OrderId).Sum(entry => entry.Quantity) ?? 0));
    }

    private sealed class DueCharge
    {
        public Guid Client { get; init; }
        public Guid? Order { get; init; }
        public Guid Receivable { get; init; }
        public int Part { get; init; }
        public ushort Sequence { get; init; }
    }

    private IQueryable<DueCharge> DuePayments(DateOnly day) =>
        from part in Local(db.WorkshopReceivableParts).AsNoTracking()
        join charge in Local(db.WorkshopReceivables).AsNoTracking() on part.ReceivableId equals charge.Id
        where part.DueOn == day && part.Received < part.Amount && charge.CancelledAt == null && charge.Received < charge.Amount
            && Units.Any(unit => unit.Id == charge.ClientUnitId && unit.Active)
            && (charge.OrderId == null || Orders.Any(order => order.Id == charge.OrderId && !order.Archived && order.ClientUnitId == charge.ClientUnitId))
        select new DueCharge { Client = charge.ClientUnitId, Order = charge.OrderId, Receivable = charge.Id,
            Part = part.Number, Sequence = charge.SequenceNumber };

    private async Task AddDailyReminderAsync(RentalDailyReminderSettings policy, DateOnly day, DateTimeOffset now, DueItem source, CancellationToken ct)
    {
        var kind = source.Receivable.HasValue ? "parcela" : "locacao";
        var id = DailyId(FormattableString.Invariant($"{Company:D}/{Branch:D}/{day:yyyy-MM-dd}/{kind}/{(source.Receivable ?? source.Order):D}/{source.Part}"));
        if (db.RentalReminders.Local.Any(row => row.Id == id)
            || await Local(db.RentalReminders).AnyAsync(row => row.Id == id, ct)) return;

        var recipient = await DailyRecipientAsync(source.Client, policy.Channel, ct);
        var delivery = policy.Channel != Panel && recipient is not null;
        var fallback = policy.Channel != Panel && !delivery;
        var subject = source.Receivable.HasValue ? $"Vencimento da cobrança {source.Code} · parcela {source.Part}"
            : $"Fim da locação {source.Code}";
        var note = source.Receivable.HasValue
            ? $"A parcela {source.Part} da cobrança {source.Code} vence em {day.ToString("dd/MM/yyyy", Brazilian)}."
            : $"O prazo da locação {source.Code} termina em {day.ToString("dd/MM/yyyy", Brazilian)}.";
        if (fallback) note += " Confira o canal e o contato do cliente antes de enviar uma mensagem.";
        var reminder = new RentalReminder
        {
            Id = id, CompanyId = Company, BranchId = Branch, AuthorId = policy.OwnerId, ClientUnitId = source.Client,
            OrderId = source.Order, ReceivableId = source.Receivable, Financial = source.Receivable.HasValue,
            AutomaticOn = day, AutomaticPart = source.Part, Subject = subject, Note = note,
            Channel = delivery ? policy.Channel : Panel, ContactId = recipient?.Contact, Recipient = recipient?.Address ?? "",
            Due = now
        };
        if (delivery)
        {
            var job = new QueuedJob { CompanyId = Company, BranchId = Branch, Kind = JobKind,
                Available = now, Payload = JsonSerializer.Serialize(new Dispatch(id)) };
            db.Jobs.Add(job);
            reminder.JobId = job.Id;
        }
        db.RentalReminders.Add(reminder);
        policy.LastCreated++;
        if (fallback) policy.LastFallbacks++;
        audit.Log(id, DailyCreated);
    }

    private async Task<DailyRecipient?> DailyRecipientAsync(Guid client, string channel, CancellationToken ct)
    {
        if (channel == Panel || !access.Unit.Can(Permission.Clients) || !channels.Supports(Branch, channel)) return null;
        if (channel == Email)
        {
            var email = await Units.Where(row => row.Id == client && row.Active).Select(row => row.Email).SingleOrDefaultAsync(ct);
            return MailAddress.TryCreate(email, out var parsed) && string.Equals(email, parsed.Address, StringComparison.OrdinalIgnoreCase)
                ? new(null, parsed.Address) : null;
        }

        var contacts = await Local(db.ClientContacts).AsNoTracking().Where(row => row.ClientUnitId == client && row.Active
            && (row.PreferredChannel == "" || row.PreferredChannel == WhatsApp))
            .Select(row => new { row.Id, row.Phone, row.PreferredChannel }).ToArrayAsync(ct);
        var valid = contacts.Select(row => new { row.Id, Phone = WhatsAppWebhook.BrazilianPhone(row.Phone), row.PreferredChannel })
            .Where(row => row.Phone != null).ToArray();
        var preferred = valid.Where(row => row.PreferredChannel == WhatsApp).ToArray();
        var chosen = preferred.Length == 1 ? preferred[0] : preferred.Length == 0 && valid.Length == 1 ? valid[0] : null;
        return chosen?.Phone is { } phone ? new(chosen.Id, phone) : null;
    }

    private async Task<bool> DailyStillValidAsync(RentalReminder row, CancellationToken ct)
    {
        var day = row.AutomaticOn!.Value;
        if (day != LocalDay(ReminderNow) || !await DailySettings(Company, Branch).AnyAsync(policy => policy.Enabled, ct)) return false;
        var valid = row.ReceivableId.HasValue
            ? await DuePayments(day).AnyAsync(item => item.Receivable == row.ReceivableId && item.Part == row.AutomaticPart
                && item.Client == row.ClientUnitId && item.Order == row.OrderId, ct)
            : await DueRentals(day).AnyAsync(item => item.OrderId == row.OrderId && item.ClientUnitId == row.ClientUnitId, ct);
        if (!valid) return false;
        var recipient = await DailyRecipientAsync(row.ClientUnitId, row.Channel, ct);
        return recipient is not null && recipient.Contact == row.ContactId
            && string.Equals(recipient.Address, row.Recipient, StringComparison.OrdinalIgnoreCase);
    }

    private void ExpireDaily(RentalReminder row, string reason)
    {
        row.Cancelled = ReminderNow;
        row.Version++;
        audit.Log(row.Id, DailyExpired, detail: reason);
    }

    private async Task EnqueueDailyAsync(RentalDailyReminderSettings policy, DateOnly day, DateTimeOffset at, CancellationToken ct)
    {
        var id = DailyId(FormattableString.Invariant($"{DailyJobKind}/{policy.CompanyId:D}/{policy.BranchId:D}/{policy.Version}/{day:yyyy-MM-dd}"));
        if (db.Jobs.Local.Any(row => row.Id == id) || await db.Jobs.IgnoreQueryFilters().AnyAsync(row =>
            row.CompanyId == policy.CompanyId && row.BranchId == policy.BranchId && row.Id == id, ct)) return;
        db.Jobs.Add(new QueuedJob
        {
            Id = id, CompanyId = policy.CompanyId, BranchId = policy.BranchId, Kind = DailyJobKind,
            Available = at, Payload = JsonSerializer.Serialize(new DailyPlan(policy.Version, day))
        });
    }

    private IQueryable<RentalDailyReminderSettings> DailySettings(Guid company, Guid branch) =>
        db.RentalDailyReminderSettings.IgnoreQueryFilters().Where(row => row.CompanyId == company && row.BranchId == branch);

    private static DateTimeOffset DailyNext(RentalDailyReminderSettings settings, DateTimeOffset now)
    {
        var today = LocalDay(now);
        var at = DailyTime(settings, settings.LastDay >= today ? today.AddDays(1) : today);
        return at > now ? at : now;
    }

    private static DateTimeOffset DailyTime(RentalDailyReminderSettings settings, DateOnly day) =>
        new(day.ToDateTime(TimeOnly.MinValue).AddMinutes(settings.MinuteOfDay), Brasilia);
    private static DateOnly LocalDay(DateTimeOffset now) => DateOnly.FromDateTime(now.ToOffset(Brasilia).Date);
    private static Guid DailyId(string key) => new(SHA256.HashData(Encoding.UTF8.GetBytes(key)).AsSpan(0, 16));
}
