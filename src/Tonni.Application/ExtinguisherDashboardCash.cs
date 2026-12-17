using Microsoft.EntityFrameworkCore;

namespace Tonni.Application;

internal sealed record DashboardCashDay(DateOnly Day, decimal Net, int PositiveEntries);

public sealed partial class WorkshopCash
{
    internal async Task<IReadOnlyList<DashboardCashDay>> DashboardReceiptsByDayAsync(DateOnly from, DateOnly to, CancellationToken ct)
    {
        if (product.Slug is not ("extintores" or "agua-e-gas")) throw new MissingRecord();
        Require();
        var receipts = await Local(db.WorkshopReceiptPayments).AsNoTracking()
            .Where(row => row.ReceivedOn >= from && row.ReceivedOn <= to)
            .GroupBy(row => row.ReceivedOn).Select(day => new DashboardCashDay(day.Key, day.Sum(row => row.Amount),
                day.Sum(row => row.Amount > 0 ? 1 : 0))).ToArrayAsync(ct);
        if (IsWater)
        {
            var direct = WaterImmediateSales();
            var waterSales = await direct.Where(row => row.Day >= from && row.Day <= to).GroupBy(row => row.Day)
                .Select(day => new DashboardCashDay(day.Key, day.Sum(row => row.Total), day.Count())).ToArrayAsync(ct);
            var waterRefunds = await direct.Where(row => row.CancelDay >= from && row.CancelDay <= to).GroupBy(row => row.CancelDay)
                .Select(day => new DashboardCashDay(day.Key!.Value, -day.Sum(row => row.Total), 0)).ToArrayAsync(ct);
            return [.. receipts, .. waterSales, .. waterRefunds];
        }
        var posted = PostedWorkshopSales();
        var sales = await posted.Where(row => row.SaleDay >= from && row.SaleDay <= to).GroupBy(row => row.SaleDay)
            .Select(day => new DashboardCashDay(day.Key!.Value, day.Sum(row => row.Total), day.Count())).ToArrayAsync(ct);
        var refunds = await posted.Where(row => row.RefundDay >= from && row.RefundDay <= to).GroupBy(row => row.RefundDay)
            .Select(day => new DashboardCashDay(day.Key!.Value, -day.Sum(row => row.Total), 0)).ToArrayAsync(ct);
        return [.. receipts, .. sales, .. refunds];
    }
}
