using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed partial class RentalManagementReports
{
    public const string Started = "locacoes-iniciadas";
    public const string Popular = "produtos-mais-locados";
    public const string Occupancy = "ocupacao-frota";
    public const string Duration = "tempo-medio";
    public const string LateReturns = "atrasos-devolucao";
    private const string NoCategory = "Sem categoria";

    private sealed class DispatchFact
    {
        public Guid Order { get; init; }
        public DateTime? Day { get; init; }
    }

    private sealed class DispatchRow
    {
        public Guid Order { get; init; }
        public ushort Number { get; init; }
        public string Client { get; init; } = "";
        public DateTime? Day { get; init; }
        public int Quantity { get; init; }
    }
    private sealed record PhysicalUnit(Guid Order, string Code, bool Active, DateOnly Due, Guid? ReturnEvent, DateOnly? Returned);
    private sealed record InventoryUnit(string Code, string Name, string Category);
    private sealed record ProductGroup(string Name, string Category, string Key);
    private sealed record DurationMeasure(string Category, int Quantity, int Days);
    private sealed record LateRow(Guid Order, DateOnly Due, int Pending, int Returned, int Uncertain, int? Days);

    private IQueryable<WorkOrder> OperationalOrders() => Local(db.Orders)
        .Where(row => (!row.Archived || row.Closed != null) && (access.Unit.Administrator || row.AssignedId == access.User.Id));

    private IQueryable<DispatchFact> Dispatches() =>
        from ev in Local(db.WorkEvents)
        where ev.Stage == RentalDeliveries.StageKey && !ev.Held
        join order in OperationalOrders() on ev.OrderId equals order.Id
        group ev by ev.OrderId into dispatch
        select new DispatchFact
        {
            Order = dispatch.Key,
            Day = dispatch.Min(ev => TonniDb.TextDate(TonniDb.JsonText(ev.Values, "$.data")))
        };

    private IQueryable<DispatchFact> DispatchesBetween(DateOnly from, DateOnly to)
    {
        var first = from.ToDateTime(TimeOnly.MinValue);
        var last = to.ToDateTime(TimeOnly.MinValue);
        return Dispatches().Where(row => row.Day >= first && row.Day <= last);
    }

    private IQueryable<DispatchRow> DispatchDetails(IQueryable<DispatchFact> dispatches)
    {
        var reservations = Local(db.Reservations);
        return from fact in dispatches
               join order in OperationalOrders() on fact.Order equals order.Id
               join branchClient in Local(db.ClientUnits) on order.ClientUnitId equals branchClient.Id
               join client in db.Clients.AsNoTracking() on branchClient.ClientId equals client.Id
               where client.CompanyId == access.CompanyId
               select new DispatchRow { Order = order.Id, Number = order.SequenceNumber, Client = client.Name, Day = fact.Day,
                   Quantity = reservations.Count(row => row.OrderId == order.Id) };
    }

    private IQueryable<PhysicalUnit> PhysicalUnits(IQueryable<Guid> orders) =>
        from row in Local(db.Reservations)
        where orders.Contains(row.OrderId)
        join receipt in Local(db.RentalReturnedUnits) on row.Id equals receipt.Id into matches
        from receipt in matches.DefaultIfEmpty()
        select new PhysicalUnit(row.OrderId, row.Asset, row.Active, receipt == null ? row.Ends : receipt.ExpectedOn,
            receipt == null ? null : receipt.ReturnEventId, receipt == null ? null : receipt.ReturnedOn);

    private IQueryable<RentalLedgerReceipt> ReturnLots() => RentalReturnLedger.Confirmed(db, access.CompanyId, access.BranchId)
        .Where(row => row.Day != null && row.Quantity > 0);

    private async Task<Dictionary<string, InventoryUnit>> ProductInventoryAsync(bool onlyActive, CancellationToken ct)
    {
        var rows = await (from asset in Local(db.Catalog)
                          where !onlyActive || asset.Active
                          join profile in Local(db.RentalAssetProfiles) on asset.Id equals profile.Id into profiles
                          from profile in profiles.DefaultIfEmpty()
                          select new InventoryUnit(asset.Code, asset.Name,
                              profile == null ? "" : profile.ManagedCategory == null ? profile.Category : profile.ManagedCategory.Name)).ToArrayAsync(ct);
        return rows.ToDictionary(row => row.Code, StringComparer.OrdinalIgnoreCase);
    }

    private static ProductGroup ProductFor(IReadOnlyDictionary<string, InventoryUnit> inventory, string code, string? preservedName = null)
    {
        var name = inventory.GetValueOrDefault(code)?.Name ?? preservedName ?? code;
        var category = inventory.GetValueOrDefault(code)?.Category;
        if (string.IsNullOrWhiteSpace(category)) category = NoCategory;
        return new(name, category, $"{category.ToUpperInvariant()}\n{name.ToUpperInvariant()}");
    }

    private async Task<(RentalReportSection[], string, string?, bool)> StartsAsync(RentalReportFilter filter, int offset, int limit, CancellationToken ct)
    {
        var data = DispatchDetails(DispatchesBetween(filter.From, filter.To));
        var rows = await data.OrderByDescending(row => row.Day).ThenByDescending(row => row.Number)
            .Skip(offset).Take(limit + 1).ToArrayAsync(ct);
        var total = await data.CountAsync(ct);
        var units = await data.SumAsync(row => (int?)row.Quantity, ct) ?? 0;
        return ([
            new("Resumo", ["Locações iniciadas", "Unidades entregues"], [new([total, units])]),
            new("Locações iniciadas", ["Ordem", "Cliente", "Saída confirmada", "Unidades"], rows.Take(limit).Select(row =>
                new RentalReportRow([OrderCode(row.Number), row.Client, DateOnly.FromDateTime(row.Day!.Value), row.Quantity], OrderAddress(row.Order))).ToArray())
        ], "A data efetiva da retirada ou entrega determina o início. Cada ordem confirmada é contada uma vez.", null, rows.Length > limit);
    }

    private async Task<(RentalReportSection[], string, string?, bool)> PopularAsync(RentalReportFilter filter, int offset, int limit,
        bool includeAmounts, CancellationToken ct)
    {
        var orders = DispatchesBetween(filter.From, filter.To).Select(row => row.Order);
        var units = await PhysicalUnits(orders).ToArrayAsync(ct);
        var inventory = await ProductInventoryAsync(false, ct);
        var money = includeAmounts && access.Unit.Can(Permission.Finance);
        var prices = new Dictionary<(Guid Order, string Code), decimal>();
        var net = new Dictionary<string, decimal>();
        if (money)
        {
            var quotes = await (from booking in Local(db.RentalBookings)
                                where booking.OrderId != null && orders.Contains(booking.OrderId.Value)
                                join quote in Local(db.RentalQuotes) on booking.QuoteId equals (Guid?)quote.Id
                                select new { Order = booking.OrderId!.Value, quote.Snapshot }).ToArrayAsync(ct);
            foreach (var quote in quotes)
                foreach (var line in RentalQuotes.ReadSnapshot(quote.Snapshot).Lines)
                    prices[(quote.Order, line.Code.ToUpperInvariant())] = line.Price.Subtotal;
            net = ProductTotals(await ProductRevenueAmountsAsync(filter, inventory, ct, orders))
                .ToDictionary(row => row.Product.Key, row => row.Amounts.Net);
        }
        string[] columns = ["Produto", "Categoria", "Unidades locadas", "Locações"];
        if (money) columns = [.. columns, "Unidades com preço discriminado", "Subtotal dos itens no orçamento (R$)", "Receita líquida atribuída (R$)"];
        var groups = units.GroupBy(row => ProductFor(inventory, row.Code).Key)
            .OrderByDescending(group => group.Count()).ThenBy(group => group.Key, StringComparer.Ordinal).ToArray();
        var rows = groups.Skip(offset).Take(limit).Select(group =>
        {
            var product = ProductFor(inventory, group.First().Code);
            object?[] cells = [product.Name, product.Category, group.Count(), group.Select(row => row.Order).Distinct().Count()];
            if (!money) return new RentalReportRow(cells);
            var quoted = group.Select(unit => (unit.Order, unit.Code.ToUpperInvariant())).Where(prices.ContainsKey).Select(key => prices[key]).ToArray();
            return new RentalReportRow([.. cells, quoted.Length, quoted.Length == 0 ? null : quoted.Sum(),
                net.TryGetValue(product.Key, out var received) ? received : null]);
        }).ToArray();
        return ([new("Ranking por saídas confirmadas", columns, rows)],
            "Cada patrimônio entregue conta uma unidade. O agrupamento usa o nome e a categoria atuais do acervo."
            + (money ? " O subtotal usa o orçamento. A receita atribuída usa as baixas e os estornos do período das ordens desse ranking." : ""),
            null, offset + rows.Length < groups.Length);
    }

    private async Task<(RentalReportSection[], string, string?, bool)> OccupancyAsync(DateOnly today, int offset, int limit, CancellationToken ct)
    {
        var inventory = await ProductInventoryAsync(true, ct);
        var day = today.ToDateTime(TimeOnly.MinValue);
        var reservations = Local(db.Reservations);
        var orders = Dispatches().Where(row => row.Day <= day && reservations.Any(unit => unit.OrderId == row.Order && unit.Active))
            .Select(row => row.Order);
        var units = await PhysicalUnits(orders).ToArrayAsync(ct);
        var receipts = (await ReturnLots().Where(row => row.Day <= day && orders.Contains(row.Order)).ToArrayAsync(ct)).ToLookup(row => row.Order);
        var stock = inventory.Values.GroupBy(row => ProductFor(inventory, row.Code).Key)
            .ToDictionary(group => group.Key, group => (Product: ProductFor(inventory, group.First().Code), Count: group.Count(), Occupied: 0, Uncertain: 0));
        foreach (var lease in units.GroupBy(row => row.Order))
        {
            var known = lease.Count(row => row.Returned <= today);
            var anonymous = Math.Max(0, receipts[lease.Key].Sum(row => row.Quantity!.Value) - known);
            var candidates = lease.Where(row => row.Active && !(row.Returned <= today)).ToArray();
            var possible = candidates.Where(row => inventory.ContainsKey(row.Code))
                .GroupBy(row => ProductFor(inventory, row.Code).Key).ToArray();
            foreach (var group in possible)
            {
                var value = stock[group.Key];
                if (anonymous == 0) value.Occupied += group.Count();
                else if (group.Count() == candidates.Length) value.Occupied += Math.Max(0, group.Count() - anonymous);
                else if (anonymous < candidates.Length) value.Uncertain += group.Count();
                stock[group.Key] = value;
            }
        }
        var rows = stock.Values.OrderBy(row => row.Product.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(row => row.Product.Category, StringComparer.OrdinalIgnoreCase).Skip(offset).Take(limit).Select(row =>
                new RentalReportRow([row.Product.Name, row.Product.Category, row.Count, row.Occupied, row.Uncertain,
                    row.Uncertain == 0 ? $"{(decimal)row.Occupied / row.Count:P1}" : null])).ToArray();
        return ([new("Ocupação atual por produto", ["Produto", "Categoria", "Acervo ativo", "Em locação", "A conferir", "Ocupação"], rows)],
            $"Posição da filial em {today:dd/MM/yyyy}. Considera saídas confirmadas e exclui devoluções recebidas até hoje. "
            + "O percentual fica em aberto quando o lote antigo tem devolução sem identificação e mais de um produto possível.",
            null, offset + rows.Length < stock.Count);
    }

    private async Task<(RentalReportSection[], string, string?, bool)> DurationAsync(RentalReportFilter filter, int offset, int limit, CancellationToken ct)
    {
        var first = filter.From.ToDateTime(TimeOnly.MinValue);
        var last = filter.To.ToDateTime(TimeOnly.MinValue);
        var lots = ReturnLots().Where(row => row.Day >= first && row.Day <= last);
        var dispatches = Dispatches().Where(row => row.Day != null && lots.Any(lot => lot.Order == row.Order));
        var units = (await PhysicalUnits(dispatches.Select(row => row.Order)).ToArrayAsync(ct)).ToLookup(row => row.Order);
        var orderIds = dispatches.Select(row => row.Order);
        var returns = (await lots.Where(row => orderIds.Contains(row.Order)).ToArrayAsync(ct)).ToLookup(row => row.Order);
        var inventory = await ProductInventoryAsync(false, ct);
        var measures = new List<DurationMeasure>();
        var uncertain = 0;
        foreach (var lease in await dispatches.ToArrayAsync(ct))
        {
            var physical = units[lease.Order].ToArray();
            var categories = physical.Where(row => row.ReturnEvent == null).Select(row => ProductFor(inventory, row.Code).Category)
                .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            foreach (var lot in returns[lease.Order])
            {
                var elapsed = (lot.Day!.Value - lease.Day!.Value).Days;
                if (elapsed < 0) continue;
                var identified = physical.Where(row => row.ReturnEvent == lot.Id).ToArray();
                measures.AddRange(identified.Select(row => new DurationMeasure(ProductFor(inventory, row.Code).Category, 1, elapsed)));
                var unknown = Math.Max(0, lot.Quantity!.Value - identified.Length);
                if (unknown == 0) continue;
                if (categories.Length == 1) measures.Add(new(categories[0], unknown, elapsed));
                else uncertain += unknown;
            }
        }
        var grouped = measures.GroupBy(row => row.Category, StringComparer.OrdinalIgnoreCase)
            .OrderBy(group => group.Key, StringComparer.OrdinalIgnoreCase).ToArray();
        var rows = grouped.Skip(offset).Take(limit).Select(group =>
        {
            var qty = group.Sum(row => row.Quantity);
            var days = group.Sum(row => (long)row.Quantity * row.Days);
            return new RentalReportRow([group.Key, qty, ((decimal)days / qty).ToString("N1", Culture)]);
        }).ToArray();
        return ([
            new("Tempo realizado por categoria", ["Categoria", "Unidades devolvidas", "Média em dias"], rows),
            new("Devoluções sem categoria identificável", ["Unidades fora da média"], [new([uncertain])])
        ], "Média por unidade recebida no período, da saída até a devolução. Saída e devolução no mesmo dia contam zero dias.",
            null, offset + rows.Length < grouped.Length);
    }

    private async Task<(RentalReportSection[], string, string?, bool)> LateReturnsAsync(RentalReportFilter filter, int offset, int limit, CancellationToken ct)
    {
        var today = RentalAvailability.Today;
        var day = today.ToDateTime(TimeOnly.MinValue);
        var reservations = Local(db.Reservations);
        var receipts = Local(db.RentalReturnedUnits);
        var dispatches = Dispatches().Where(row => row.Day <= day && reservations.Any(unit =>
            unit.OrderId == row.Order && (unit.Ends >= filter.From && unit.Ends <= filter.To
                || receipts.Any(receipt => receipt.Id == unit.Id && receipt.ExpectedOn >= filter.From && receipt.ExpectedOn <= filter.To))));
        var details = (await DispatchDetails(dispatches).ToArrayAsync(ct)).ToDictionary(row => row.Order);
        var ids = dispatches.Select(row => row.Order);
        var units = await PhysicalUnits(ids).ToArrayAsync(ct);
        var lots = (await ReturnLots().Where(row => row.Day <= day && ids.Contains(row.Order)).ToArrayAsync(ct)).ToLookup(row => row.Order);
        var delayed = new List<LateRow>();
        foreach (var order in units.GroupBy(row => row.Order))
        {
            var received = order.Where(row => row.Returned <= today).ToArray();
            var missing = order.Where(row => !(row.Returned <= today)).ToArray();
            var anonymous = lots[order.Key].Where(lot => lot.Quantity > received.Count(row => row.ReturnEvent == lot.Id))
                .Select(lot => (Day: DateOnly.FromDateTime(lot.Day!.Value), Quantity: lot.Quantity!.Value - received.Count(row => row.ReturnEvent == lot.Id))).ToArray();
            var uniformDue = missing.Select(row => row.Due).Distinct().Take(2).Count() <= 1;
            foreach (var group in order.Where(row => row.Due >= filter.From && row.Due <= filter.To && row.Due < today).GroupBy(row => row.Due))
            {
                var late = group.Where(row => row.Returned > group.Key && row.Returned <= today).ToArray();
                var unresolved = group.Count(row => !(row.Returned <= today) && row.Active);
                var due = group.Key;
                var pending = unresolved;
                var lateReceived = late.Length;
                var days = late.Select(row => row.Returned!.Value.DayNumber - due.DayNumber).DefaultIfEmpty(0).Max();
                var uncertain = 0;
                if (unresolved > 0 && anonymous.Length > 0)
                {
                    pending = uniformDue ? Math.Max(0, unresolved - anonymous.Sum(row => row.Quantity)) : 0;
                    uncertain = uniformDue ? 0 : unresolved;
                }
                if (uniformDue && missing.Any(row => row.Due == due))
                {
                    lateReceived += anonymous.Where(row => row.Day > due).Sum(row => row.Quantity);
                    days = Math.Max(days, anonymous.Select(row => row.Day.DayNumber - due.DayNumber).DefaultIfEmpty(0).Max());
                }
                if (pending > 0) days = today.DayNumber - due.DayNumber;
                if (pending > 0 || lateReceived > 0 || uncertain > 0) delayed.Add(new(order.Key, due, pending, lateReceived, uncertain, days > 0 ? days : null));
            }
        }
        var rows = delayed.OrderBy(row => row.Due).ThenByDescending(row => details[row.Order].Number).Skip(offset).Take(limit).Select(row =>
            new RentalReportRow([OrderCode(details[row.Order].Number), details[row.Order].Client, row.Due, row.Pending, row.Returned, row.Uncertain, row.Days],
                OrderAddress(row.Order))).ToArray();
        return ([
            new("Totais do período", ["Locações", "Unidades pendentes", "Devolvidas com atraso", "Unidades a conferir"],
                [new([delayed.Select(row => row.Order).Distinct().Count(), delayed.Sum(row => row.Pending), delayed.Sum(row => row.Returned), delayed.Sum(row => row.Uncertain)])]),
            new("Atrasos de devolução", ["Ordem", "Cliente", "Prazo", "Pendentes", "Devolvidas com atraso", "A conferir", "Maior atraso em dias"], rows)
        ], $"O período seleciona o vencimento. O saldo atrasado é apurado em {today:dd/MM/yyyy}. As devoluções identificadas usam o prazo gravado no recebimento.",
            null, offset + rows.Length < delayed.Count);
    }

    private static string OrderCode(ushort number) => RecordCode.Format(number, RecordCode.OrderPrefix);
    private static string OrderAddress(Guid order) => $"/ordens/{order:D}";
}
