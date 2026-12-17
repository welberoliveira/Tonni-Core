using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;

namespace Tonni.Application;

public sealed record ClimateCustomerSpending(decimal LastTwelveMonths, decimal Total, DateOnly Since, DateOnly Through);
public sealed record ClimateCustomerEquipment(ClimateCustomerAsset Asset,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    ClimateCustomerSpending? Spending, int ReturnPage);

public sealed partial class ClimateCustomerSpace
{
    private sealed record ClosingShare(Guid BillId, Guid OrderId, decimal Weight);

    private async Task<ClimateCustomerSpending?> ReadSpendingAsync(Guid company, Guid branch, Guid client, Guid asset, CancellationToken ct)
    {
        if (!await DbScope.LockCompanyAsync(db, company, ct, shared: true)) return null;
        var visible = await db.ClimateCompanyProfiles.IgnoreQueryFilters()
            .AnyAsync(row => row.CompanyId == company && row.ShowCustomerMaintenanceSpending, ct);
        if (!visible) return null;

        var today = ClimateAgenda.LocalDay(DateTimeOffset.UtcNow);
        var since = today.AddMonths(-12).AddDays(1);
        var customerOrders = Scoped(db.Orders, company, branch).AsNoTracking().Where(row => row.ClientUnitId == client);
        var executions = Scoped(db.WorkEvents, company, branch).AsNoTracking().Where(row => row.Stage == "ordens" && !row.Held);
        var opening = Scoped(db.ClimateOrderOpenings, company, branch).AsNoTracking();
        var recorded = Scoped(db.ClimateRecordedVisits, company, branch).AsNoTracking();
        var scheduled = Scoped(db.ClimateVisits, company, branch).AsNoTracking().Where(row => row.Cancelled == null);
        var maintenanceOrders = from link in Scoped(db.ClimateOrderEquipment, company, branch).AsNoTracking()
                                join order in customerOrders on link.OrderId equals order.Id
                                where link.EquipmentId == asset && order.Closed != null && executions.Any(row => row.OrderId == order.Id)
                                    && !opening.Any(row => row.OrderId == order.Id && row.Category != "Corretiva" && row.Category != "Preventiva")
                                    && !recorded.Any(row => row.OrderId == order.Id && row.Kind != "Corretiva" && row.Kind != "Preventiva")
                                    && !scheduled.Any(row => row.OrderId == order.Id && row.Kind != "Corretiva" && row.Kind != "Preventiva")
                                select order.Id;
        var bills = Scoped(db.ClimateBills, company, branch).AsNoTracking()
            .Where(row => row.ClientUnitId == client && row.Kind == ClimateBilling.Income && row.Cancelled == null);
        var entries = Scoped(db.ClimateSettlements, company, branch).AsNoTracking();
        var payments = entries.Where(row => row.Amount > 0 && row.ReversesId == null && row.PaidOn <= today
            && !entries.Any(reverse => reverse.BillId == row.BillId && reverse.ReversesId == row.Id));
        var direct = await (from bill in bills
                            join paid in payments on bill.Id equals paid.BillId
                            where bill.OrderId != null && maintenanceOrders.Contains(bill.OrderId.Value)
                            group paid by 1 into movements
                            select new { Total = movements.Sum(row => row.Amount),
                                Recent = movements.Sum(row => row.PaidOn >= since ? row.Amount : 0m) })
            .SingleOrDefaultAsync(ct);
        var total = direct?.Total ?? 0m;
        var recent = direct?.Recent ?? 0m;

        var lines = Scoped(db.ClimateClosingOrders, company, branch).AsNoTracking().Where(row => row.Active);
        var closingIds = bills.Where(bill => bill.OrderId == null
                && lines.Any(line => line.BillId == bill.Id && maintenanceOrders.Contains(line.OrderId))
                && !lines.Any(line => line.BillId == bill.Id && !customerOrders.Any(order => order.Id == line.OrderId)))
            .Select(row => row.Id);
        var affected = await (from line in lines
                              where closingIds.Contains(line.BillId)
                              select new ClosingShare(line.BillId, line.OrderId, line.OriginalAmount)).ToArrayAsync(ct);
        if (affected.Length == 0) return new(recent, total, since, today);

        var selectedOrders = (await maintenanceOrders.ToArrayAsync(ct)).ToHashSet();
        var settlements = await payments.Where(row => closingIds.Contains(row.BillId))
            .Select(row => new { row.BillId, row.PaidOn, row.Amount }).ToArrayAsync(ct);
        var allocations = affected.GroupBy(row => row.BillId)
            .ToDictionary(group => group.Key, group => group.OrderBy(line => line.OrderId).ToArray());
        foreach (var payment in settlements)
        {
            var share = AllocateSpending(payment.Amount, allocations[payment.BillId], selectedOrders);
            total += share;
            if (payment.PaidOn >= since) recent += share;
        }
        return new(recent, total, since, today);
    }

    private static decimal AllocateSpending(decimal paid, ClosingShare[] lines, HashSet<Guid> selected)
    {
        var denominator = lines.Sum(line => line.Weight);
        if (denominator <= 0) return 0;
        var cumulative = 0m;
        var prior = 0m;
        var equipmentShare = 0m;
        foreach (var line in lines)
        {
            cumulative += line.Weight;
            var allocated = decimal.Round(paid * (cumulative / denominator), 2, MidpointRounding.AwayFromZero);
            if (selected.Contains(line.OrderId)) equipmentShare += allocated - prior;
            prior = allocated;
        }
        return equipmentShare;
    }
}
