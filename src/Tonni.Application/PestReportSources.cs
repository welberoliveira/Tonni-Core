using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

public sealed partial class PestReports
{
    private async Task<PestReportRow[]> OperationsAsync(PestReportFilter filter, DateTimeOffset start, DateTimeOffset limit, CancellationToken ct)
    {
        var realized = filter.DateBasis == CompletedDate;
        var visits = Local(db.PestVisits).Where(row => (access.Unit.Administrator || row.TechnicianId == access.User.Id)
            && (!filter.Order.HasValue || row.OrderId == filter.Order));
        visits = realized ? visits.Where(row => row.Completed >= start && row.Completed < limit && row.Cancelled == null)
            : visits.Where(row => row.Starts >= start && row.Starts < limit);
        var appointments = await ReadRowsAsync(from visit in visits
            join account in db.Accounts.AsNoTracking() on visit.TechnicianId equals account.Id
            select new { Visit = visit, Technician = account.Name }, ct);
        var inspections = await ReadRowsAsync(Local(db.PestInspections).Where(row =>
            row.InspectedOn >= filter.From && row.InspectedOn <= filter.To
            && (row.Status == PestMonitoring.Registered || row.Status == PestMonitoring.Reviewed)
            && (!filter.Order.HasValue || row.OrderId == filter.Order)
            && (access.Unit.Administrator || (row.OrderId.HasValue
                ? VisibleOrders.Any(order => order.Id == row.OrderId) : row.RecorderId == access.User.Id))), ct);
        var sources = await OrderSourcesAsync(appointments.Select(row => row.Visit.OrderId).Concat(inspections.Select(row => row.OrderId).OfType<Guid>()), ct);
        var result = appointments.Select(item =>
        {
            var row = item.Visit;
            var order = sources[row.OrderId];
            var state = row.Cancelled.HasValue ? PestVisits.Cancelled : row.Completed.HasValue ? PestVisits.Completed : PestVisits.Scheduled;
            return new PestReportRow(row.Id, ClimateAgenda.LocalDay(realized ? row.Completed!.Value : row.Starts), Visit, RecordCode.Format(row.Number, PestVisits.Prefix),
                row.Client, order.Origin, order.Service, row.Site, item.Technician, state, row.OrderId, order.Number,
                Item: row.Kind, Return: row.Kind == PestVisits.Return, PlaceId: row.PlaceId);
        });
        var monitoring = inspections.Select(row =>
        {
            var order = row.OrderId is Guid id ? sources.GetValueOrDefault(id) : null;
            return new PestReportRow(row.Id, row.InspectedOn, Inspection, PestMonitoring.InspectionCode(row.Number), row.Client,
                order?.Origin ?? UnknownOrigin, order?.Service ?? "Inspeção de manejo", row.Site, row.Recorder, row.Status, row.OrderId,
                order?.Number, Item: row.Evidence, PlaceId: row.PlaceId);
        });
        return [.. result, .. monitoring];
    }

    private async Task<PestReportRow[]> CommercialAsync(PestReportFilter filter, DateTimeOffset start, DateTimeOffset limit, CancellationToken ct)
    {
        var quotes = Quotes.Where(row => !filter.Order.HasValue || row.OrderId == filter.Order);
        var opportunityViews = commercial.OpportunityViews().Where(row => row.Record.Created >= start && row.Record.Created < limit
            && (!filter.Order.HasValue || quotes.Any(quote => quote.OpportunityId == row.Record.Id)));
        var opportunityRows = await ReadRowsAsync(opportunityViews.Select(row => new
        {
            row.Record, row.Status,
            Services = CanReadFinance ? quotes.Where(quote => quote.OpportunityId == row.Record.Id)
                .OrderByDescending(quote => quote.Number).Select(quote => quote.Services).FirstOrDefault() : null
        }), ct);
        var log = Local(db.Audit);
        var opportunities = opportunityRows.Select(row => row.Record);
        var opportunityOwners = await ReportOwnersAsync(opportunities.Select(row => row.Id), log.Where(row => row.Action == "dedet.oportunidade_cadastrar"), ct);
        var result = opportunityRows.Select(row =>
        {
            var record = row.Record;
            return new PestReportRow(record.Id, ClimateAgenda.LocalDay(record.Created), Opportunity, RecordCode.Format(record.Number, PestCommercial.OpportunityPrefix),
                record.Client, record.Origin, row.Services ?? "", record.Site, opportunityOwners.GetValueOrDefault(record.Id, ""), row.Status,
                SellerId: record.SellerId, SellerName: record.SellerName);
        }).ToList();
        if (!CanReadFinance) return result.ToArray();

        var quoteRows = await ReadRowsAsync(from quote in quotes
            join opportunity in Opportunities on quote.OpportunityId equals (Guid?)opportunity.Id into origins
            from opportunity in origins.DefaultIfEmpty()
            join order in Orders on quote.OrderId equals (Guid?)order.Id into work
            from order in work.DefaultIfEmpty()
            where quote.Created >= start && quote.Created < limit
            select new { Quote = quote, opportunity.Origin, OrderNumber = order == null ? (ushort?)null : order.SequenceNumber }, ct);
        var quoteOwners = await ReportOwnersAsync(quoteRows.Select(row => row.Quote.Id), log.Where(row => row.Action == "dedet.orcamento_cadastrar"), ct);
        result.AddRange(quoteRows.Select(row =>
        {
            var quote = row.Quote;
            return new PestReportRow(quote.Id, ClimateAgenda.LocalDay(quote.Created), Quote, RecordCode.Format(quote.Number, PestCommercial.QuotePrefix),
                quote.Client, row.Origin ?? UnknownOrigin, quote.Services, quote.Site, quoteOwners.GetValueOrDefault(quote.Id, ""), quote.Status,
                quote.OrderId, row.OrderNumber is ushort number ? RecordCode.Format(number, RecordCode.OrderPrefix) : null, Amount: quote.Amount,
                SellerId: quote.SellerId, SellerName: quote.SellerName);
        }));
        return result.ToArray();
    }

