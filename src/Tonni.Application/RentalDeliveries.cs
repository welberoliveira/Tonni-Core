using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record RentalDeliveryInput(Guid Operation, Guid Order, string? Address, DateOnly? Day, TimeOnly? Time, Guid Responsible, int Version = 0);
public sealed record RentalDeliveryOption(Guid Order, string Code, string Client, DateOnly Starts, DateOnly Ends, Guid? Assigned);
public sealed record RentalDeliveryView(Guid Id, Guid Order, string Code, string Client, DateTimeOffset ScheduledAt, string Address,
    Guid ResponsibleId, string Responsible, string Status, int Version, Guid? Event, DateTimeOffset? Cancelled, string CancellationReason);
public sealed record RentalDeliveryPage(IReadOnlyList<RentalDeliveryView> Rows, int Page, bool More);
public sealed record RentalDeliveryFilter(DateOnly? From, DateOnly? Until, Guid? Order, string? Search, string? Status, int Page = 1);

public sealed partial class RentalDeliveries(TonniDb db, Access access, AccessService audit, Product product, WorkService work, TeamAdministration team)
{
    public const string Title = "Agenda de entregas";
    public const string StageKey = "saidas";
    public const string Planned = "Agendada";
    public const string Completed = "Entregue";
    public const string Cancelled = "Cancelada";
    public const string StorePickup = "Retirada em loja";
    public const string SiteDelivery = "Entrega na obra";
    public static IReadOnlyList<string> States { get; } = [Planned, Completed, Cancelled];
    private Guid Company => access.CompanyId;
    private Guid Branch => access.BranchId;
    private Guid Actor => access.User.Id;
    public bool CanManage => access.Unit.Administrator && access.Unit.Can(Permission.Operations);
    private IQueryable<WorkOrder> Orders => db.Orders.Where(row => row.CompanyId == Company && row.BranchId == Branch
        && (access.Unit.Administrator || row.AssignedId == Actor));
    private IQueryable<RentalDelivery> Local => db.RentalDeliveries.Where(row => row.CompanyId == Company && row.BranchId == Branch);
    private IQueryable<RentalDelivery> Visible => Local.Where(row => Orders.Any(order => order.Id == row.OrderId));
    private IQueryable<WorkEvent> Applied => db.WorkEvents.AsNoTracking().Where(row => row.CompanyId == Company && row.BranchId == Branch && !row.Held);

    private sealed class Source
    {
        public WorkOrder Order { get; init; } = null!;
        public RentalBooking Booking { get; init; } = null!;
        public string Client { get; init; } = "";
    }

    private IQueryable<Source> Contracts =>
        from order in Orders.AsNoTracking()
        join booking in RentalBookings.Within(db, Company, Branch).AsNoTracking() on (Guid?)order.Id equals booking.OrderId
        join local in db.ClientUnits.AsNoTracking() on order.ClientUnitId equals local.Id
        join client in db.Clients.AsNoTracking() on local.ClientId equals client.Id
        where booking.Confirmed != null && Applied.Any(row => row.OrderId == order.Id && row.Stage == "contratos")
        select new Source { Order = order, Booking = booking, Client = client.Name };

    public void Require(bool manage = false)
    {
        if (product.Slug != "locacao") throw new MissingRecord();
        access.Require(Permission.Operations);
        if (manage) access.RequireAdmin();
    }

    private async Task LockAsync(CancellationToken ct)
    {
        Require(manage: true);
        if (!await DbScope.LockActiveBranchAsync(db, Company, Branch, ct)) throw new MissingRecord();
    }

    public async Task<IReadOnlyList<RentalDeliveryOption>> ContractOptionsAsync(Guid? include, CancellationToken ct)
    {
        Require(manage: true);
        var rows = await Contracts.Where(row => row.Order.Id == include
            || !row.Order.Archived && row.Order.Closed == null && row.Booking.Cancelled == null && row.Booking.Ends > RentalAvailability.Today
            && !Local.Any(plan => plan.OrderId == row.Order.Id)
            && !ReportedOpenings(db).Any(quote => quote.CompanyId == row.Order.CompanyId && quote.BranchId == row.Order.BranchId
                && quote.OrderId == row.Order.Id && quote.ClientUnitId == row.Order.ClientUnitId)
            && !Applied.Any(entry => entry.OrderId == row.Order.Id && entry.Stage == StageKey))
            .OrderBy(row => row.Booking.Starts).ThenBy(row => row.Order.SequenceNumber).ToListAsync(ct);
        return rows.Select(row => new RentalDeliveryOption(row.Order.Id, row.Order.Number, row.Client, row.Booking.Starts, row.Booking.Ends,
            row.Order.AssignedId)).ToArray();
    }

