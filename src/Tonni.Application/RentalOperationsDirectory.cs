using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record RentalOperationsFilter(string? Search, string? Status, DateOnly? From, DateOnly? To, int Page = 1);
public sealed record RentalOperationsCounts(int Rented, int? Quotes, int DueToday, int Overdue);
public sealed record RentalOperationsRow(Guid Id, bool IsQuote, string Code, string Title, string Client, DateOnly? Starts,
    DateOnly? Ends, string Status, int? Remaining);
public sealed record RentalOperationsPage(IReadOnlyList<RentalOperationsRow> Rows, RentalOperationsCounts Counts, int Page, bool More);

public sealed class RentalOperationsDirectory(TonniDb db, Access access, AccessService audit, RentalBookings bookings, RentalQuotes quotes)
{
    public const string Path = "/locacoes";
    public const string Title = "Locações e orçamentos";
    public const string Rented = "locadas";
    public const string Quotes = "orcamentos";
    public const string DueToday = "hoje";
    public const string Overdue = "atrasadas";

    public bool CanReadQuotes => access.Unit.Can(Permission.Finance);

    public async Task<RentalOperationsPage> ListAsync(RentalOperationsFilter filter, CancellationToken ct)
    {
        bookings.Require();
        var status = string.IsNullOrEmpty(filter.Status) ? null : filter.Status;
        if (status is not (null or Rented or Quotes or DueToday or Overdue)) throw new InvalidData("Selecione um filtro da carteira.");
        if (status == Quotes && !CanReadQuotes) throw new AccessDenied();
        if (filter.From?.Year is < 2000 or > 2100 || filter.To?.Year is < 2000 or > 2100)
            throw new InvalidData("Informe datas entre 2000 e 2100.");
        if (filter.From > filter.To) throw new InvalidData("O fim do período deve ser igual ou posterior ao início.");
        var search = CompanyService.Text(filter.Search, "Busca", 150, false);
        var document = search.All(ch => char.IsAsciiDigit(ch) || ch is '.' or '/' or '-' or ' ')
            ? string.Concat(search.Where(char.IsAsciiDigit)) : "";
        var company = access.CompanyId;
        var branch = access.BranchId;
        if (!await DbScope.LockActiveBranchAsync(db, company, branch, ct, shared: true)) throw new MissingRecord();

        var events = db.WorkEvents.AsNoTracking().Where(row => row.CompanyId == company && row.BranchId == branch && !row.Held);
        var contractEvents = events.Where(row => row.Stage == "contratos" || row.Stage == "saidas");
        var scopedBookings = RentalBookings.Within(db, company, branch).AsNoTracking();
        var clientUnits = db.ClientUnits.AsNoTracking().Where(row => row.CompanyId == company && row.BranchId == branch);
        var clients = db.Clients.AsNoTracking().Where(row => row.CompanyId == company);

        var contracts = Filter(Contracts(db, access), search, document, RecordCode.OrderPrefix, filter.From, filter.To);

        var today = RentalAvailability.Today;
        var open = OpenContracts(contracts);
        var due = open.Where(row => row.Ends == today);
        var overdue = open.Where(row => row.Ends < today);
        var rentedCount = await open.CountAsync(ct);
        var dueCount = await due.CountAsync(ct);
        var overdueCount = await overdue.CountAsync(ct);

        IQueryable<DirectoryRow>? proposals = null;
        int? proposalCount = null;
        if (CanReadQuotes)
        {
            proposals = from quote in quotes.DirectoryQuotes()
                        where !quote.Archived && quote.State != RentalQuotes.Declined
                            && !contractEvents.Any(row => row.OrderId == quote.OrderId)
                            && !scopedBookings.Any(row => row.QuoteId == quote.Id && row.Cancelled != null)
                        join unit in clientUnits on quote.ClientUnitId equals unit.Id
                        join client in clients on unit.ClientId equals client.Id
                        select new DirectoryRow
                        {
                            Id = quote.Id, Number = quote.Number, Title = quote.Title, Client = client.Name, Document = client.TaxId,
                            Starts = quote.Starts, Ends = quote.Ends, State = quote.State,
                            Reserved = events.Any(row => row.OrderId == quote.OrderId && row.Stage == "reservas")
                        };
            proposals = Filter(proposals, search, document, "OR", filter.From, filter.To);
            proposalCount = await proposals.CountAsync(ct);
        }

        var selected = status switch { Rented => open, DueToday => due, Overdue => overdue, Quotes => null, _ => contracts };
        var contractCount = status switch
        {
            Rented => rentedCount, DueToday => dueCount, Overdue => overdueCount, Quotes => 0, _ => await contracts.CountAsync(ct)
        };
        var page = Math.Clamp(filter.Page, 1, 2200);
        const int size = RentalAvailability.PageSize;
        var skip = (page - 1) * size;
        var rows = new List<RentalOperationsRow>(size + 1);
        if (selected is not null && skip < contractCount)
        {
            var segment = await selected.OrderByDescending(row => !row.Closed && row.Remaining > 0)
                .ThenBy(row => !row.Closed && row.Remaining > 0 ? row.Ends : null).ThenByDescending(row => row.Number)
                .Skip(skip).Take(size + 1).ToArrayAsync(ct);
            rows.AddRange(segment.Select(row => new RentalOperationsRow(row.Id, false, RecordCode.Format(row.Number, RecordCode.OrderPrefix),
                row.Title, row.Client, row.Starts, row.Ends, ContractStatus(row, today), row.Remaining)));
        }
        if (proposals is not null && (status is null or Quotes) && rows.Count <= size)
        {
            var segment = await proposals.OrderByDescending(row => row.Number).Skip(Math.Max(0, skip - contractCount))
                .Take(size + 1 - rows.Count).ToArrayAsync(ct);
            rows.AddRange(segment.Select(row => new RentalOperationsRow(row.Id, true, RecordCode.Format(row.Number, "OR"),
                row.Title, row.Client, row.Starts, row.Ends, row.Reserved ? "Reservado" : row.State, null)));
        }
        audit.Log(branch, "locacao.carteira_consultar");
        await db.SaveChangesAsync(ct);
        return new(rows.Take(size).ToArray(), new(rentedCount, proposalCount, dueCount, overdueCount), page, rows.Count > size);
    }

