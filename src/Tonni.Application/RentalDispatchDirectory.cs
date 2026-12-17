using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record RentalDispatchFilter(string? Search, string? Status, string? Type, DateOnly? From, DateOnly? To, int Page = 1);
public sealed record RentalDispatchCounts(int Pending, int Dispatched, int Overdue);
public sealed record RentalDispatchRow(Guid Order, string Code, string Title, string Client, string Type, string Status,
    DateOnly? PlannedDay, DateTimeOffset? Appointment, DateOnly? DispatchedOn, Guid? Delivery, IReadOnlyList<RentalEquipmentReference> Assets);
public sealed record RentalDispatchPage(IReadOnlyList<RentalDispatchRow> Rows, RentalDispatchCounts Counts, int Page, bool More);

public sealed partial class RentalDeliveries
{
    public const string HandoffPath = "/operacao/saidas";
    public const string HandoffTitle = "Retiradas e saídas";
    public const string PendingDispatch = "pendentes";
    public const string FinishedDispatch = "despachados";
    public const string LateDispatch = "atrasados";
    public const string PickupFilter = "loja";
    public const string DeliveryFilter = "obra";

    public async Task<RentalDispatchPage> ListDispatchesAsync(RentalDispatchFilter filter, CancellationToken ct)
    {
        Require();
        var stage = await work.FindStageAsync(StageKey, ct);
        var status = string.IsNullOrEmpty(filter.Status) ? null : filter.Status;
        var type = string.IsNullOrEmpty(filter.Type) ? null : filter.Type;
        if (status is not (null or PendingDispatch or FinishedDispatch or LateDispatch)) throw new InvalidData("Selecione uma situação de saída válida.");
        if (type is not (null or PickupFilter or DeliveryFilter)) throw new InvalidData("Selecione um tipo de saída válido.");
        if (filter.From?.Year is < 2000 or > 2100 || filter.To?.Year is < 2000 or > 2100 || filter.From > filter.To)
            throw new InvalidData("Informe um intervalo válido entre 2000 e 2100.");
        var search = CompanyService.Text(filter.Search, "Busca", 150, false);
        if (!await DbScope.LockActiveBranchAsync(db, Company, Branch, ct, shared: true)) throw new MissingRecord();
        var atHandoff = await work.PendingStageOrdersAsync(stage, ct);
        var handoffs = Applied.Where(row => row.Stage == StageKey);
        var reservations = DirectoryReservations;
        var bookings = RentalBookings.Within(db, Company, Branch).AsNoTracking();

        var rows = from order in Orders.AsNoTracking()
                   where !order.Archived
                   join unit in db.ClientUnits.AsNoTracking() on order.ClientUnitId equals unit.Id
                   join client in db.Clients.AsNoTracking() on unit.ClientId equals client.Id
                   join booking in bookings on (Guid?)order.Id equals booking.OrderId into bookingMatch
                   from booking in bookingMatch.DefaultIfEmpty()
                   join plan in Local.AsNoTracking().Where(row => row.Cancelled == null) on order.Id equals plan.OrderId into deliveryMatch
                   from plan in deliveryMatch.DefaultIfEmpty()
                   let reportedDay = ReportedOpenings(db).Where(quote => quote.CompanyId == order.CompanyId && quote.BranchId == order.BranchId
                        && quote.OrderId == order.Id && quote.ClientUnitId == order.ClientUnitId
                        && !Local.Any(delivery => delivery.OrderId == order.Id))
                       .Select(quote => TonniDb.TextDate(TonniDb.JsonText(quote.Snapshot, "$.Opening.DeliveryDay"))).FirstOrDefault()
                   let dispatched = handoffs.Any(row => row.OrderId == order.Id)
                   where dispatched || atHandoff.Any(row => row.Id == order.Id) && (booking == null || booking.Cancelled == null)
                   let actualType = handoffs.Where(row => row.OrderId == order.Id).OrderByDescending(row => row.Created).ThenByDescending(row => row.Id)
                       .Select(row => TonniDb.JsonText(row.Values, "$.tipo")).FirstOrDefault()
                   select new DispatchEntry
                   {
                       Order = order.Id, Number = order.SequenceNumber, Title = order.Title, Client = client.Name, Document = client.TaxId,
                       Booking = booking == null ? null : booking.Id,
                       BookingStart = booking != null ? booking.Starts : reservations.Where(row => row.OrderId == order.Id).Min(row => (DateOnly?)row.Starts),
                       Delivery = plan == null ? null : plan.Id, Appointment = plan == null ? null : plan.ScheduledAt, ReportedDay = reportedDay,
                       Dispatched = dispatched,
                       DispatchDay = handoffs.Where(row => row.OrderId == order.Id).OrderByDescending(row => row.Created).ThenByDescending(row => row.Id)
                           .Select(row => TonniDb.TextDate(TonniDb.JsonText(row.Values, "$.data"))).FirstOrDefault(),
                       Site = dispatched ? actualType == SiteDelivery || actualType == null && plan != null && plan.CompletedEventId != null : plan != null || reportedDay != null
                   };

        if (search.Length > 0)
        {
            var number = RecordCode.Parse(search, RecordCode.OrderPrefix);
            var document = search.All(ch => char.IsAsciiDigit(ch) || ch is '.' or '/' or '-' or ' ')
                ? string.Concat(search.Where(char.IsAsciiDigit)) : "";
            var (assetOrders, assetBookings) = FindDirectoryEquipment(search);
            rows = rows.Where(row => row.Number == number || row.Client.Contains(search) || row.Title.Contains(search)
                || ((document.Length == 11 || document.Length == 14) && row.Document == document)
                || assetBookings.Any(id => id == row.Booking) || assetOrders.Contains(row.Order));
        }
        if (type is not null) rows = rows.Where(row => row.Site == (type == DeliveryFilter));
        if (filter.From is { } from)
        {
            var local = from.ToDateTime(TimeOnly.MinValue);
            var utc = ClimateAgenda.At(from, TimeOnly.MinValue);
            rows = rows.Where(row => row.Dispatched ? row.DispatchDay >= local
                : row.Appointment.HasValue ? row.Appointment >= utc : row.ReportedDay.HasValue ? row.ReportedDay >= local : row.BookingStart >= from);
        }
        if (filter.To is { } to)
        {
            var local = to.ToDateTime(TimeOnly.MinValue);
            var utcEnd = ClimateAgenda.At(to.AddDays(1), TimeOnly.MinValue);
            rows = rows.Where(row => row.Dispatched ? row.DispatchDay <= local
                : row.Appointment.HasValue ? row.Appointment < utcEnd : row.ReportedDay.HasValue ? row.ReportedDay <= local : row.BookingStart <= to);
        }

        var today = RentalAvailability.Today;
        var startOfDay = ClimateAgenda.At(today, TimeOnly.MinValue);
        var localToday = today.ToDateTime(TimeOnly.MinValue);
        var pending = rows.Where(row => !row.Dispatched);
        var finished = rows.Where(row => row.Dispatched);
        var overdue = pending.Where(row => row.Appointment.HasValue ? row.Appointment < startOfDay
            : row.ReportedDay.HasValue ? row.ReportedDay < localToday : row.BookingStart < today);
        var counts = new RentalDispatchCounts(await pending.CountAsync(ct), await finished.CountAsync(ct), await overdue.CountAsync(ct));
        var selected = status switch { PendingDispatch => pending, FinishedDispatch => finished, LateDispatch => overdue, _ => rows };
        var page = Math.Clamp(filter.Page, 1, 2200);
        const int size = RentalAvailability.PageSize;
        var entries = await selected.OrderBy(row => row.Dispatched)
            .ThenByDescending(row => !row.Dispatched && (row.Appointment.HasValue ? row.Appointment < startOfDay
                : row.ReportedDay.HasValue ? row.ReportedDay < localToday : row.BookingStart < today))
            .ThenByDescending(row => row.Number).Skip((page - 1) * size).Take(size + 1).ToArrayAsync(ct);

        var shown = entries.Take(size).ToArray();
        var equipment = await ReadDirectoryEquipmentAsync(shown.Select(row => (row.Order, row.Booking)).ToArray(), ct);

        var result = shown.Select(row =>
        {
            var day = row.Appointment is { } appointment ? ClimateAgenda.LocalDay(appointment)
                : row.ReportedDay is { } reported ? DateOnly.FromDateTime(reported) : row.BookingStart;
            var situation = row.Dispatched ? "Despachada" : day < today ? "Atrasada" : "Pendente";
            return new RentalDispatchRow(row.Order, RecordCode.Format(row.Number, RecordCode.OrderPrefix), row.Title, row.Client,
                row.Site ? SiteDelivery : StorePickup, situation, day, row.Appointment,
                row.DispatchDay is { } actual ? DateOnly.FromDateTime(actual) : null, row.Delivery, equipment[row.Order]);
        }).ToArray();
        audit.Log(Branch, "locacao.saidas_consultar");
        await db.SaveChangesAsync(ct);
        return new(result, counts, page, entries.Length > size);
    }

    private sealed class DispatchEntry
    {
        public Guid Order { get; init; }
        public ushort Number { get; init; }
        public string Title { get; init; } = "";
        public string Client { get; init; } = "";
        public string? Document { get; init; }
        public Guid? Booking { get; init; }
        public DateOnly? BookingStart { get; init; }
        public Guid? Delivery { get; init; }
        public DateTimeOffset? Appointment { get; init; }
        public DateTime? ReportedDay { get; init; }
        public bool Dispatched { get; init; }
        public DateTime? DispatchDay { get; init; }
        public bool Site { get; init; }
    }
}
