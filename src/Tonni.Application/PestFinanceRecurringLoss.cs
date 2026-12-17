using Microsoft.EntityFrameworkCore;

namespace Tonni.Application;

public sealed record PestFinanceEndedContract(Guid Order, string Contract, string Client, DateOnly Through, DateOnly? LastReceivedOn, decimal? LastReceived);
public sealed record PestFinanceRecurringLoss(int OpeningContracts, int LostFromOpening, int TotalClosures, IReadOnlyList<PestFinanceEndedContract> Latest)
{
    public decimal? Rate => OpeningContracts > 0 ? 100m * LostFromOpening / OpeningContracts : null;
}

public sealed partial class PestReports
{
    private async Task<PestFinanceRecurringLoss> FinanceRecurringLossAsync(DateOnly month, DateOnly today, CancellationToken ct)
    {
        var end = month.AddMonths(1).AddDays(-1);
        var through = today < end ? today : end;
        var contracts = await PestRecurringContracts.ReadScopedAsync(db, access.CompanyId, access.BranchId, VisibleOrders, ct);
        var started = contracts.Where(row => row.StartedOn <= through).ToArray();
        var opening = started.Count(row => row.StartedOn < month && (row.Closure is null || row.Closure.Through >= month));
        var closed = started.Where(row => row.Closure is { } closure && closure.Through >= month && closure.Through <= through)
            .OrderByDescending(row => row.Closure!.Through).ThenBy(row => row.Code, StringComparer.Ordinal).ToArray();
        var lost = closed.Count(row => row.StartedOn < month);
        var latest = closed.Take(10).ToArray();
        if (latest.Length == 0) return new(opening, lost, 0, []);

        var ids = latest.Select(row => row.Order).ToArray();
        var titles = FinanceTitles();
        var payments = Local(db.WorkshopReceiptPayments);
        var incoming = await (from title in titles
                              join entry in payments on title.Title.Id equals entry.ReceivableId
                              where title.Order.HasValue && ids.Contains(title.Order.Value) && entry.ReversesId == null
                                  && entry.Amount > 0m && entry.ReceivedOn <= through
                                  && !payments.Any(reversal => reversal.ReversesId == entry.Id && reversal.ReceivedOn <= through)
                              orderby entry.ReceivedOn descending, entry.SequenceNumber descending
                              select new { Order = title.Order!.Value, entry.ReceivedOn, entry.Amount }).ToArrayAsync(ct);
        var lastByOrder = incoming.GroupBy(row => row.Order).ToDictionary(group => group.Key, group => group.First());
        return new(opening, lost, closed.Length, latest.Select(row =>
        {
            var last = lastByOrder.GetValueOrDefault(row.Order);
            return new PestFinanceEndedContract(row.Order, row.Label, row.Client, row.Closure!.Through, last?.ReceivedOn, last?.Amount);
        }).ToArray());
    }
}