    public async Task<RentalDeliveryInput?> OpeningSuggestionAsync(Guid orderId, CancellationToken ct)
    {
        Require(manage: true);
        var order = await Orders.AsNoTracking().SingleOrDefaultAsync(row => row.Id == orderId, ct) ?? throw new MissingRecord();
        var quote = await RentalQuotes.ForOrder(db, order).AsNoTracking().SingleOrDefaultAsync(row => !row.Archived
            && row.State == RentalQuotes.Approved, ct);
        if (quote is null || RentalQuotes.ReadSnapshot(quote.Snapshot).Opening is not { DeliveryDay: DateOnly day } plan) return null;
        return new(Guid.NewGuid(), orderId, quote.Site, day < RentalAvailability.Today ? RentalAvailability.Today : day,
            plan.DeliveryTime, plan.DeliveryResponsible.GetValueOrDefault());
    }

    public Task<IReadOnlyList<TeamMember>> PeopleAsync(CancellationToken ct)
    {
        Require(manage: true);
        return team.AssigneesAsync(ct);
    }

    public async Task<Guid?> FindForOrderAsync(Guid order, CancellationToken ct)
    {
        Require();
        return await Visible.Where(row => row.OrderId == order).Select(row => (Guid?)row.Id).SingleOrDefaultAsync(ct);
    }

    private sealed class Entry
    {
        public RentalDelivery Delivery { get; init; } = null!;
        public ushort Number { get; init; }
        public string Client { get; init; } = "";
        public RentalDeliveryView Describe()
        {
            var row = Delivery;
            return new(row.Id, row.OrderId, RecordCode.Format(Number, RecordCode.OrderPrefix), Client, row.ScheduledAt, row.Address, row.ResponsibleId,
                row.Responsible, row.CompletedEventId.HasValue ? Completed : row.Cancelled.HasValue ? Cancelled : Planned,
                row.Version, row.CompletedEventId, row.Cancelled, row.CancellationReason);
        }
    }

    private IQueryable<Entry> Rows =>
        from delivery in Local.AsNoTracking()
        join order in Orders.AsNoTracking() on delivery.OrderId equals order.Id
        join local in db.ClientUnits.AsNoTracking() on order.ClientUnitId equals local.Id
        join client in db.Clients.AsNoTracking() on local.ClientId equals client.Id
        select new Entry { Delivery = delivery, Number = order.SequenceNumber, Client = client.Name };

    public async Task<RentalDeliveryPage> ListAsync(RentalDeliveryFilter filter, CancellationToken ct)
    {
        Require();
        if (filter.From is { Year: < 2000 or > 2100 } || filter.Until is { Year: < 2000 or > 2100 } || filter.Until < filter.From)
            throw new InvalidData("Informe um intervalo válido entre 2000 e 2100.");
        var rows = Rows;
        if (filter.Order is Guid order)
        {
            if (!await Orders.AnyAsync(row => row.Id == order, ct)) throw new MissingRecord();
            rows = rows.Where(row => row.Delivery.OrderId == order);
        }
        if (filter.From is { } from)
        {
            var first = ClimateAgenda.At(from, TimeOnly.MinValue);
            rows = rows.Where(row => row.Delivery.ScheduledAt >= first);
        }
        if (filter.Until is { } until)
        {
            var end = ClimateAgenda.At(until.AddDays(1), TimeOnly.MinValue);
            rows = rows.Where(row => row.Delivery.ScheduledAt < end);
        }
        rows = filter.Status switch
        {
            null or "" => rows,
            Planned => rows.Where(row => row.Delivery.Cancelled == null && row.Delivery.CompletedEventId == null),
            Completed => rows.Where(row => row.Delivery.CompletedEventId != null),
            Cancelled => rows.Where(row => row.Delivery.Cancelled != null),
            _ => throw new InvalidData("Selecione uma situação válida.")
        };
        var term = CompanyService.Text(filter.Search, "Busca", 150, false);
        if (term.Length != 0)
        {
            var number = RecordCode.Parse(term, RecordCode.OrderPrefix);
            rows = rows.Where(row => row.Number == number || row.Client.Contains(term)
                || row.Delivery.Address.Contains(term) || row.Delivery.Responsible.Contains(term));
        }
        var page = Math.Clamp(filter.Page, 1, 2200);
        var result = await rows.OrderBy(row => row.Delivery.ScheduledAt).ThenBy(row => row.Number).Skip((page - 1) * RentalAvailability.PageSize)
            .Take(RentalAvailability.PageSize + 1).ToListAsync(ct);
        return new(result.Take(RentalAvailability.PageSize).Select(row => row.Describe()).ToArray(), page, result.Count > RentalAvailability.PageSize);
    }

