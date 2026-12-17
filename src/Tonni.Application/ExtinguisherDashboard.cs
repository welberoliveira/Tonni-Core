using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record ExtinguisherDashboardClients(int Active, int? Waiting, int Inactive)
{
    public int Total => Active + Waiting.GetValueOrDefault() + Inactive;
}

public sealed record ExtinguisherDashboardFinance(IReadOnlyList<DashboardBillingMonth> Months, decimal Received, decimal DueToPay,
    decimal? AverageReceipt, decimal? Growth, DateOnly ComparisonEnd, decimal? Result, decimal? Margin, bool HasUncostedMaterial);
public sealed record ExtinguisherDashboardView(DateOnly Today, ExtinguisherDashboardClients? Clients, ExtinguisherDashboardFinance? Finance,
    ExtinguisherPeriodView? Period = null, IReadOnlyList<ExtinguisherSetupStep>? Setup = null);

public sealed partial class ExtinguisherDashboard(TonniDb db, Access access, AccessService audit, ExtinguisherBoard board,
    WorkshopCash cash, WorkshopManagementReports reports, TimeProvider clock, WorkService work, ExtinguisherAssistanceReport assistance)
{
    public const string DashboardHelp = "Use os atalhos para abrir ordens, conferir validades ou acessar o caixa. " +
        "A situação dos clientes e os indicadores financeiros se referem à filial em uso. Abra os relatórios para consultar os valores de origem.";

    public Task<ExtinguisherDashboardView> ReadAsync(CancellationToken ct) => ReadAsync(null, null, ct);

    public async Task<ExtinguisherDashboardView> ReadAsync(DateOnly? from, DateOnly? to, CancellationToken ct)
    {
        if (db.ProductSlug != "extintores") throw new MissingRecord();
        var unit = access.Unit;
        var today = WorkService.DueDay(clock.GetUtcNow());
        var (first, last) = PeriodRange(from, to, today);
        var clients = unit.Can(Permission.Clients) ? await ReadClientsAsync(ct) : null;
        var finance = unit.Can(Permission.Reports) && unit.Can(Permission.Finance) ? await ReadFinanceAsync(today, ct) : null;
        var period = unit.Can(Permission.Reports) ? await ReadPeriodAsync(first, last, today, finance is not null, ct) : null;
        var setup = unit.Administrator ? await ReadSetupAsync(ct) : null;
        if (clients is not null || period is not null || setup is { Count: > 0 })
        {
            audit.Log(unit.BranchId, "oficina.painel_consultar");
            await db.SaveChangesAsync(ct);
        }
        return new(today, clients, finance, period, setup);
    }

    private async Task<ExtinguisherDashboardClients> ReadClientsAsync(CancellationToken ct)
    {
        var rows = Local(db.ClientUnits);
        var maySeeWaiting = access.Unit.Can(Permission.Operations);
        var pending = maySeeWaiting ? board.ClientsWaitingForBooking() : rows.Where(_ => false).Select(row => row.Id);
        var counts = await rows.GroupBy(client => client.Active).Select(group => new
        {
            Active = group.Key, Total = group.Count(), Waiting = group.Count(row => row.Active && pending.Contains(row.Id))
        }).ToDictionaryAsync(group => group.Active, ct);
        var active = counts.GetValueOrDefault(true);
        int? waiting = maySeeWaiting ? active?.Waiting ?? 0 : null;
        return new((active?.Total ?? 0) - waiting.GetValueOrDefault(), waiting, counts.GetValueOrDefault(false)?.Total ?? 0);
    }

    private async Task<ExtinguisherDashboardFinance> ReadFinanceAsync(DateOnly today, CancellationToken ct)
    {
        var month = WorkshopCash.MonthOf(today);
        var first = month.AddMonths(-5);
        var previous = month.AddMonths(-1);
        var previousEnd = previous.AddDays(Math.Min(today.Day, month.DayNumber - previous.DayNumber) - 1);
        var charges = await Local(db.WorkshopReceivables)
            .Where(row => row.CancelledAt == null && row.IssuedOn >= first && row.IssuedOn <= today)
            .GroupBy(row => row.IssuedOn).Select(row => new { Day = row.Key, Amount = row.Sum(title => title.Amount) }).ToArrayAsync(ct);
        var cashDays = await cash.DashboardReceiptsByDayAsync(first, today, ct);
        var billsByMonth = charges.ToLookup(row => WorkshopCash.MonthOf(row.Day));
        var cashByMonth = cashDays.ToLookup(row => WorkshopCash.MonthOf(row.Day));
        var months = Enumerable.Range(0, 6).Select(first.AddMonths).Select(day => new DashboardBillingMonth(day,
            billsByMonth[day].Sum(row => row.Amount), cashByMonth[day].Sum(row => row.Net))).ToArray();
        var received = months[^1].Received;
        var receipts = cashByMonth[month].Sum(row => row.PositiveEntries);
        var past = cashByMonth[previous].Where(row => row.Day <= previousEnd).Sum(row => row.Net);

        var openTitles = Local(db.WorkshopPayables).Where(row => row.CancelledAt == null && row.IssuedOn <= today);
        var monthEnd = month.AddMonths(1).AddDays(-1);
        var payable = await Local(db.WorkshopPayableParts).Where(row => row.DueOn <= monthEnd && row.Amount > row.Paid
                && openTitles.Any(title => title.Id == row.PayableId)).SumAsync(row => (decimal?)(row.Amount - row.Paid), ct) ?? 0m;
        var dre = WorkshopManagementReports.CanRead(access.Unit)
            ? (await reports.DreAsync(WorkshopManagementReports.Period, null, month, today, false, ct)).Total
            : null;
        var uncosted = dre is not null && (dre.StockIssues > 0 || dre.StockReturns > 0);
        return new(months, received, payable, receipts > 0 ? received / receipts : null,
            past > 0 ? (received - past) / past : null, previousEnd, dre?.RecordedResult,
            dre is { NetRevenue: > 0 } && !uncosted ? dre.RecordedResult / dre.NetRevenue : null, uncosted);
    }

    private IQueryable<T> Local<T>(DbSet<T> set) where T : class, IBranchRecord =>
        set.AsNoTracking().Where(row => row.CompanyId == access.CompanyId && row.BranchId == access.BranchId);
}
