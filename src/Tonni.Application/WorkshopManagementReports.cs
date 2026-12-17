using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record WorkshopAbcRow(string Code, string Product, Guid Material, decimal Sold, decimal Returned,
    decimal Gross, decimal Discount, decimal Refund, decimal Net, decimal? Share, decimal? Cumulative, string Class);
public sealed record WorkshopAbcReport(DateOnly From, DateOnly To, string Search, string? Class,
    decimal Gross, decimal Discount, decimal Refund, decimal Net, decimal PositiveNet,
    int Products, int ClassA, int ClassB, int ClassC, int Matches, int Page, IReadOnlyList<WorkshopAbcRow> Rows);

public sealed record WorkshopDreRow(DateOnly? Month, decimal CounterGross, decimal CounterDiscount, decimal CounterRefund,
    decimal OrderCharges, decimal OtherCharges, decimal OtherEntries, decimal AccountsPayable, decimal OtherExpenses,
    decimal InventoryPurchases, int StockIssues, int StockReturns, decimal CounterMaterialCost, decimal ServiceMaterialCost,
    decimal MaterialReturnCredit)
{
    public decimal Gross => CounterGross + OrderCharges + OtherCharges;
    public decimal Deductions => CounterDiscount + CounterRefund;
    public decimal NetRevenue => Gross - Deductions;
    public decimal Expenses => AccountsPayable + OtherExpenses;
    public decimal NetMaterialCost => CounterMaterialCost + ServiceMaterialCost - MaterialReturnCredit;
    public decimal? MarginAfterMaterials => StockIssues == 0 && StockReturns == 0 ? NetRevenue - NetMaterialCost : null;
    public decimal RecordedResult => NetRevenue - NetMaterialCost + OtherEntries - Expenses;
}
public sealed record WorkshopDreReport(string Mode, int Year, DateOnly From, DateOnly To,
    WorkshopDreRow Total, IReadOnlyList<WorkshopDreRow> Months);

public sealed class WorkshopManagementReports(TonniDb db, Access access, AccessService audit, Product product)
{
    public const string AbcPath = "/relatorios/curva-abc";
    public const string AbcTitle = "Curva ABC de produtos";
    public const string DrePath = "/relatorios/dre";
    public const string DreTitle = "DRE gerencial";
    public const string Monthly = "mensal";
    public const string Period = "periodo";
    public const string Unclassified = "Sem classe";
    public const int PageSize = 25;
    private static readonly CultureInfo Portuguese = CultureInfo.GetCultureInfo("pt-BR");
    private static readonly TimeZoneInfo SaoPaulo = TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo");

    private sealed record SaleProduct(Guid Sale, DateOnly SaleDay, DateOnly? RefundDay, decimal Subtotal, decimal Discount,
        int Position, Guid Material, string Code, string Name, decimal Quantity, decimal Gross);
    private sealed record DatedAmount(DateOnly Day, decimal Amount);

    public static bool CanRead(AllowedUnit unit) => unit.Administrator && unit.Can(Permission.Reports) && unit.Can(Permission.Finance);

    public void Require()
    {
        if (product.Slug != "extintores") throw new MissingRecord();
        if (!CanRead(access.Unit)) throw new AccessDenied();
    }