    public async Task<RentalDeliveryView> ReadAsync(Guid id, CancellationToken ct)
    {
        Require();
        var row = await Rows.SingleOrDefaultAsync(row => row.Delivery.Id == id, ct) ?? throw new MissingRecord();
        return row.Describe();
    }

    public async Task<Guid> SaveAsync(Guid? id, RentalDeliveryInput input, CancellationToken ct)
    {
        await LockAsync(ct);
        if (input.Order == Guid.Empty || input.Day is not { Year: >= 2000 and <= 2100 } day || input.Time is not TimeOnly time
            || input.Responsible == Guid.Empty)
            throw new InvalidData("Informe contrato, data, horário e responsável.");
        var key = id ?? input.Operation;
        if (key == Guid.Empty) throw new InvalidData("Identifique a operação de agendamento.");
        var address = CompanyService.Text(input.Address, "Endereço local", 300);
        var scheduled = ClimateAgenda.At(day, new TimeOnly(time.Hour, time.Minute));
        var hash = RentalPricing.Hash(new { input.Order, address, scheduled, input.Responsible });
        var row = await Visible.SingleOrDefaultAsync(row => row.Id == key, ct);
        if (id is null && row is not null) return row.CreateHash == hash ? key : throw new ConcurrentEdit("O identificador já foi usado.");
        if (id.HasValue && row is null) throw new MissingRecord();
        var order = await Orders.SingleOrDefaultAsync(row => row.Id == input.Order, ct) ?? throw new MissingRecord();
        var source = await Contracts.SingleOrDefaultAsync(row => row.Order.Id == input.Order, ct)
            ?? throw new InvalidData("Registre o contrato e confirme a reserva antes de agendar a entrega.");
        if (source.Booking.Cancelled.HasValue || !await work.MayScheduleStageAsync(order, StageKey, ct)
            || await Applied.AnyAsync(row => row.OrderId == order.Id && row.Stage == StageKey, ct))
            throw new InvalidData("Agende somente contratos que ainda aguardam a saída dos equipamentos.");
        if (day < source.Booking.Starts || day >= source.Booking.Ends)
            throw new InvalidData("A entrega precisa ocorrer entre o início da reserva e a véspera da devolução.");
        if (row is null && await ReportedOpenings(db).AnyAsync(quote => quote.CompanyId == order.CompanyId
            && quote.BranchId == order.BranchId && quote.OrderId == order.Id && quote.ClientUnitId == order.ClientUnitId, ct))
            throw new InvalidData("Confirme pela etapa de saída a entrega informada na abertura da locação.");
        if (day < RentalAvailability.Today) throw new InvalidData("Agende a entrega a partir de hoje.");
        if (row is not null)
        {
            if (row.Version != input.Version) throw new ConcurrentEdit();
            if (row.CompletedEventId.HasValue || row.OrderId != input.Order || row.BookingId != source.Booking.Id)
                throw new InvalidData("Mantenha o contrato da agenda. Entregas concluídas permanecem no histórico.");
        }
        if (await Local.AnyAsync(item => item.OrderId == order.Id && item.Id != key, ct))
            throw new ConcurrentEdit("O contrato já tem uma entrega. Abra a ficha para consultar ou reagendar.");
        if (await db.WorkApprovals.AnyAsync(item => item.CompanyId == Company && item.BranchId == Branch && item.OrderId == order.Id
            && item.Approved == null, ct)) throw new InvalidData("Decida a aprovação pendente antes de alterar a agenda.");
        var member = (await PeopleAsync(ct)).SingleOrDefault(item => item.Account == input.Responsible)
            ?? throw new InvalidData("Selecione um responsável ativo da filial.");
        if (await Local.AnyAsync(item => item.Id != key && item.ResponsibleId == input.Responsible && item.ScheduledAt == scheduled
            && item.Cancelled == null && item.CompletedEventId == null, ct))
            throw new ConcurrentEdit("O responsável já tem uma entrega agendada nesse horário.");
        var units = await ActiveUnits(db, order).AsNoTracking().ToArrayAsync(ct);
        await CheckUnitsAsync(db, order, source.Booking, units, day, ct);
        var auditDetail = row is null ? null : $"{UiTime(row.ScheduledAt)} → {UiTime(scheduled)}";
        if (row is null)
        {
            row = new() { Id = key, CompanyId = Company, BranchId = Branch, OrderId = order.Id, BookingId = source.Booking.Id,
                Created = DateTimeOffset.UtcNow, CreateHash = hash };
            db.RentalDeliveries.Add(row);
        }
        else row.Version++;
        row.Address = address;
        row.ScheduledAt = scheduled;
        row.ResponsibleId = member.Account;
        row.Responsible = member.Name;
        row.Cancelled = null;
        row.CancellationReason = "";
        order.AssignedId = member.Account;
        order.Version++;
        await RentalCalendar.EnqueueAsync(db, Company, Branch, row.Id, RentalCalendar.Delivery, ct);
        audit.Log(key, id.HasValue ? "locacao.entrega_reagendar" : "locacao.entrega_agendar", detail: auditDetail);
        await db.SaveChangesAsync(ct);
        return key;
    }

