using Microsoft.EntityFrameworkCore;

namespace Tonni.Application;

public sealed record PestFinanceCustomerValue(Guid ClientUnit, string Client, int Payments, decimal Received);
public sealed record PestFinanceHealthScore(decimal Margin, decimal Delinquency, decimal Runway, decimal Growth)
{
    public decimal Total => Margin + Delinquency + Runway + Growth;
}

public sealed record PestFinanceHealth(DateOnly Through, decimal? ReceiptDays, decimal? PaymentDays, decimal CashBurn,
    decimal? CashAvailable, DateOnly? CashPositionOn, decimal? RunwayMonths, decimal? GrowthPercent,
    PestFinanceHealthScore? Score, int PayingClients, decimal? AverageClientValue, IReadOnlyList<PestFinanceCustomerValue> TopClients);

public sealed partial class PestReports
{
    private async Task<PestFinanceHealth> FinanceHealthAsync(DateOnly month, DateOnly today, PestFinancePosition position,
        IQueryable<FinanceMovement> incoming, IQueryable<FinanceMovement> outgoing,
        IReadOnlyList<PestFinanceMonth>? cashHistory, CancellationToken ct)
    {
        var end = month.AddMonths(1);
        var through = today < end ? today : end.AddDays(-1);
        var actual = cashHistory ?? await FinanceHistoryAsync(incoming, outgoing, month.AddMonths(-1), end, ct);
        var current = actual[^1];
        var prior = actual[^2];
        var burn = Math.Max(0m, -current.Net);
        decimal? growth = prior.Income > 0 ? (current.Income - prior.Income) / prior.Income * 100 : null;
        var payments = Local(db.WorkshopReceiptPayments);
        var expensePayments = Local(db.PestExpensePayments);
        var titles = FinanceTitles();
        var expenses = FinanceExpenses();

        var receiptDelays = from entry in payments
                            join title in titles on entry.ReceivableId equals title.Title.Id
                            where entry.ReceivedOn >= month && entry.ReceivedOn <= through && entry.ReversesId == null && entry.Amount > 0
                                && !payments.Any(reversal => reversal.ReversesId == entry.Id && reversal.ReceivedOn <= through)
                            select new FinanceDelay { Issue = title.Title.IssuedOn, Day = entry.ReceivedOn, Amount = entry.Amount };
        var paymentDelays = from entry in expensePayments
                            join expense in expenses on entry.ExpenseId equals expense.Id
                            where entry.PaidOn >= month && entry.PaidOn <= through && entry.ReversesId == null && entry.Amount > 0
                                && !expensePayments.Any(reversal => reversal.ReversesId == entry.Id && reversal.PaidOn <= through)
                            select new FinanceDelay { Issue = expense.IssuedOn, Day = entry.PaidOn, Amount = entry.Amount };
        var receiveDays = await FinanceAverageDaysAsync(receiptDelays, ct);
        var payDays = await FinanceAverageDaysAsync(paymentDelays, ct);

        var customerCash = from entry in payments
                            join title in titles on entry.ReceivableId equals title.Title.Id
                            where entry.ReceivedOn <= through
                            select new
                            {
                                title.Title.ClientUnitId, title.Title.ClientName, entry.Amount,
                                Active = entry.ReversesId == null && entry.Amount > 0
                                    && !payments.Any(reversal => reversal.ReversesId == entry.Id && reversal.ReceivedOn <= through)
                            };
        var customers = customerCash.GroupBy(row => row.ClientUnitId).Select(rows => new
        {
            Client = rows.Key, Name = rows.Max(row => row.ClientName)!, Payments = rows.Count(row => row.Active),
            Received = rows.Sum(row => row.Amount)
        }).Where(row => row.Received > 0m);
        var customerCount = await customers.CountAsync(ct);
        var customerAverage = await customers.AverageAsync(row => (decimal?)row.Received, ct);
        var top = await customers.OrderByDescending(row => row.Received).ThenBy(row => row.Client).Take(10)
            .Select(row => new PestFinanceCustomerValue(row.Client, row.Name, row.Payments, row.Received)).ToArrayAsync(ct);

        DateOnly? cashPosition = null;
        decimal? available = null;
        decimal? runway = null;
        PestFinanceHealthScore? score = null;
        if (access.Unit.Administrator)
        {
            var reference = await Local(db.PestCashPositions).Where(row => row.Active && row.Day <= through)
                .OrderByDescending(row => row.Day).Select(row => new { row.Day, row.Amount }).FirstOrDefaultAsync(ct);
            if (reference is not null)
            {
                cashPosition = reference.Day;
                var since = reference.Day;
                var received = await incoming.Where(row => row.Day > since && row.Day <= through).SumAsync(row => row.Amount, ct);
                var paid = await outgoing.Where(row => row.Day > since && row.Day <= through).SumAsync(row => row.Amount, ct);
                available = reference.Amount + received - paid;
                runway = burn > 0 ? Math.Max(0m, available.Value) / burn : null;
                if (month == PestBilling.Month(today))
                {
                    var margin = Math.Clamp(current.MarginPercent.GetValueOrDefault(), 0m, 30m);
                    var delinquency = position.Receivables > 0 ? 1m - position.Overdue / position.Receivables : 1m;
                    var runwayFactor = runway.HasValue ? Math.Clamp(runway.Value / 6m, 0m, 1m) : available > 0 ? 1m : 0m;
                    score = new(margin, 25m * delinquency, 25m * runwayFactor, Math.Clamp(10m + (growth ?? 0m) / 2m, 0m, 20m));
                }
            }
        }

        return new(through, receiveDays, payDays, burn, available, cashPosition, runway, growth, score, customerCount, customerAverage, top);
    }

    private sealed class FinanceDelay
    {
        public DateOnly Issue { get; init; }
        public DateOnly Day { get; init; }
        public decimal Amount { get; init; }
    }

    private static async Task<decimal?> FinanceAverageDaysAsync(IQueryable<FinanceDelay> delays, CancellationToken ct)
    {
        var groups = await delays.GroupBy(row => new { row.Issue, row.Day })
            .Select(group => new { group.Key.Issue, group.Key.Day, Amount = group.Sum(row => row.Amount) }).ToArrayAsync(ct);
        var total = groups.Sum(row => row.Amount);
        return total > 0 ? groups.Sum(row => Math.Max(0, row.Day.DayNumber - row.Issue.DayNumber) * row.Amount) / total : null;
    }
}
