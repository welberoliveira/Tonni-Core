using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record ExtinguisherOrderPeriod(DateOnly? From, DateOnly? To);
public sealed record ExtinguisherOrderFilter(string? Search = null, string? Status = null, Guid? Technician = null, string? Sort = null,
    ExtinguisherOrderPeriod? Creation = null, ExtinguisherOrderPeriod? Booking = null, ExtinguisherOrderPeriod? Completion = null,
    int Page = 1);
public sealed record ExtinguisherOrderCount(string Status, int Count);
public sealed record ExtinguisherOrderRow(Guid Id, string Code, string Title, string Description, string Client,
    IReadOnlyList<string>? Phones, string? City, DateTimeOffset Created, DateOnly? Scheduled, DateTimeOffset? Closed,
    string Status, decimal? Amount, bool Estimated);
public sealed record ExtinguisherOrderPage(ExtinguisherOrderFilter Filter, bool ShowContacts, bool ShowAmounts, int PageSize,
    int Total, int Count, int Pages, decimal? Amount, decimal? Average, IReadOnlyList<ExtinguisherOrderCount> Counts,
    IReadOnlyList<ExtinguisherOrderRow> Rows);

public sealed class ExtinguisherOrderDirectory(TonniDb db, Access access, AccessService audit, WorkService work, ExtinguisherBoard board)
{
    public const string Open = "abertas";
    public const string Scheduled = "agendadas";
    public const string Finished = "concluidas";
    public const string Archived = "arquivadas";
    public const string Recent = "recentes";
    public const int PageSize = 25;
    public static IReadOnlyDictionary<string, string> Statuses { get; } = new Dictionary<string, string>
        { [""] = "Todas", [Open] = "Abertas", [Scheduled] = "Agendadas", [Finished] = "Concluídas", [Archived] = "Arquivadas" };
    public static IReadOnlyDictionary<string, string> Sorts { get; } = new Dictionary<string, string>
    {
        [Recent] = "Criação mais recente", ["cliente"] = "Cliente de A a Z", ["cliente-desc"] = "Cliente de Z a A",
        ["cidade"] = "Cidade de A a Z", ["cidade-desc"] = "Cidade de Z a A", ["valor"] = "Menor valor", ["valor-desc"] = "Maior valor"
    };