    public async Task CancelAsync(Guid id, int version, string? reason, CancellationToken ct)
    {
        await LockAsync(ct);
        var row = await Visible.SingleOrDefaultAsync(item => item.Id == id, ct) ?? throw new MissingRecord();
        var note = CompanyService.Text(reason, "Motivo do cancelamento", 500);
        if (row.Cancelled.HasValue && row.CancellationReason == note && row.Version - 1 == version) return;
        if (row.Version != version) throw new ConcurrentEdit();
        if (row.CompletedEventId.HasValue || row.Cancelled.HasValue) throw new InvalidData("Cancele somente uma entrega agendada.");
        var order = await Orders.SingleAsync(item => item.Id == row.OrderId, ct);
        if (await db.WorkApprovals.AnyAsync(item => item.CompanyId == Company && item.BranchId == Branch && item.OrderId == order.Id && item.Approved == null, ct))
            throw new InvalidData("Decida a aprovação pendente antes de cancelar a entrega.");
        Cancel(row, note, audit);
        order.Version++;
        await RentalCalendar.EnqueueAsync(db, Company, Branch, row.Id, RentalCalendar.Delivery, ct);
        await db.SaveChangesAsync(ct);
    }

    internal static IQueryable<RentalQuote> ReportedOpenings(TonniDb db) => db.RentalQuotes.AsNoTracking()
        .Where(quote => !quote.Archived && quote.State == RentalQuotes.Approved
            && TonniDb.JsonText(quote.Snapshot, "$.Opening.Delivery") == RentalOpening.Delivered);

    internal static IQueryable<RentalDelivery> ForOrder(TonniDb db, WorkOrder order) => db.RentalDeliveries
        .Where(row => row.CompanyId == order.CompanyId && row.BranchId == order.BranchId && row.OrderId == order.Id);
    internal static IQueryable<RentalDelivery> PlannedForOrder(TonniDb db, WorkOrder order) =>
        ForOrder(db, order).Where(row => row.Cancelled == null && row.CompletedEventId == null);
    internal static IQueryable<Reservation> ActiveUnits(TonniDb db, WorkOrder order) => db.Reservations
        .Where(row => row.CompanyId == order.CompanyId && row.BranchId == order.BranchId && row.OrderId == order.Id && row.Active);

    internal static async Task CheckUnitsAsync(TonniDb db, WorkOrder order, RentalBooking booking, IReadOnlyList<Reservation> units, DateOnly day, CancellationToken ct)
    {
        if (day.Year is < 2000 or > 2100 || booking.Cancelled.HasValue || booking.Confirmed is null || units.Count == 0
            || units.Any(unit => unit.Starts > day || unit.Ends <= day))
            throw new InvalidData("A saída precisa ocorrer no período de uma reserva ativa, antes da devolução prevista.");
        foreach (var unit in units)
        {
            if (await DbScope.ArchivedAssetAsync(db, order.CompanyId, order.BranchId, unit.Asset, ct))
                throw new InvalidData("Restaure os equipamentos arquivados antes de registrar a saída.");
            await RentalAvailability.CheckReservationAsync(db, order, unit.Asset, day, day.AddDays(1), ct, booking.Id, ignoreOwnOrder: true);
        }
    }

    internal static string UiTime(DateTimeOffset value) => $"{ClimateAgenda.LocalDay(value):dd/MM/yyyy} · {ClimateAgenda.LocalTime(value):HH:mm}";

    internal static void Cancel(RentalDelivery row, string reason, AccessService audit)
    {
        row.Cancelled = DateTimeOffset.UtcNow;
        row.CancellationReason = reason;
        row.Version++;
        audit.Log(row.Id, "locacao.entrega_cancelar", detail: reason);
    }
}
