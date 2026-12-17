using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record WaterSalesRow(DateOnly Day, string Kind, string Code, string Description, string Source, int Quantity,
    decimal Revenue, decimal? Cost);
public sealed record WaterOperatingEntry(DateOnly Day, string Kind, string Code, string Description, string Source, decimal? Amount);

public sealed record WaterSalesSummary(decimal Sales, decimal KnownSalesCost, int MissingSalesCosts, decimal MiscellaneousIncome,
    decimal Expenses, decimal KnownStockLosses, int MissingStockLossCosts)
{
    public decimal? GrossProfit => MissingSalesCosts == 0 ? Sales - KnownSalesCost : null;
    public decimal? GrossMargin => Sales > 0 ? GrossProfit / Sales : null;
    public decimal? OperatingResult => MissingStockLossCosts == 0 ? GrossProfit + MiscellaneousIncome - Expenses - KnownStockLosses : null;
    public decimal? OperatingMargin => Sales + MiscellaneousIncome > 0 ? OperatingResult / (Sales + MiscellaneousIncome) : null;
}

public sealed record WaterSalesReport(DateOnly From, DateOnly To, WaterSalesSummary Summary, IReadOnlyList<WaterSalesRow> Sales,
    IReadOnlyList<WaterOperatingEntry> Entries);

public sealed class WaterSalesResults(TonniDb db, Access access, AccessService audit, Product product)
{
    public const string Path = "/relatorios/resultado-vendas";
    public const string Title = "Resultado das vendas";
    public static bool CanRead(AllowedUnit unit) => unit.Can(Permission.Finance) && unit.Can(Permission.Reports);

    public async Task<WaterSalesReport> ReadAsync(DateOnly? from, DateOnly? to, bool auditRead, CancellationToken ct)
    {
        if (product.Slug != "agua-e-gas") throw new MissingRecord();
        if (!CanRead(access.Unit)) throw new AccessDenied();
        var last = to ?? WaterPricing.Today;
        var first = from ?? WorkshopCash.MonthOf(last);
        if (first.Year is < 1001 or > 9998 || last.Year is < 1001 or > 9998 || first > last || last.DayNumber - first.DayNumber > 365)
            throw new InvalidData("Informe um período válido de até 366 dias.");

        var starts = ClimateAgenda.StartOfLocalDay(first);
        var ends = ClimateAgenda.StartOfLocalDay(last.AddDays(1));
        var counter = await Local(db.WaterCounterSales)
            .Select(row => new { row.Id, row.SequenceNumber, row.ProductName, row.Quantity, row.Day, row.CancelDay, row.Total,
                row.StockMovementId, row.ReturnMovementId }).ToListAsync(ct);
        var returnSources = counter.Where(row => row.ReturnMovementId.HasValue)
            .ToDictionary(row => row.ReturnMovementId!.Value, row => row.StockMovementId);

        var movementRows = from movement in Local(db.WaterMovements)
                           join stock in Local(db.Stock) on movement.ProductId equals stock.Id
                           join purchase in Local(db.WaterPurchases) on movement.PurchaseId equals (Guid?)purchase.Id into purchases
                           from purchase in purchases.DefaultIfEmpty()
                           join cost in Local(db.WaterStockCosts) on movement.Id equals cost.Id into costs
                           from cost in costs.DefaultIfEmpty()
                           orderby movement.Recorded, movement.SequenceNumber
                           select new { Movement = movement, stock.Name, Purchase = purchase == null ? null : purchase.Value,
                               Supplemental = cost == null ? (decimal?)null : cost.Total };
        var valuation = new WaterInventoryValuation();
        var losses = new List<WaterOperatingEntry>();
        await foreach (var row in movementRows.AsAsyncEnumerable().WithCancellation(ct))
        {
            var move = row.Movement;
            Guid? original = returnSources.TryGetValue(move.Id, out var source) ? source : null;
            var withdrawn = valuation.Apply(move, row.Purchase ?? row.Supplemental, original);
            if (move.Kind == WaterInventory.Adjustment && move.Delta < 0 && InRange(move.Day, first, last))
                losses.Add(new(move.Day, "Baixa de estoque", RecordCode.Format(move.SequenceNumber, WaterInventory.Prefix),
                    row.Name, $"/estoque/{move.Id:D}", withdrawn.HasValue ? -withdrawn : null));
        }

        var delivery = await (from entry in Local(db.WorkEvents)
                             join order in Local(db.Orders) on entry.OrderId equals order.Id
                             where entry.Stage == "entregas" && !entry.Held && entry.Created >= starts && entry.Created < ends
                             select new { entry.Id, entry.Created, entry.Values, OrderId = order.Id, order.Title, order.SequenceNumber,
                                 order.Amount }).ToListAsync(ct);
        var sales = new List<WaterSalesRow>();
        foreach (var row in delivery)
        {
            var fields = WorkService.Parse(row.Values);
            int.TryParse(fields.GetValueOrDefault("entregue"), out var delivered);
            sales.Add(new(ClimateAgenda.LocalDay(row.Created), "Entrega", RecordCode.Format(row.SequenceNumber, RecordCode.OrderPrefix),
                row.Title, $"/ordens/{row.OrderId:D}", delivered, row.Amount, valuation.DeliveryCost(row.Id)));
        }
        foreach (var row in counter)
        {
            var code = WaterCounterSales.Code(row.SequenceNumber);
            var source = $"/balcao/{row.Id:D}";
            var cost = valuation.CounterCost(row.StockMovementId);
            if (InRange(row.Day, first, last))
                sales.Add(new(row.Day, "Venda de balcão", code, row.ProductName, source, row.Quantity, row.Total, cost));
            if (row.CancelDay is { } cancelled && InRange(cancelled, first, last))
                sales.Add(new(cancelled, "Estorno de balcão", code, row.ProductName, source, -row.Quantity, -row.Total, -cost));
        }

        var entries = await OperatingEntriesAsync(first, last, ct);
        var summary = new WaterSalesSummary(sales.Sum(row => row.Revenue), sales.Sum(row => row.Cost ?? 0),
            sales.Count(row => row.Cost is null), entries.Where(row => row.Amount > 0).Sum(row => row.Amount ?? 0),
            -entries.Where(row => row.Amount < 0).Sum(row => row.Amount ?? 0), -losses.Sum(row => row.Amount ?? 0),
            losses.Count(row => row.Amount is null));
        if (auditRead)
        {
            audit.Log(access.BranchId, "agua.resultado_vendas_consultar");
            await db.SaveChangesAsync(ct);
        }
        return new(first, last, summary, sales.OrderByDescending(row => row.Day).ThenBy(row => row.Code).ThenBy(row => row.Kind).ToArray(),
            entries.Concat(losses).OrderByDescending(row => row.Day).ThenBy(row => row.Code).ThenBy(row => row.Kind).ToArray());
    }