    internal static IQueryable<Guid> ActiveClientUnits(TonniDb db, Access access)
    {
        access.Require(Permission.Operations);
        return OpenContracts(Contracts(db, access)).Select(row => row.ClientUnitId);
    }

    private static IQueryable<DirectoryRow> OpenContracts(IQueryable<DirectoryRow> rows) =>
        rows.Where(row => !row.Closed && row.Remaining > 0);

    private static IQueryable<DirectoryRow> Contracts(TonniDb db, Access access)
    {
        var company = access.CompanyId;
        var branch = access.BranchId;
        var events = db.WorkEvents.AsNoTracking().Where(row => row.CompanyId == company && row.BranchId == branch && !row.Held);
        var dispatches = events.Where(row => row.Stage == RentalDeliveries.StageKey);
        var returns = RentalReturnLedger.Confirmed(db, company, branch);
        var bookings = RentalBookings.Within(db, company, branch).AsNoTracking();
        var equipment = db.Reservations.AsNoTracking().Where(row => row.CompanyId == company && row.BranchId == branch);
        var orders = db.Orders.AsNoTracking().Where(row => row.CompanyId == company && row.BranchId == branch
            && !row.Archived && (access.Unit.Administrator || row.AssignedId == access.User.Id));
        var clientUnits = db.ClientUnits.AsNoTracking().Where(row => row.CompanyId == company && row.BranchId == branch);
        var clients = db.Clients.AsNoTracking().Where(row => row.CompanyId == company);
        return from order in orders
               where events.Any(row => row.OrderId == order.Id && (row.Stage == "contratos" || row.Stage == RentalDeliveries.StageKey))
               join unit in clientUnits on order.ClientUnitId equals unit.Id
               join client in clients on unit.ClientId equals client.Id
               join booking in bookings on (Guid?)order.Id equals booking.OrderId into matches
               from booking in matches.DefaultIfEmpty()
               where booking == null || booking.Cancelled == null
               let count = equipment.Count(row => row.OrderId == order.Id)
               let handedOff = dispatches.Any(row => row.OrderId == order.Id)
               let received = returns.Where(row => row.Order == order.Id).Sum(row => row.Quantity) ?? 0
               select new DirectoryRow
               {
                   Id = order.Id, ClientUnitId = unit.Id, Number = order.SequenceNumber, Title = order.Title, Client = client.Name, Document = client.TaxId,
                   Starts = booking != null ? booking.Starts : equipment.Where(row => row.OrderId == order.Id).Min(row => (DateOnly?)row.Starts),
                   Ends = booking != null ? booking.Ends : equipment.Where(row => row.OrderId == order.Id).Max(row => (DateOnly?)row.Ends),
                   HandedOff = handedOff, Closed = order.Closed != null, Remaining = handedOff && count > 0 ? count - received : null
               };
    }

    private static IQueryable<DirectoryRow> Filter(IQueryable<DirectoryRow> rows, string search, string document, string prefix, DateOnly? from, DateOnly? to)
    {
        if (search.Length > 0)
        {
            var code = RecordCode.Parse(search, prefix);
            rows = rows.Where(row => row.Number == code || row.Title.Contains(search) || row.Client.Contains(search)
                || ((document.Length == 11 || document.Length == 14) && row.Document == document));
        }
        if (from.HasValue) rows = rows.Where(row => row.Ends >= from);
        if (to.HasValue) rows = rows.Where(row => row.Starts <= to);
        return rows;
    }

    private static string ContractStatus(DirectoryRow row, DateOnly today)
    {
        if (row.Closed) return "Encerrada";
        if (!row.HandedOff) return "Aguardando retirada";
        if (!row.Remaining.HasValue) return "Em locação · acervo a conferir";
        if (row.Remaining <= 0) return "Devolvida";
        return row.Ends < today ? "Devolução em atraso" : row.Ends == today ? "Devolução hoje" : "Em locação";
    }

    private sealed class DirectoryRow
    {
        public Guid Id { get; init; }
        public Guid ClientUnitId { get; init; }
        public ushort Number { get; init; }
        public string Title { get; init; } = "";
        public string Client { get; init; } = "";
        public string? Document { get; init; }
        public DateOnly? Starts { get; init; }
        public DateOnly? Ends { get; init; }
        public string State { get; init; } = "";
        public bool HandedOff { get; init; }
        public bool Closed { get; init; }
        public bool Reserved { get; init; }
        public int? Remaining { get; init; }
    }
}
