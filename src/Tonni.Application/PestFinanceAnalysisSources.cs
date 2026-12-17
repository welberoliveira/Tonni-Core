using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

public sealed partial class PestReports
{
    private sealed record AnalysisScope(Guid? Order, Guid? Visit, bool Recurring);
    private sealed record AnalysisDimension(string Service, string Region, string Frequency, string SiteType);
    private sealed record AnalysisCash(Guid Client, AnalysisScope Scope, DateOnly Day, string Method, decimal Amount, bool ActivePayment);
    private sealed record AnalysisAmount(AnalysisScope Scope, DateOnly Day, string Method, decimal Amount);
    private sealed record AnalysisEarlierClient(Guid Client, AnalysisScope Scope, string Method);
    private sealed record AnalysisFirstCollection(AnalysisScope Scope, string Method, decimal? Cost);
    private sealed record AnalysisSources(AnalysisCash[] Income, AnalysisAmount[] Expenses, AnalysisAmount[] Overdue,
        IReadOnlyList<AnalysisEarlierClient> EarlierClients, IReadOnlyList<AnalysisFirstCollection> FirstCollections);

    private async Task<AnalysisSources> ReadAnalysisSourcesAsync(DateOnly start, DateOnly month, DateOnly end, DateOnly today, CancellationToken ct)
    {
        var titles = FinanceTitles();
        var payments = Local(db.WorkshopReceiptPayments);
        var cash = from payment in payments
                   join title in titles on payment.ReceivableId equals title.Title.Id
                   where payment.ReceivedOn < end
                   select new
                   {
                       title.Title.ClientUnitId, title.Order, title.Visit, title.Period,
                       payment.ReceivedOn, payment.Method, payment.Amount, payment.SequenceNumber,
                       Positive = payment.ReversesId == null && payment.Amount > 0,
                       Active = payment.ReversesId == null && payment.Amount > 0
                           && !payments.Any(reversal => reversal.ReversesId == payment.Id && reversal.ReceivedOn < end)
                   };
        var current = await cash.Where(row => row.ReceivedOn >= start).Select(row => new
        {
            row.ClientUnitId, row.Order, row.Visit, row.Period, row.ReceivedOn, row.Method, row.Amount,
            row.SequenceNumber, row.Positive, row.Active
        }).ToArrayAsync(ct);
        var expenseData = await (from payment in Local(db.PestExpensePayments)
                                 join expense in FinanceExpenses() on payment.ExpenseId equals expense.Id
                                 where payment.PaidOn >= start && payment.PaidOn < end
                                 select new { expense.OrderId, expense.ReceivableId, payment.Method, payment.Amount, payment.PaidOn })
            .ToArrayAsync(ct);
        var expenseOrigins = new Dictionary<Guid, AnalysisScope>();
        foreach (var batch in expenseData.Select(row => row.ReceivableId).OfType<Guid>().Distinct().Chunk(300))
        {
            var origins = await titles.Where(row => batch.Contains(row.Title.Id))
                .Select(row => new { row.Title.Id, row.Order, row.Visit, row.Period }).ToArrayAsync(ct);
            foreach (var origin in origins) expenseOrigins.Add(origin.Id, new(origin.Order, origin.Visit, origin.Period.HasValue));
        }
        var dueData = await (from part in Local(db.WorkshopReceivableParts)
                             join title in titles on part.ReceivableId equals title.Title.Id
                             where title.Title.CancelledAt == null && part.Received < part.Amount && part.DueOn < today
                                 && part.DueOn >= month && part.DueOn < end
                             select new { title.Order, title.Visit, title.Period, title.Title.ExpectedMethod, part.DueOn, Amount = part.Amount - part.Received })
            .ToArrayAsync(ct);

        var cohortStart = AnalysisQuarter(month).AddMonths(-15);
        var eligibleClients = current.Where(row => row.Active).GroupBy(row => row.ClientUnitId)
            .Where(group => group.Any(row => row.ReceivedOn >= cohortStart)).Select(group => group.Key).ToArray();
        var earlierClients = new List<AnalysisEarlierClient>();
        foreach (var batch in eligibleClients.Chunk(300))
        {
            var earlier = await cash.Where(row => row.ReceivedOn < start && row.Active && batch.Contains(row.ClientUnitId))
                .Select(row => new { row.ClientUnitId, row.Order, row.Visit, row.Period, row.Method }).Distinct().ToArrayAsync(ct);
            earlierClients.AddRange(earlier.Select(row => new AnalysisEarlierClient(row.ClientUnitId,
                new(row.Order, row.Visit, row.Period.HasValue), row.Method)));
        }

        var startedThisMonth = current.Where(row => row.Positive && row.Order.HasValue)
            .GroupBy(row => row.Order!.Value).Select(group => group.OrderBy(row => row.ReceivedOn).ThenBy(row => row.SequenceNumber).First())
            .Where(row => row.ReceivedOn >= month).ToDictionary(row => row.Order!.Value);
        var firstCollections = new List<AnalysisFirstCollection>();
        foreach (var batch in startedThisMonth.Keys.Chunk(300))
        {
            var previous = (await cash.Where(row => row.ReceivedOn < start && row.Positive && row.Order.HasValue && batch.Contains(row.Order.Value))
                .Select(row => row.Order!.Value).Distinct().ToArrayAsync(ct)).ToHashSet();
            var budgets = await Quotes.Where(row => row.Status == PestCommercial.Converted && row.OrderId.HasValue
                    && batch.Contains(row.OrderId.Value)).Select(row => new { Order = row.OrderId!.Value, row.EstimatedCost }).ToArrayAsync(ct);
            foreach (var budget in budgets.Where(row => !previous.Contains(row.Order)))
            {
                var first = startedThisMonth[budget.Order];
                firstCollections.Add(new(new(first.Order, first.Visit, first.Period.HasValue), first.Method, budget.EstimatedCost));
            }
        }

        return new(current.Select(row => new AnalysisCash(row.ClientUnitId, new(row.Order, row.Visit, row.Period.HasValue),
                row.ReceivedOn, row.Method, row.Amount, row.Active)).ToArray(),
            expenseData.Select(row =>
            {
                var origin = row.ReceivableId is Guid id ? expenseOrigins.GetValueOrDefault(id) : null;
                return new AnalysisAmount(origin is null ? new(row.OrderId, null, false) : origin with { Order = origin.Order ?? row.OrderId },
                    row.PaidOn, row.Method, row.Amount);
            }).ToArray(),
            dueData.Select(row => new AnalysisAmount(new(row.Order, row.Visit, row.Period.HasValue), row.DueOn, row.ExpectedMethod, row.Amount)).ToArray(),
            earlierClients, firstCollections);
    }

