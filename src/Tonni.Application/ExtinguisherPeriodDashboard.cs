using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record ExtinguisherSetupStep(string Label, bool Done, string Path, string? ExtraPath = null);
public sealed record ExtinguisherOrderFigures(int Open, int InProgress, int Closed, int Archived);
public sealed record ExtinguisherProductRank(string Code, string Name, decimal Quantity, decimal Net);
public sealed record ExtinguisherCustomerRank(string Name, decimal Net);
public sealed record ExtinguisherPaymentFigure(string Method, decimal Net);
public sealed record ExtinguisherRetention(DateOnly From, DateOnly To, int PreviousCustomers, int ReturningCustomers)
{
    public decimal? Rate => PreviousCustomers > 0 ? ReturningCustomers / (decimal)PreviousCustomers : null;
}
public sealed record ExtinguisherPeriodFinance(decimal Income, decimal Expenses, decimal CounterSales, decimal OrderCharges,
    decimal OtherCharges, IReadOnlyList<ExtinguisherPaymentFigure> Payments, IReadOnlyList<ExtinguisherCustomerRank>? Customers,
    ExtinguisherRetention? Retention, IReadOnlyList<ExtinguisherProductRank>? ProductsByValue,
    IReadOnlyList<ExtinguisherProductRank>? ProductsByQuantity)
{
    public decimal CashResult => Income - Expenses;
    public decimal Billed => CounterSales + OrderCharges + OtherCharges;
}
public sealed record ExtinguisherPeriodView(DateOnly From, DateOnly To, int ScheduledAssistance, ExtinguisherOrderFigures? Orders,
    ExtinguisherPeriodFinance? Finance);

public sealed partial class ExtinguisherDashboard
{
    private static (DateOnly From, DateOnly To) PeriodRange(DateOnly? from, DateOnly? to, DateOnly today)
    {
        var first = from ?? WorkshopCash.MonthOf(to ?? today);
        if (first.Year is < 1002 or > 9998) throw new InvalidData("Informe uma data inicial válida.");
        var last = to ?? WorkshopCash.MonthOf(first).AddMonths(1).AddDays(-1);
        if (last.Year > 9998 || last < first || last.DayNumber - first.DayNumber > 365)
            throw new InvalidData("Informe um período válido de até 366 dias.");
        return (first, last);
    }

    private async Task<ExtinguisherPeriodView> ReadPeriodAsync(DateOnly from, DateOnly to, DateOnly today, bool canSeeFinance, CancellationToken ct)
    {
        var scheduled = await assistance.CountForDashboardAsync(from < today ? today : from, to, ct);
        var orders = access.Unit.Can(Permission.Operations) ? await ReadOrderFiguresAsync(from, to, ct) : null;
        var finance = canSeeFinance ? await ReadPeriodFinanceAsync(from, to, ct) : null;
        return new(from, to, scheduled, orders, finance);
    }

    private async Task<ExtinguisherOrderFigures> ReadOrderFiguresAsync(DateOnly from, DateOnly to, CancellationToken ct)
    {
        var start = WorkService.StartOfDueDay(from);
        var end = WorkService.StartOfDueDay(to.AddDays(1));
        var figures = await work.Visible().AsNoTracking().Where(row => row.Created >= start && row.Created < end)
            .GroupBy(_ => 1).Select(group => new ExtinguisherOrderFigures(
                group.Count(row => !row.Archived && row.Closed == null && row.Step == 0),
                group.Count(row => !row.Archived && row.Closed == null && row.Step > 0),
                group.Count(row => !row.Archived && row.Closed != null), group.Count(row => row.Archived))).SingleOrDefaultAsync(ct);
        return figures ?? new(0, 0, 0, 0);
    }