    private async Task<IReadOnlyList<WaterOperatingEntry>> OperatingEntriesAsync(DateOnly first, DateOnly last, CancellationToken ct)
    {
        var creditSales = Local(db.WaterCounterSales);
        var income = await Local(db.WorkshopReceivables).Where(row => row.IssuedOn >= first && row.IssuedOn <= last
                && row.CancelledAt == null && row.OrderId == null && !creditSales.Any(sale => sale.ReceivableId == row.Id))
            .Select(row => new { row.Id, row.SequenceNumber, row.IssuedOn, row.Description, row.Amount }).ToListAsync(ct);
        var expenses = await Local(db.WorkshopPayables).Where(row => row.IssuedOn >= first && row.IssuedOn <= last
                && row.CancelledAt == null && row.PurchaseId == null)
            .Select(row => new { row.Id, row.SequenceNumber, row.IssuedOn, row.Description, row.Total }).ToListAsync(ct);
        var cash = await Local(db.WorkshopCashEntries).Where(row => row.Day >= first && row.Day <= last && row.CancelledAt == null)
            .Select(row => new { row.Id, row.SequenceNumber, row.Kind, row.Day, row.Description, row.Amount }).ToListAsync(ct);
        return [
            ..income.Select(row => new WaterOperatingEntry(row.IssuedOn, "Outra receita", RecordCode.Format(row.SequenceNumber, WorkshopReceivables.Prefix),
                row.Description, $"/contas-a-receber/{row.Id:D}", row.Amount)),
            ..expenses.Select(row => new WaterOperatingEntry(row.IssuedOn, "Despesa registrada", RecordCode.Format(row.SequenceNumber, WorkshopPayables.Prefix),
                row.Description, $"/contas-a-pagar/{row.Id:D}", -row.Total)),
            ..cash.Select(row => new WaterOperatingEntry(row.Day, row.Kind, RecordCode.Format(row.SequenceNumber, "CX"), row.Description,
                $"/caixa/{row.Id:D}", row.Kind == WorkshopCash.EntryIn ? row.Amount : -row.Amount))
        ];
    }

    private IQueryable<T> Local<T>(DbSet<T> rows) where T : class, IBranchRecord =>
        rows.AsNoTracking().Where(row => row.CompanyId == access.CompanyId && row.BranchId == access.BranchId);

    private static bool InRange(DateOnly when, DateOnly first, DateOnly last) => when >= first && when <= last;
}