    public async Task<WorkshopAbcReport> AbcAsync(DateOnly? from, DateOnly? to, string? search, string? filterClass, int page,
        bool export, CancellationToken ct)
    {
        Require();
        var (first, last) = Range(from, to);
        var query = CompanyService.Text(search, "Busca", 120, false);
        var selected = string.IsNullOrWhiteSpace(filterClass) ? null : filterClass.Trim();
        if (selected is not (null or "A" or "B" or "C" or Unclassified)) throw new InvalidData("Selecione uma classe válida.");

        var figures = await ProductFiguresAsync(first, last, ct);
        var ordered = figures.OrderByDescending(row => row.Net).ThenBy(row => row.Code, StringComparer.Ordinal).ThenBy(row => row.Material).ToArray();
        var positive = ordered.Where(row => row.Net > 0).Sum(row => row.Net);
        decimal cumulative = 0;
        var ranked = new List<WorkshopAbcRow>(ordered.Length);
        foreach (var tie in ordered.GroupBy(row => row.Net))
        {
            if (tie.Key <= 0)
            {
                ranked.AddRange(tie);
                continue;
            }
            var grade = cumulative * 100 < positive * 80 ? "A" : cumulative * 100 < positive * 95 ? "B" : "C";
            foreach (var row in tie)
            {
                cumulative += row.Net;
                ranked.Add(row with { Class = grade, Share = row.Net / positive, Cumulative = cumulative / positive });
            }
        }
        var results = ranked.Where(row => (selected is null || row.Class == selected)
            && (query.Length == 0 || Matches(row.Code, query) || Matches(row.Product, query))).ToArray();
        page = Math.Clamp(page, 1, 10000);
        await AuditAsync(export ? "oficina.abc_exportar" : "oficina.abc_consultar", first, last, ct);
        return new(first, last, query, selected, ordered.Sum(row => row.Gross), ordered.Sum(row => row.Discount),
            ordered.Sum(row => row.Refund), ordered.Sum(row => row.Net), positive, ordered.Length,
            ranked.Count(row => row.Class == "A"), ranked.Count(row => row.Class == "B"), ranked.Count(row => row.Class == "C"),
            results.Length, page, export ? results : results.Skip((page - 1) * PageSize).Take(PageSize).ToArray());
    }