    private async Task<Dictionary<Guid, string>> ReportOwnersAsync(IEnumerable<Guid> ids, IQueryable<Audit> log, CancellationToken ct)
    {
        var keys = ids.ToArray();
        if (keys.Length == 0) return [];
        var owners = await (from entry in log
            join person in db.Accounts.AsNoTracking() on entry.ActorId equals person.Id
            where keys.Contains(entry.EntityId)
            select new { entry.EntityId, entry.Created, entry.Id, person.Name }).ToArrayAsync(ct);
        return owners.GroupBy(row => row.EntityId).ToDictionary(group => group.Key,
            group => group.OrderBy(row => row.Created).ThenBy(row => row.Id).First().Name);
    }

    private async Task<PestReportRow[]> FinancialAsync(PestReportFilter filter, CancellationToken ct)
    {
        var billed = from receipt in Local(db.WorkshopReceivables)
                     join source in Local(db.PestReceivableOrigins) on receipt.Id equals source.ReceivableId into originals
                     from source in originals.DefaultIfEmpty()
                     where receipt.IssuedOn >= filter.From && receipt.IssuedOn <= filter.To
                     select new { Receipt = receipt, Order = source == null ? receipt.OrderId : (Guid?)source.OrderId, Visit = source == null ? null : source.VisitId };
        if (filter.Order.HasValue) billed = billed.Where(row => row.Order == filter.Order);
        if (!access.Unit.Administrator) billed = billed.Where(row => VisibleOrders.Any(order => order.Id == row.Order));
        var bills = await ReadRowsAsync(billed, ct);
        var expenses = await ReadRowsAsync(ExpenseRows(filter, productsOnly: false), ct);
        var visitIds = bills.Select(item => item.Visit).Concat(expenses.Select(item => item.Visit)).OfType<Guid>().Distinct().ToArray();
        var recurring = visitIds.Length == 0 ? [] : await Local(db.PestVisits).Where(row => visitIds.Contains(row.Id))
            .Select(row => new { row.Id, row.OrderId, row.Site, row.PlaceId }).ToArrayAsync(ct);
        var visits = recurring.ToDictionary(row => (row.Id, row.OrderId));
        var sources = await OrderSourcesAsync(bills.Select(row => row.Order).Concat(expenses.Select(row => row.Expense.OrderId)).OfType<Guid>(), ct);
        var receivables = bills.Select(item =>
        {
            var row = item.Receipt;
            var order = item.Order is Guid id ? sources.GetValueOrDefault(id) : null;
            var exact = item.Visit is Guid visit && item.Order is Guid recurringOrder ? visits.GetValueOrDefault((visit, recurringOrder)) : null;
            return new PestReportRow(row.Id, row.IssuedOn, Revenue, RecordCode.Format(row.SequenceNumber, WorkshopReceivables.Prefix),
                row.ClientName, order?.Origin ?? UnknownOrigin, order?.Service ?? row.Description, exact?.Site ?? order?.Site ?? "", order?.Person ?? "",
                BalanceStatus(row.CancelledAt.HasValue, row.DueOn, row.Amount, row.Received, WorkshopReceivables.Open), item.Order, order?.Number,
                Amount: row.Amount, Paid: row.Received, Balance: row.CancelledAt.HasValue ? 0 : row.Amount - row.Received, Description: row.Description,
                SellerId: order?.SellerId, SellerName: order?.SellerName, PlaceId: item.Visit.HasValue ? exact?.PlaceId : order?.PlaceId);
        });
        var costs = expenses.Select(entry =>
        {
            var row = ExpenseLine(entry, sources, Expense);
            if (entry.Visit is not Guid visit || row.Order is not Guid order) return row;
            var exact = visits.GetValueOrDefault((visit, order));
            return row with { Site = exact?.Site ?? row.Site, PlaceId = exact?.PlaceId };
        });
        return [.. receivables, .. costs];
    }