    private async Task<Dictionary<AnalysisScope, AnalysisDimension>> AnalysisMetadataAsync(IEnumerable<AnalysisScope> source, CancellationToken ct)
    {
        var scopes = source.Distinct().ToArray();
        var orders = new Dictionary<Guid, OrderSource>();
        foreach (var batch in scopes.Select(row => row.Order).OfType<Guid>().Distinct().Chunk(300))
            foreach (var item in await OrderSourcesAsync(batch, ct)) orders.Add(item.Key, item.Value);
        var visits = new Dictionary<(Guid Visit, Guid Order), Guid?>();
        foreach (var batch in scopes.Select(row => row.Visit).OfType<Guid>().Distinct().Chunk(300))
        {
            var rows = await Local(db.PestVisits).Where(row => batch.Contains(row.Id)).Select(row => new { row.Id, row.OrderId, row.PlaceId })
                .ToArrayAsync(ct);
            foreach (var row in rows) visits.Add((row.Id, row.OrderId), row.PlaceId);
        }
        var places = new Dictionary<Guid, PestServicePlace>();
        foreach (var batch in orders.Values.Select(row => row.PlaceId).Concat(visits.Values).OfType<Guid>().Distinct().Chunk(300))
            foreach (var row in await new PestPlaces(db, access).Rows.Where(row => batch.Contains(row.Id)).ToArrayAsync(ct)) places.Add(row.Id, row);

        return scopes.ToDictionary(scope => scope, scope =>
        {
            var order = scope.Order is Guid orderId ? orders.GetValueOrDefault(orderId) : null;
            var placeId = scope.Visit is Guid visit && scope.Order is Guid work ? visits.GetValueOrDefault((visit, work)) : order?.PlaceId;
            var place = placeId is Guid id ? places.GetValueOrDefault(id) : null;
            var region = place is not null && place.City.Length > 0 ? place.City + " / " + place.State : NoRegion;
            return new AnalysisDimension(order?.Service ?? NoService, region,
                order?.Frequency ?? (scope.Recurring ? OtherRecurring : SingleService), place?.Type ?? NoSiteType);
        });
    }
}