    public async Task<WorkshopDreReport> DreAsync(string? mode, int? year, DateOnly? from, DateOnly? to, bool export, CancellationToken ct)
    {
        Require();
        mode ??= Monthly;
        var selected = year ?? WorkshopPayables.Today.Year;
        if (mode is not (Monthly or Period) || selected is < 1000 or > 9998
            || mode == Monthly && (from.HasValue || to.HasValue) || mode == Period && year.HasValue)
            throw new InvalidData("Selecione o ano no modo mensal ou informe as datas do período.");
        var (first, last) = mode == Monthly ? (new DateOnly(selected, 1, 1), new DateOnly(selected, 12, 31)) : Range(from, to);
        var sales = Sales(first, last);
        var dailyCounter = await sales.Where(sale => sale.SaleDay >= first && sale.SaleDay <= last)
            .GroupBy(sale => sale.SaleDay).Select(day => new { Day = day.Key!.Value, Gross = day.Sum(sale => sale.Subtotal),
                Discount = day.Sum(sale => sale.Discount) }).ToArrayAsync(ct);
        var refunds = await sales.Where(sale => sale.RefundDay >= first && sale.RefundDay <= last)
            .GroupBy(sale => sale.RefundDay).Select(day => new DatedAmount(day.Key!.Value, day.Sum(sale => sale.Total))).ToArrayAsync(ct);
        var receivables = await Local(db.WorkshopReceivables).Where(row => row.CancelledAt == null && row.IssuedOn >= first && row.IssuedOn <= last)
            .GroupBy(row => new { row.IssuedOn, FromOrder = row.OrderId.HasValue }).Select(group =>
                new { Day = group.Key.IssuedOn, group.Key.FromOrder, Amount = group.Sum(row => row.Amount) }).ToArrayAsync(ct);
        var payables = await Local(db.WorkshopPayables).Where(row => row.CancelledAt == null && row.IssuedOn >= first && row.IssuedOn <= last)
            .GroupBy(row => new { row.IssuedOn, Inventory = row.PurchaseId.HasValue }).Select(group =>
                new { Day = group.Key.IssuedOn, group.Key.Inventory, Amount = group.Sum(row => row.Total) }).ToArrayAsync(ct);
        var entries = await Local(db.WorkshopCashEntries).Where(row => row.CancelledAt == null && row.Day >= first && row.Day <= last)
            .GroupBy(row => new { row.Day, row.Kind }).Select(group =>
                new { group.Key.Day, group.Key.Kind, Amount = group.Sum(row => row.Amount) }).ToArrayAsync(ct);
        var start = LocalMidnight(first);
        var end = LocalMidnight(last.AddDays(1));
        var stockMovements = await Local(db.WorkshopMaterialMovements)
            .Where(row => row.Created >= start && row.Created < end && (row.Kind == WorkshopCounter.StockReturn
                || row.Quantity < 0 && (row.OrderId.HasValue || row.Kind == WorkshopCounter.StockSale)))
            .Select(row => new { row.Created, row.Kind, row.CostAmount }).ToArrayAsync(ct);

        DateOnly? Bucket(DateOnly day) => mode == Monthly ? WorkshopCash.MonthOf(day) : null;
        var grossByMonth = dailyCounter.ToLookup(row => Bucket(row.Day));
        var refundsByMonth = refunds.ToLookup(row => Bucket(row.Day));
        var chargesByMonth = receivables.ToLookup(row => Bucket(row.Day));
        var expensesByMonth = payables.ToLookup(row => Bucket(row.Day));
        var entriesByMonth = entries.ToLookup(row => Bucket(row.Day));
        var stockByMonth = stockMovements.ToLookup(row => Bucket(DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(row.Created, SaoPaulo).DateTime)));
        WorkshopDreRow Row(DateOnly? month) => new(month, grossByMonth[month].Sum(row => row.Gross),
            grossByMonth[month].Sum(row => row.Discount), refundsByMonth[month].Sum(row => row.Amount),
            chargesByMonth[month].Where(row => row.FromOrder).Sum(row => row.Amount),
            chargesByMonth[month].Where(row => !row.FromOrder).Sum(row => row.Amount),
            entriesByMonth[month].Where(row => row.Kind == WorkshopCash.EntryIn).Sum(row => row.Amount),
            expensesByMonth[month].Where(row => !row.Inventory).Sum(row => row.Amount),
            entriesByMonth[month].Where(row => row.Kind == WorkshopCash.EntryOut).Sum(row => row.Amount),
            expensesByMonth[month].Where(row => row.Inventory).Sum(row => row.Amount),
            stockByMonth[month].Count(row => !row.CostAmount.HasValue && row.Kind != WorkshopCounter.StockReturn),
            stockByMonth[month].Count(row => !row.CostAmount.HasValue && row.Kind == WorkshopCounter.StockReturn),
            stockByMonth[month].Where(row => row.Kind == WorkshopCounter.StockSale).Sum(row => row.CostAmount ?? 0),
            stockByMonth[month].Where(row => row.Kind is not (WorkshopCounter.StockReturn or WorkshopCounter.StockSale)).Sum(row => row.CostAmount ?? 0),
            stockByMonth[month].Where(row => row.Kind == WorkshopCounter.StockReturn).Sum(row => row.CostAmount ?? 0));
        var months = mode == Monthly ? Enumerable.Range(1, 12).Select(month => Row(new DateOnly(selected, month, 1))).ToArray() : [];
        var total = mode == Period ? Row(null) : new WorkshopDreRow(null, months.Sum(row => row.CounterGross),
            months.Sum(row => row.CounterDiscount), months.Sum(row => row.CounterRefund), months.Sum(row => row.OrderCharges),
            months.Sum(row => row.OtherCharges), months.Sum(row => row.OtherEntries), months.Sum(row => row.AccountsPayable),
            months.Sum(row => row.OtherExpenses), months.Sum(row => row.InventoryPurchases), months.Sum(row => row.StockIssues),
            months.Sum(row => row.StockReturns), months.Sum(row => row.CounterMaterialCost), months.Sum(row => row.ServiceMaterialCost),
            months.Sum(row => row.MaterialReturnCredit));
        await AuditAsync(export ? "oficina.dre_exportar" : "oficina.dre_consultar", first, last, ct);
        return new(mode, first.Year, first, last, total, months);
    }

    internal async Task<WorkshopAbcRow[]> ProductFiguresAsync(DateOnly first, DateOnly last, CancellationToken ct)
    {
        Require();
        var lines = await (from sale in Sales(first, last)
                           join line in Local(db.WorkshopCounterItems).Where(row => row.MaterialId.HasValue) on sale.Id equals line.SaleId
                           select new SaleProduct(sale.Id, sale.SaleDay!.Value, sale.RefundDay, sale.Subtotal, sale.Discount,
                               line.Number, line.MaterialId!.Value, line.MaterialCode, line.Description, line.Quantity, line.Total)).ToArrayAsync(ct);
        var figures = from saleLines in lines.GroupBy(row => row.Sale)
                      from item in AllocateProducts(saleLines)
                      let sold = Within(item.Product.SaleDay, first, last)
                      let refunded = item.Product.RefundDay is DateOnly day && Within(day, first, last)
                      group (item.Product, Sold: sold ? item.Product.Quantity : 0, Returned: refunded ? item.Product.Quantity : 0,
                          Gross: sold ? item.Product.Gross : 0, Discount: sold ? item.Discount : 0,
                          Refund: refunded ? item.Product.Gross - item.Discount : 0) by item.Product.Material into material
                      let latest = material.Select(row => row.Product).OrderByDescending(row => row.SaleDay)
                          .ThenByDescending(row => row.Sale).ThenByDescending(row => row.Position).First()
                      let gross = material.Sum(row => row.Gross)
                      let discounts = material.Sum(row => row.Discount)
                      let refunds = material.Sum(row => row.Refund)
                      select new WorkshopAbcRow(latest.Code, latest.Name, material.Key, material.Sum(row => row.Sold),
                          material.Sum(row => row.Returned), gross, discounts, refunds, gross - discounts - refunds, null, null, Unclassified);
        return figures.ToArray();
    }

    private IQueryable<WorkshopCounterSale> Sales(DateOnly first, DateOnly last) => Local(db.WorkshopCounterSales)
        .Where(row => row.Posted != null && ((row.SaleDay >= first && row.SaleDay <= last) || (row.RefundDay >= first && row.RefundDay <= last)));

    private IQueryable<T> Local<T>(DbSet<T> rows) where T : class, IBranchRecord =>
        rows.AsNoTracking().Where(row => row.CompanyId == access.CompanyId && row.BranchId == access.BranchId);

    private static IEnumerable<(SaleProduct Product, decimal Discount)> AllocateProducts(IEnumerable<SaleProduct> lines)
    {
        var sorted = lines.OrderBy(row => row.Position).ToArray();
        var sale = sorted[0];
        var subtotal = sorted.Sum(row => row.Gross);
        var discount = subtotal > 0 ? WorkshopCounter.ProductDiscount(sale.Discount, sale.Subtotal, subtotal) : 0;
        decimal gross = 0, allocated = 0;
        foreach (var line in sorted)
        {
            gross += line.Gross;
            var throughLine = discount > 0 ? WorkshopCounter.ProductDiscount(discount, subtotal, gross) : 0;
            yield return (line, throughLine - allocated);
            allocated = throughLine;
        }
    }

    private static (DateOnly From, DateOnly To) Range(DateOnly? from, DateOnly? to)
    {
        var today = WorkshopPayables.Today;
        var first = from ?? WorkshopCash.MonthOf(to ?? today);
        var last = to ?? today;
        if (first.Year < 1000 || last.Year > 9998 || last < first || last.DayNumber - first.DayNumber > 365)
            throw new InvalidData("Informe um período válido de até 366 dias.");
        return (first, last);
    }

    private static bool Within(DateOnly day, DateOnly first, DateOnly last) => day >= first && day <= last;
    private static DateTimeOffset LocalMidnight(DateOnly day)
    {
        var local = day.ToDateTime(TimeOnly.MinValue);
        return new DateTimeOffset(local, SaoPaulo.GetUtcOffset(local));
    }

    private static bool Matches(string value, string term) =>
        Portuguese.CompareInfo.IndexOf(value, term, CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) >= 0;

    private Task AuditAsync(string action, DateOnly from, DateOnly to, CancellationToken ct)
    {
        audit.Log(access.BranchId, action, detail: $"{from:dd/MM/yyyy} a {to:dd/MM/yyyy}");
        return db.SaveChangesAsync(ct);
    }
}