    private sealed record ExpenseSource(PestExpense Expense, bool Waiting, Guid? Visit, bool Overdue);

    private IQueryable<ExpenseSource> ExpenseRows(PestReportFilter filter, bool productsOnly)
    {
        var rows = Local(db.PestExpenses).Where(row => row.IssuedOn >= filter.From && row.IssuedOn <= filter.To
            && (!filter.Order.HasValue || row.OrderId == filter.Order));
        if (productsOnly) rows = rows.Where(row => row.Kind == ProductCost);
        if (!access.Unit.Administrator) rows = rows.Where(row => VisibleOrders.Any(order => order.Id == row.OrderId));
        var today = WorkshopPayables.Today;
        var overdue = Local(db.PestExpenseParts).Where(part => part.DueOn < today && part.Paid < part.Amount);
        return from row in rows
               join receipt in Local(db.WorkshopReceivables) on row.ReceivableId equals (Guid?)receipt.Id into receipts
               from receipt in receipts.DefaultIfEmpty()
               join origin in Local(db.PestReceivableOrigins) on row.ReceivableId equals (Guid?)origin.ReceivableId into origins
               from origin in origins.DefaultIfEmpty()
               select new ExpenseSource(row, receipt != null && (receipt.CancelledAt != null || receipt.Received < receipt.Amount),
                   origin.VisitId, overdue.Any(part => part.ExpenseId == row.Id));
    }

    private static PestReportRow ExpenseLine(ExpenseSource entry, IReadOnlyDictionary<Guid, OrderSource> sources, string kind)
    {
        var row = entry.Expense;
        var order = row.OrderId is Guid id ? sources.GetValueOrDefault(id) : null;
        return new(row.Id, row.IssuedOn, kind, RecordCode.Format(row.Number, PestExpenses.Prefix), order?.Client ?? "",
            order?.Origin ?? UnknownOrigin, order?.Service ?? "", order?.Site ?? "", row.Payee,
            PestExpenses.Status(row.Cancelled, entry.Waiting, entry.Overdue, row.Amount, row.Paid), row.OrderId, order?.Number, Item: row.Kind,
            Amount: row.Amount, Paid: row.Paid, Balance: row.Cancelled ? 0 : row.Amount - row.Paid, Description: row.Description,
            SellerId: kind == Expense ? order?.SellerId : null, SellerName: kind == Expense ? order?.SellerName : null,
            PlaceId: kind == Expense ? order?.PlaceId : null);
    }

    private async Task<PestReportRow[]> StockAsync(PestReportFilter filter, DateTimeOffset start, DateTimeOffset limit, CancellationToken ct)
    {
        var movements = Local(db.PestStockMovements).Where(row => row.Created >= start && row.Created < limit
            && (row.Kind == PestInventory.Application || row.Kind == PestInventory.Entrance ||
                row.Kind == PestInventory.PurchaseReceipt || row.Kind == PestInventory.PurchaseReversal)
            && (!filter.Order.HasValue || row.OrderId == filter.Order));
        if (!access.Unit.Administrator) movements = movements.Where(row => VisibleOrders.Any(order => order.Id == row.OrderId));
        var stock = await ReadRowsAsync(from movement in movements
            join lot in Local(db.PestStockLots) on movement.LotId equals lot.Id
            join person in db.Accounts.AsNoTracking() on movement.ActorId equals person.Id
            select new { Movement = movement, lot.Number, lot.Supplier, Person = person.Name }, ct);
        ExpenseSource[] expenses = CanReadFinance ? await ReadRowsAsync(ExpenseRows(filter, productsOnly: true), ct) : [];
        var sources = await OrderSourcesAsync(stock.Select(row => row.Movement.OrderId).Concat(expenses.Select(row => row.Expense.OrderId)).OfType<Guid>(), ct);
        return
        [
            .. stock.Select(item =>
            {
                var row = item.Movement;
                var order = row.OrderId is Guid id ? sources.GetValueOrDefault(id) : null;
                return new PestReportRow(row.Id, ClimateAgenda.LocalDay(row.Created), row.Kind, RecordCode.Format(item.Number, PestInventory.Prefix),
                    order?.Client ?? "", order?.Origin ?? UnknownOrigin, order?.Service ?? "", order?.Site ?? row.Depot,
                    row.Kind == PestInventory.Entrance ? item.Supplier : item.Person, "Registrado", row.OrderId, order?.Number, row.LotId,
                    row.Product, row.Batch, row.Kind == PestInventory.Application ? Math.Abs(row.Quantity) : row.Quantity, row.Unit);
            }),
            .. expenses.Select(row => ExpenseLine(row, sources, ProductCost))
        ];
    }

    private static string BalanceStatus(bool cancelled, DateOnly due, decimal amount, decimal paid, string open) =>
        cancelled ? WorkshopPayables.Cancelled : paid >= amount ? WorkshopPayables.Settled
            : due < WorkshopPayables.Today ? WorkshopPayables.Overdue : paid > 0 ? WorkshopPayables.Partial : open;
}