    private async Task<ExtinguisherPeriodFinance> ReadPeriodFinanceAsync(DateOnly from, DateOnly to, CancellationToken ct)
    {
        var journal = await cash.ReportAsync(from, to, null, null, false, ct);
        var sales = journal.Lines.Where(row => row.Kind is WorkshopCash.CounterPayment or WorkshopCash.CounterRefund).Sum(row => row.Amount);
        var commercial = journal.Lines.Where(row => row.Kind is WorkshopCash.CounterPayment or WorkshopCash.CounterRefund
            or WorkshopCash.Receipt or WorkshopCash.ReverseReceipt).ToArray();
        var methods = commercial.GroupBy(row => string.IsNullOrWhiteSpace(row.Method) ? "Não informada" : row.Method, StringComparer.OrdinalIgnoreCase)
            .Select(group => new ExtinguisherPaymentFigure(group.Key, group.Sum(row => row.Amount))).Where(row => row.Net != 0)
            .OrderByDescending(row => row.Net).ThenBy(row => row.Method, StringComparer.Ordinal).ToArray();
        var income = commercial.Sum(row => row.Amount) + journal.Lines.Where(row => row.Kind == WorkshopCash.EntryIn).Sum(row => row.Amount);
        var expenses = -journal.Lines.Where(row => row.Kind is WorkshopCash.Payment or WorkshopCash.ReversePayment or WorkshopCash.EntryOut)
            .Sum(row => row.Amount);
        var charges = await Local(db.WorkshopReceivables).Where(row => row.CancelledAt == null && row.IssuedOn >= from && row.IssuedOn <= to)
            .GroupBy(row => row.OrderId != null).Select(group => new { Order = group.Key, Amount = group.Sum(row => row.Amount) })
            .ToDictionaryAsync(row => row.Order, row => row.Amount, ct);

        IReadOnlyList<ExtinguisherCustomerRank>? customers = null;
        ExtinguisherRetention? retention = null;
        if (access.Unit.Can(Permission.Clients))
        {
            var previousFrom = from.AddDays(from.DayNumber - to.DayNumber - 1);
            var previousTo = from.AddDays(-1);
            var current = await CustomerActivityAsync(from, to, ct);
            var previous = await CustomerActivityAsync(previousFrom, previousTo, ct);
            retention = new(previousFrom, previousTo, previous.Count, previous.Keys.Count(current.ContainsKey));
            var leading = current.OrderByDescending(row => row.Value).ThenBy(row => row.Key).Take(5).ToArray();
            var ids = leading.Select(row => row.Key).ToArray();
            var names = ids.Length == 0 ? new Dictionary<Guid, string>() : await (
                from local in Local(db.ClientUnits).Where(row => ids.Contains(row.Id))
                join client in db.Clients.AsNoTracking().Where(row => row.CompanyId == access.CompanyId) on local.ClientId equals client.Id
                select new { local.Id, client.Name }).ToDictionaryAsync(row => row.Id, row => row.Name, ct);
            customers = leading.Where(item => names.ContainsKey(item.Key)).Select(item => new ExtinguisherCustomerRank(names[item.Key], item.Value)).ToArray();
        }

        IReadOnlyList<ExtinguisherProductRank>? byValue = null;
        IReadOnlyList<ExtinguisherProductRank>? byQuantity = null;
        if (WorkshopManagementReports.CanRead(access.Unit))
        {
            var products = (await reports.ProductFiguresAsync(from, to, ct))
                .Select(row => new ExtinguisherProductRank(row.Code, row.Product, row.Sold - row.Returned, row.Net)).ToArray();
            byValue = products.Where(row => row.Net > 0).OrderByDescending(row => row.Net)
                .ThenBy(row => row.Code, StringComparer.Ordinal).Take(5).ToArray();
            byQuantity = products.Where(row => row.Quantity > 0).OrderByDescending(row => row.Quantity)
                .ThenBy(row => row.Code, StringComparer.Ordinal).Take(5).ToArray();
        }
        return new(income, expenses, sales, charges.GetValueOrDefault(true), charges.GetValueOrDefault(false),
            methods, customers, retention, byValue, byQuantity);
    }

    private async Task<Dictionary<Guid, decimal>> CustomerActivityAsync(DateOnly first, DateOnly last, CancellationToken ct)
    {
        var receipts = await (from movement in Local(db.WorkshopReceiptPayments)
                              where movement.ReceivedOn >= first && movement.ReceivedOn <= last
                              join title in Local(db.WorkshopReceivables) on movement.ReceivableId equals title.Id
                              group movement by title.ClientUnitId into client
                              select new { Client = client.Key, Net = client.Sum(row => row.Amount) }).ToArrayAsync(ct);
        var posted = Local(db.WorkshopCounterSales).Where(row => row.Posted != null && row.ClientUnitId != null);
        var sales = await posted.Where(row => row.SaleDay >= first && row.SaleDay <= last).GroupBy(row => row.ClientUnitId!.Value)
            .Select(client => new { Client = client.Key, Net = client.Sum(row => row.Total) }).ToArrayAsync(ct);
        var refunds = await posted.Where(row => row.RefundDay >= first && row.RefundDay <= last).GroupBy(row => row.ClientUnitId!.Value)
            .Select(client => new { Client = client.Key, Net = -client.Sum(row => row.Total) }).ToArrayAsync(ct);
        return receipts.Concat(sales).Concat(refunds).GroupBy(row => row.Client)
            .Select(client => new { Client = client.Key, Net = client.Sum(row => row.Net) }).Where(row => row.Net > 0)
            .ToDictionary(row => row.Client, row => row.Net);
    }

    private async Task<IReadOnlyList<ExtinguisherSetupStep>> ReadSetupAsync(CancellationToken ct)
    {
        var unit = access.Unit;
        var steps = new List<ExtinguisherSetupStep>(4);
        var canManageFiscal = FiscalDocuments.CanManage(unit);
        var canUseOrders = unit.Can(Permission.Operations);
        var canUseSales = unit.Can(Permission.Finance);
        if (canManageFiscal)
        {
            var configured = await Local(db.FiscalIssuers).AnyAsync(row => row.Cnpj != "" && row.Address != "", ct);
            steps.Add(new("Configurar a filial emissora", configured, "/fiscal/emitente"));
        }
        if (unit.Can(Permission.Clients))
        {
            var hasClient = await Local(db.ClientUnits).AnyAsync(row => row.Active, ct);
            steps.Add(new("Cadastrar o primeiro cliente", hasClient, "/clientes/novo"));
        }
        if (canUseSales)
        {
            var hasCatalog = await Local(db.WorkshopCatalogServices).AnyAsync(row => row.Active, ct)
                || await Local(db.WorkshopMaterials).AnyAsync(row => row.Active, ct);
            steps.Add(new("Cadastrar um produto ou serviço", hasCatalog, WorkshopServiceCatalog.Path + "/novo", "/estoque"));
        }
        if (canUseOrders || canUseSales)
        {
            var hasActivity = canUseOrders && await work.Visible().AnyAsync(row => !row.Archived, ct)
                || canUseSales && await Local(db.WorkshopCounterSales).AnyAsync(row => row.Posted != null && row.RefundDay == null, ct);
            steps.Add(new("Abrir uma ordem ou confirmar uma venda", hasActivity,
                canUseOrders ? "/ordens/novo" : "/balcao/novo", canUseOrders && canUseSales ? "/balcao/novo" : null));
        }
        return steps;
    }
}
