using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record DashboardBillingMonth(DateOnly Month, decimal Billed, decimal Received);

public sealed record WaterDashboardCustomers(int Active, int? Waiting, int Inactive)
{
    public int Total => Active + Waiting.GetValueOrDefault() + Inactive;
}

public sealed record WaterDashboardFinance(IReadOnlyList<DashboardBillingMonth> Months, DateOnly PeriodStart, DateOnly PreviousCutoff,
    decimal Received, decimal Payable, decimal CashResult, decimal? CashMargin, decimal? AverageReceipt, decimal? Growth, WaterSalesSummary SalesResult);

public sealed record WaterDashboardView(DateOnly Today,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] WaterDashboardCustomers? Customers,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] WaterDashboardFinance? Finance);

public sealed class WaterDashboard(TonniDb db, Access access, AccessService audit, Product product, TimeProvider clock,
    WaterOrderAgenda agenda, CompanyService company, WorkshopCash cash, WorkshopPayables payables, WaterSalesResults salesResults)
{
    public const string Help = "A Visão geral reúne a carteira de clientes, as cobranças e os recebimentos da filial. Abra Entregas pendentes para conferir os pedidos em espera. Os atalhos disponíveis seguem suas permissões.";

    public async Task<WaterDashboardView> ReadAsync(CancellationToken ct)
    {
        if (product.Slug != "agua-e-gas") throw new MissingRecord();
        var unit = access.Unit;
        var today = DateOnly.FromDateTime(WaterOrderAgenda.LocalTime(clock.GetUtcNow()).DateTime);
        var customers = access.CanAccessClients(product.Slug) ? await CustomersAsync(unit.Can(Permission.Operations), ct) : null;
        var finance = unit.Can(Permission.Reports) && unit.Can(Permission.Finance) ? await FinanceAsync(today, ct) : null;
        if (customers is not null || finance is not null)
        {
            audit.Log(unit.BranchId, "agua.painel_consultar");
            await db.SaveChangesAsync(ct);
        }
        return new(today, customers, finance);
    }

    private async Task<WaterDashboardCustomers> CustomersAsync(bool mayReadWaiting, CancellationToken ct)
    {
        var rows = company.ClientRows();
        var counts = await rows.GroupBy(row => row.Active)
            .Select(group => new { Active = group.Key, Count = group.Count() })
            .ToDictionaryAsync(group => group.Active, group => group.Count, ct);
        int? waiting = null;
        if (mayReadWaiting)
        {
            var pending = agenda.PendingDeliveries().Select(row => row.ClientUnitId);
            waiting = await rows.CountAsync(row => row.Active && pending.Contains(row.LocalId), ct);
        }
        return new(counts.GetValueOrDefault(true) - waiting.GetValueOrDefault(), waiting, counts.GetValueOrDefault(false));
    }

    private async Task<WaterDashboardFinance> FinanceAsync(DateOnly today, CancellationToken ct)
    {
        var period = WorkshopCash.MonthOf(today);
        var first = period.AddMonths(-5);
        var previous = period.AddMonths(-1);
        var previousCutoff = previous.AddDays(Math.Min(today.Day, DateTime.DaysInMonth(previous.Year, previous.Month)) - 1);
        var charges = await db.WorkshopReceivables.AsNoTracking().Where(row => row.CompanyId == access.CompanyId
                && row.BranchId == access.BranchId && row.CancelledAt == null && row.IssuedOn >= first && row.IssuedOn <= today)
            .GroupBy(row => new { row.IssuedOn.Year, row.IssuedOn.Month })
            .Select(group => new { group.Key.Year, group.Key.Month, Amount = group.Sum(row => row.Amount) }).ToListAsync(ct);
        var receipts = await cash.DashboardReceiptsByDayAsync(first, today, ct);
        var byMonth = receipts.ToLookup(row => WorkshopCash.MonthOf(row.Day));
        var billed = charges.ToDictionary(row => new DateOnly(row.Year, row.Month, 1), row => row.Amount);
        var months = Enumerable.Range(0, 6).Select(first.AddMonths)
            .Select(month => new DashboardBillingMonth(month, billed.GetValueOrDefault(month), byMonth[month].Sum(row => row.Net))).ToArray();
        var previousReceived = byMonth[previous].Where(row => row.Day <= previousCutoff).Sum(row => row.Net);
        var currentReceived = months[^1].Received;
        var entries = byMonth[period].Sum(row => row.PositiveEntries);

        var payable = await payables.WaterOpenParts(null, null, null).SumAsync(row => (decimal?)(row.Amount - row.Settled), ct) ?? 0;
        var cashPeriod = await cash.ReportAsync(period, today, null, null, false, ct);
        var result = cashPeriod.Incoming - cashPeriod.Outgoing;
        var sales = await salesResults.ReadAsync(period, today, auditRead: false, ct);
        return new(months, period, previousCutoff, currentReceived, payable, result,
            cashPeriod.Incoming > 0 ? result / cashPeriod.Incoming : null,
            entries > 0 ? currentReceived / entries : null,
            previousReceived > 0 ? (currentReceived - previousReceived) / previousReceived : null, sales.Summary);
    }
}
