using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record RentalReturnDirectoryFilter(string? Search, string? Status, DateOnly? From, DateOnly? To, int Page = 1);
public sealed record RentalReturnDirectoryCounts(int Pending, int ReceivedToday, int DueOrLate);
public sealed record RentalReturnDirectoryRow(Guid Order, string Code, string Title, string Client, string Status, DateOnly? Due,
    DateOnly? LastReceived, int ReceivedInPeriod, int ReceivedToday, int? Remaining, IReadOnlyList<RentalEquipmentReference> Assets);
public sealed record RentalReturnDirectoryPage(IReadOnlyList<RentalReturnDirectoryRow> Rows, RentalReturnDirectoryCounts Counts, DateOnly ReferenceDay, int Page, bool More);

public sealed partial class RentalDeliveries
{
    public const string ReturnPath = "/operacao/devolucoes";
    public const string ReturnTitle = "Devoluções de equipamentos";
    public const string PendingReturn = "pendentes";
    public const string ReceivedToday = "recebidos-hoje";
    public const string DueOrLate = "vencidos-e-hoje";
    public const string ReceivedReturn = "recebidos";

    public async Task<RentalReturnDirectoryPage> ListReturnsAsync(RentalReturnDirectoryFilter filter, CancellationToken ct)
    {
        Require();
        await work.FindStageAsync(WorkService.RentalReturnStage, ct);
        var status = string.IsNullOrEmpty(filter.Status) ? null : filter.Status;
        if (status is not (null or PendingReturn or ReceivedToday or DueOrLate or ReceivedReturn))
            throw new InvalidData("Selecione uma situação de devolução válida.");
        if (filter.From?.Year is < 2000 or > 2100 || filter.To?.Year is < 2000 or > 2100 || filter.From > filter.To)
            throw new InvalidData("Informe um intervalo válido entre 2000 e 2100.");
        var search = CompanyService.Text(filter.Search, "Busca", 150, false);
        if (!await DbScope.LockActiveBranchAsync(db, Company, Branch, ct, shared: true)) throw new MissingRecord();

        var today = RentalAvailability.Today;
        var localToday = today.ToDateTime(TimeOnly.MinValue);
        var units = DirectoryReservations;
        var bookings = RentalBookings.Within(db, Company, Branch).AsNoTracking();
        var receipts = RentalReturnLedger.Confirmed(db, Company, Branch);
        var inPeriod = receipts;
        if (filter.From is { } from)
        {
            var local = from.ToDateTime(TimeOnly.MinValue);
            inPeriod = inPeriod.Where(row => row.Day >= local);
        }
        if (filter.To is { } to)
        {
            var local = to.ToDateTime(TimeOnly.MinValue);
            inPeriod = inPeriod.Where(row => row.Day <= local);
        }
        var handoffs = Applied.Where(row => row.Stage == StageKey);
        var rows = from order in Orders.AsNoTracking()
                   where !order.Archived && (handoffs.Any(row => row.OrderId == order.Id) || receipts.Any(row => row.Order == order.Id))
                   join unit in db.ClientUnits.AsNoTracking() on order.ClientUnitId equals unit.Id
                   join client in db.Clients.AsNoTracking() on unit.ClientId equals client.Id
                   join booking in bookings on (Guid?)order.Id equals booking.OrderId into matches
                   from booking in matches.DefaultIfEmpty()
                   where booking == null || booking.Cancelled == null
                   let count = units.Count(row => row.OrderId == order.Id)
                   let totalReceived = receipts.Where(row => row.Order == order.Id).Sum(row => row.Quantity) ?? 0
                   let due = booking != null ? booking.Ends : units.Where(row => row.OrderId == order.Id).Max(row => (DateOnly?)row.Ends)
                   select new ReturnEntry
                   {
                       Order = order.Id, Number = order.SequenceNumber, Title = order.Title, Client = client.Name, Document = client.TaxId,
                       Booking = booking == null ? null : booking.Id, Closed = order.Closed != null,
                       Due = due,
                       Remaining = count == 0 ? null : count - totalReceived,
                       PendingInPeriod = order.Closed == null && count > totalReceived
                           && (!filter.From.HasValue || due >= filter.From) && (!filter.To.HasValue || due <= filter.To),
                       InPeriod = inPeriod.Where(row => row.Order == order.Id).Sum(row => row.Quantity) ?? 0,
                       Today = inPeriod.Where(row => row.Order == order.Id && row.Day == localToday).Sum(row => row.Quantity) ?? 0,
                       Last = inPeriod.Where(row => row.Order == order.Id).Max(row => row.Day)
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

        var pending = rows.Where(row => row.PendingInPeriod);
        var dueOrLate = pending.Where(row => row.Due <= today);
        var receivedToday = rows.Where(row => row.Today > 0);
        var received = rows.Where(row => row.InPeriod > 0);
        var counts = new RentalReturnDirectoryCounts(await pending.CountAsync(ct), await receivedToday.CountAsync(ct), await dueOrLate.CountAsync(ct));
        var selected = status switch
        {
            PendingReturn => pending, DueOrLate => dueOrLate, ReceivedToday => receivedToday, ReceivedReturn => received,
            _ when filter.From.HasValue || filter.To.HasValue => rows.Where(row => row.InPeriod > 0 || row.PendingInPeriod),
            _ => rows
        };
        var page = Math.Clamp(filter.Page, 1, 2200);
        const int size = RentalAvailability.PageSize;
        var entries = await selected.OrderByDescending(row => !row.Closed && row.Remaining > 0)
            .ThenBy(row => !row.Closed && row.Remaining > 0 ? row.Due : null).ThenByDescending(row => row.Last)
            .ThenByDescending(row => row.Number).Skip((page - 1) * size).Take(size + 1).ToArrayAsync(ct);

        var shown = entries.Take(size).ToArray();
        var equipment = await ReadDirectoryEquipmentAsync(shown.Select(row => (row.Order, row.Booking)).ToArray(), ct);
        var result = shown.Select(row => new RentalReturnDirectoryRow(row.Order, RecordCode.Format(row.Number, RecordCode.OrderPrefix),
            row.Title, row.Client, ReturnStatus(row, today), row.Due, row.Last is { } day ? DateOnly.FromDateTime(day) : null,
            row.InPeriod, row.Today, row.Remaining >= 0 ? row.Remaining : null, equipment[row.Order])).ToArray();
        audit.Log(Branch, "locacao.devolucoes_consultar");
        await db.SaveChangesAsync(ct);
        return new(result, counts, today, page, entries.Length > size);
    }

    private static string ReturnStatus(ReturnEntry row, DateOnly today)
    {
        if (row.Remaining is null or < 0) return "Saldo a conferir";
        if (row.Remaining == 0) return "Recebida";
        if (row.Closed) return "Encerrada";
        return row.Due < today ? "Em atraso" : row.Due == today ? "Prevista para hoje" : "Pendente";
    }

    private sealed class ReturnEntry
    {
        public Guid Order { get; init; }
        public ushort Number { get; init; }
        public string Title { get; init; } = "";
        public string Client { get; init; } = "";
        public string? Document { get; init; }
        public Guid? Booking { get; init; }
        public bool Closed { get; init; }
        public DateOnly? Due { get; init; }
        public int? Remaining { get; init; }
        public bool PendingInPeriod { get; init; }
        public int InPeriod { get; init; }
        public int Today { get; init; }
        public DateTime? Last { get; init; }
    }
}