    public async Task<ExtinguisherOrderPage> ReadAsync(ExtinguisherOrderFilter input, CancellationToken ct)
    {
        if (db.ProductSlug != "extintores") throw new MissingRecord();
        access.Require(Permission.Operations);
        var unit = access.Unit;
        var status = input.Status ?? "";
        var sort = input.Sort ?? Recent;
        var showContacts = unit.Can(Permission.Clients);
        var showAmounts = unit.Can(Permission.Finance);
        if (!Statuses.ContainsKey(status)) throw new InvalidData("Selecione uma situação da lista.");
        if (!Sorts.ContainsKey(sort)) throw new InvalidData("Selecione uma ordenação da lista.");
        if ((sort is "cidade" or "cidade-desc") && !showContacts || (sort is "valor" or "valor-desc") && !showAmounts
            || !unit.Administrator && input.Technician is Guid technician && technician != access.User.Id)
            throw new AccessDenied();

        var search = CompanyService.Text(input.Search, "Busca", 150, false);
        var creation = Limits(input.Creation, "criação");
        var booking = Limits(input.Booking, "agendamento");
        var completion = Limits(input.Completion, "conclusão");
        var orders = work.Visible().AsNoTracking();
        if (input.Technician is Guid assignee) orders = orders.Where(row => row.AssignedId == assignee);
        if (creation.From is DateOnly createdFrom)
        {
            var start = WorkService.StartOfDueDay(createdFrom);
            orders = orders.Where(row => row.Created >= start);
        }
        if (creation.To is DateOnly createdTo)
        {
            var end = WorkService.StartOfDueDay(createdTo.AddDays(1));
            orders = orders.Where(row => row.Created < end);
        }
        if (completion.From is DateOnly completedFrom)
        {
            var start = WorkService.StartOfDueDay(completedFrom);
            orders = orders.Where(row => row.Closed >= start);
        }
        if (completion.To is DateOnly completedTo)
        {
            var end = WorkService.StartOfDueDay(completedTo.AddDays(1));
            orders = orders.Where(row => row.Closed < end);
        }

        var linked = board.LinkedAppointments();
        var inPeriod = linked;
        var filterBooking = booking.From.HasValue || booking.To.HasValue;
        if (booking.From is DateOnly bookedFrom) inPeriod = inPeriod.Where(row => row.Day >= bookedFrom);
        if (booking.To is DateOnly bookedTo) inPeriod = inPeriod.Where(row => row.Day <= bookedTo);
        if (filterBooking) orders = orders.Where(row => inPeriod.Any(appointment => appointment.OrderId == row.Id));
        var active = board.ActiveAppointments();
        var clients = db.Clients.AsNoTracking().Where(row => row.CompanyId == access.CompanyId);
        var openings = Local(db.ExtinguisherOrderOpenings);
        var addresses = Local(db.ClientAddresses).Where(row => row.City != "");
        var billing = Local(db.WorkEvents).Where(row => row.Stage == "cobranca" && !row.Held);
        var sequence = RecordCode.Parse(search, RecordCode.OrderPrefix);
        var legacyPattern = RecordCode.LegacyIdPrefix(search, RecordCode.OrderPrefix) is { } fragment ? fragment + "%" : null;
        var directory =
            from order in orders
            join location in Local(db.ClientUnits) on order.ClientUnitId equals location.Id
            join client in clients on location.ClientId equals client.Id
            join opening in openings on order.Id equals opening.OrderId into openingRows
            from opening in openingRows.DefaultIfEmpty()
            let description = opening == null ? "" : opening.Description
            where search == "" || order.SequenceNumber == sequence
                || legacyPattern != null && EF.Functions.Like(order.Id.ToString().Replace("-", ""), legacyPattern)
                || order.Title.Contains(search) || client.Name.Contains(search) || description.Contains(search)
            let state = order.Archived ? Archived : order.Closed != null ? Finished :
                active.Any(appointment => appointment.OrderId == order.Id) ? Scheduled : Open
            let city = !showContacts ? null : (opening == null ? null : addresses.Where(row => row.ClientUnitId == location.Id
                    && row.Id == opening.AddressId).Select(row => row.City).FirstOrDefault())
                ?? addresses.Where(row => row.ClientUnitId == location.Id && row.Active).OrderBy(row => row.Name).ThenBy(row => row.Id)
                    .Select(row => row.City).FirstOrDefault()
            let estimated = showAmounts && opening != null && opening.EstimatedAmount != null
                && order.Amount == 0 && !billing.Any(row => row.OrderId == order.Id)
            let amount = !showAmounts ? (decimal?)null : estimated ? opening!.EstimatedAmount : order.Amount
            select new { Order = order, Location = location.Id, Client = client.Name, Description = description,
                Status = state, City = city, Amount = amount, Estimated = estimated };

        var stats = await directory.GroupBy(row => row.Status).Select(group =>
            new { Status = group.Key, Count = group.Count(), Amount = group.Sum(row => row.Amount) }).ToDictionaryAsync(row => row.Status, ct);
        var counts = new[] { Open, Scheduled, Finished, Archived }
            .Select(key => new ExtinguisherOrderCount(key, stats.GetValueOrDefault(key)?.Count ?? 0)).ToArray();
        var total = counts.Where(row => row.Status != Archived).Sum(row => row.Count);
        var count = status == "" ? total : stats.GetValueOrDefault(status)?.Count ?? 0;
        decimal? totalAmount = !showAmounts ? null : status == ""
            ? stats.Values.Where(row => row.Status != Archived).Sum(row => row.Amount)
            : stats.GetValueOrDefault(status)?.Amount ?? 0m;

        var pages = Math.Max(1, (count - 1) / PageSize + 1);
        var page = Math.Clamp(input.Page, 1, pages);
        var results = directory.Where(row => status == "" ? row.Status != Archived : row.Status == status);
        var ordered = sort switch
        {
            "cliente" => results.OrderBy(row => row.Client),
            "cliente-desc" => results.OrderByDescending(row => row.Client),
            "cidade" => results.OrderBy(row => row.City == null).ThenBy(row => row.City),
            "cidade-desc" => results.OrderBy(row => row.City == null).ThenByDescending(row => row.City),
            "valor" => results.OrderBy(row => row.Amount),
            "valor-desc" => results.OrderByDescending(row => row.Amount),
            _ => results.OrderByDescending(row => row.Order.Created)
        };
        var selected = await ordered.ThenByDescending(row => row.Order.SequenceNumber).ThenBy(row => row.Order.Id)
            .Skip((page - 1) * PageSize).Take(PageSize).Select(row => new
            {
                row.Order.Id, row.Order.SequenceNumber, row.Order.Title, row.Order.Created, row.Order.Closed,
                row.Description, row.Client, row.Location, row.City, row.Amount, row.Estimated, row.Status
            }).ToArrayAsync(ct);
        var ids = selected.Select(row => row.Id).ToArray();
        var contacts = await ExtinguisherReportDirectory.ReadAsync(db, unit, selected.Select(row => row.Location).Distinct().ToArray(), ct);

        var recordedAppointments = new Dictionary<Guid, DateOnly>();
        if (ids.Length > 0)
        {
            var source = filterBooking ? inPeriod : linked;
            var days = await source.Where(row => ids.Contains(row.OrderId!.Value))
                .GroupBy(row => row.OrderId!.Value).Select(group => new { Id = group.Key, Day = group.Min(row => row.Day) }).ToArrayAsync(ct);
            foreach (var row in days) recordedAppointments.Add(row.Id, row.Day);
            if (!filterBooking)
            {
                var pending = await active.Where(row => ids.Contains(row.OrderId!.Value))
                    .GroupBy(row => row.OrderId!.Value).Select(group => new { Id = group.Key, Day = group.Min(row => row.Day) }).ToArrayAsync(ct);
                foreach (var row in pending) recordedAppointments[row.Id] = row.Day;
            }
        }
        var rows = selected.Select(row => new ExtinguisherOrderRow(row.Id, RecordCode.Format(row.SequenceNumber, RecordCode.OrderPrefix),
            row.Title, row.Description, row.Client, showContacts ? contacts.GetValueOrDefault(row.Location)?.Phones ?? [] : null, row.City, row.Created,
            recordedAppointments.TryGetValue(row.Id, out var day) ? day : null, row.Closed, row.Status, row.Amount, row.Estimated)).ToArray();
        audit.Log(access.BranchId, "oficina.ordens_consultar");
        await db.SaveChangesAsync(ct);
        return new(input with { Search = search, Status = status, Sort = sort, Creation = creation, Booking = booking, Completion = completion, Page = page },
            showContacts, showAmounts, PageSize, total, count, pages, totalAmount, count > 0 ? totalAmount / count : null, counts, rows);
    }

    private static ExtinguisherOrderPeriod Limits(ExtinguisherOrderPeriod? input, string name)
    {
        var period = input ?? new(null, null);
        if (period.From is { Year: < 1000 or > 9998 } || period.To is { Year: < 1000 or > 9998 } || period.From > period.To)
            throw new InvalidData($"Confira as datas de {name}.");
        return period;
    }

    private IQueryable<T> Local<T>(DbSet<T> set) where T : class, IBranchRecord =>
        set.AsNoTracking().Where(row => row.CompanyId == access.CompanyId && row.BranchId == access.BranchId);
}
