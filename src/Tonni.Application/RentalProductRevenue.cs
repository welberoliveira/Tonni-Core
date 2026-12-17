using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;

namespace Tonni.Application;

public sealed partial class RentalManagementReports
{
    public const string RevenueByProduct = "receita-por-produto";
    public const string RevenueByCategory = "receita-por-categoria";

    private const string MissingProductBasis = "Principal sem atribuição comprovada";
    private const string CategoryWithoutProduct = "Principal identificado apenas por categoria";
    private const string FreightRevenue = "Frete do orçamento";
    private const string OtherBillingRevenue = "Acréscimos e demais componentes do acerto";
    private const string LateChargeRevenue = "Multa e juros";
    private const string ManualCashRevenue = "Entradas avulsas";

    private sealed record ProductReceipt(Guid Bill, decimal Amount, decimal Principal);
    private sealed record ReceiptBasis(Guid Id, Guid? Order, Guid Client, decimal Total, string? Original);
    private sealed record ProductRevenueBucket(ProductGroup? Product = null, string? Category = null, string? Reason = null);
    private sealed record ProductRevenueWeight(ProductRevenueBucket Bucket, decimal Weight, string Key);
    private sealed record ProductRevenuePortion(ProductRevenueWeight Source, decimal Cents, decimal Fraction);

    private readonly record struct ProductRevenueMoney(decimal Credits, decimal Reversals)
    {
        public decimal Net => Credits - Reversals;
    }
    private sealed record ProductRevenueTotal(ProductGroup Product, ProductRevenueMoney Amounts);

    private async Task<Dictionary<ProductRevenueBucket, ProductRevenueMoney>> ProductRevenueAmountsAsync(
        RentalReportFilter filter, IReadOnlyDictionary<string, InventoryUnit> inventory, CancellationToken ct,
        IQueryable<Guid>? selectedOrders = null)
    {
        var movements = Local(db.WorkshopReceiptPayments).Where(row => row.ReceivedOn >= filter.From && row.ReceivedOn <= filter.To);
        var titles = Local(db.WorkshopReceivables);
        if (selectedOrders is not null) titles = titles.Where(row => row.OrderId.HasValue && selectedOrders.Contains(row.OrderId.Value));
        var involved = titles.Where(title => movements.Any(row => row.ReceivableId == title.Id));
        var scope = involved.Where(title => title.OrderId != null).Select(title => title.OrderId!.Value);
        var applied = Local(db.WorkEvents).Where(row => row.Stage == "receber" && !row.Held);
        var basis = await (from title in involved
                           join billing in applied on title.BillingEventId equals (Guid?)billing.Id into matched
                           from billing in matched.DefaultIfEmpty()
                           select new ReceiptBasis(title.Id, title.OrderId, title.ClientUnitId, title.Amount,
                               billing == null ? null : TonniDb.JsonText(billing.Values, "$.valor"))).ToArrayAsync(ct);
        var physical = (await Local(db.Reservations).Where(row => scope.Contains(row.OrderId))
            .Select(row => new { row.OrderId, row.Asset }).ToArrayAsync(ct)).ToLookup(row => row.OrderId, row => row.Asset);
        var quotes = (await Local(db.RentalQuotes).Where(row => row.OrderId != null && scope.Contains(row.OrderId.Value)
                && row.State == RentalQuotes.Approved)
            .Select(row => new { Order = row.OrderId!.Value, row.ClientUnitId, row.Snapshot }).ToArrayAsync(ct))
            .ToLookup(row => (row.Order, row.ClientUnitId), row => row.Snapshot);
        var received = await (from move in movements
                              join title in titles on move.ReceivableId equals title.Id
                              select new ProductReceipt(title.Id, move.Amount, move.PrincipalAmount ?? move.Amount)).ToArrayAsync(ct);

        var weights = basis.ToDictionary(row => row.Id, row =>
        {
            if (row.Order is not Guid order) return Array.Empty<ProductRevenueWeight>();
            var sources = quotes[(order, row.Client)].ToArray();
            return sources.Length > 1 ? [] : RevenueBasis(row, physical[order].ToArray(), sources.SingleOrDefault(), inventory);
        });
        var result = new Dictionary<ProductRevenueBucket, ProductRevenueMoney>();
        void Add(ProductRevenueBucket key, decimal amount)
        {
            if (amount == 0m) return;
            var current = result.GetValueOrDefault(key);
            result[key] = new(current.Credits + Math.Max(0m, amount), current.Reversals + Math.Max(0m, -amount));
        }
        foreach (var payment in received)
        {
            var source = weights.GetValueOrDefault(payment.Bill) ?? [];
            foreach (var (bucket, amount) in SplitProductRevenue(payment.Principal, source)) Add(bucket, amount);
            Add(new(Reason: LateChargeRevenue), payment.Amount - payment.Principal);
        }

        if (selectedOrders is null)
        {
            var manual = await Local(db.WorkshopCashEntries)
                .Where(row => row.Kind == WorkshopCash.EntryIn && row.CancelledAt == null && row.Day >= filter.From && row.Day <= filter.To)
                .SumAsync(row => (decimal?)row.Amount, ct) ?? 0m;
            Add(new(Reason: ManualCashRevenue), manual);
        }
        return result;
    }

    private static ProductRevenueWeight[] RevenueBasis(ReceiptBasis title, string[] assets, string? quoteData,
        IReadOnlyDictionary<string, InventoryUnit> inventory)
    {
        if (assets.Length == 0 || title.Total <= 0) return [];
        var original = decimal.TryParse(title.Original, NumberStyles.Number, CultureInfo.InvariantCulture, out var saved) ? (decimal?)saved : null;
        if (quoteData is not null)
        {
            RentalQuoteSnapshot? quote;
            try { quote = RentalQuotes.ReadSnapshot(quoteData); }
            catch (JsonException) { return []; }
            catch (InvalidOperationException) { return []; }
            if (quote.Lines is not { Count: > 0 } || quote.Freight < 0m || quote.Subtotal < quote.Discount || quote.Discount < 0m
                || quote.Total <= 0m || quote.Total != quote.Subtotal - quote.Discount + quote.Freight
                || quote.Lines.Any(line => line.Price is null || line.Price.Subtotal < 0m)
                || quote.Lines.Sum(line => line.Price.Subtotal) != quote.Subtotal
                || quote.Lines.Count != assets.Length || !assets.ToHashSet(StringComparer.OrdinalIgnoreCase).SetEquals(quote.Lines.Select(line => line.Code))
                || (original ?? title.Total) != quote.Total)
                return [];
            var rental = quote.Subtotal - quote.Discount;
            var lines = rental > 0m ? quote.Lines.Where(line => line.Price.Subtotal > 0m)
                .Select(line => new ProductRevenueWeight(new(Product: ProductFor(inventory, line.Code, line.Name)),
                    rental * line.Price.Subtotal / quote.Subtotal, "0/" + line.Code)).ToList() : [];
            if (quote.Freight > 0m) lines.Add(new(new(Reason: FreightRevenue), quote.Freight, "1/frete"));
            if (title.Total > quote.Total) lines.Add(new(new(Reason: OtherBillingRevenue), title.Total - quote.Total, "2/acerto"));
            return lines.ToArray();
        }

        if (original is not > 0m || assets.Any(code => !inventory.ContainsKey(code))) return [];
        var products = assets.Select(code => ProductFor(inventory, code)).DistinctBy(product => product.Key).ToArray();
        var categories = products.Select(row => row.Category).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        if (categories.Length != 1) return [];
        var target = products.Length == 1 ? new ProductRevenueBucket(Product: products[0])
            : new ProductRevenueBucket(Category: categories[0], Reason: CategoryWithoutProduct);
        var extra = title.Total - original.Value;
        return extra > 0m ? [new(target, original.Value, "0/rental"), new(new(Reason: OtherBillingRevenue), extra, "2/acerto")]
            : [new(target, original.Value, "0/rental")];
    }

    private static IEnumerable<(ProductRevenueBucket Bucket, decimal Amount)> SplitProductRevenue(decimal amount, ProductRevenueWeight[] basis)
    {
        if (amount == 0m) yield break;
        if (basis.Length == 0)
        {
            yield return (new(Reason: MissingProductBasis), amount);
            yield break;
        }
        var cents = Math.Abs(amount) * 100m;
        var total = basis.Sum(row => row.Weight);
        var portions = basis.Select(row =>
        {
            var exact = cents * row.Weight / total;
            var whole = decimal.Floor(exact);
            return new ProductRevenuePortion(row, whole, exact - whole);
        }).OrderByDescending(row => row.Fraction).ThenBy(row => row.Source.Key, StringComparer.Ordinal).ToArray();
        var residual = (int)(cents - portions.Sum(row => row.Cents));
        for (var i = 0; i < portions.Length; i++)
        {
            var entry = portions[i];
            yield return (entry.Source.Bucket, Math.Sign(amount) * (entry.Cents + (i < residual ? 1m : 0m)) / 100m);
        }
    }

    private static ProductRevenueMoney RevenueTotals(IEnumerable<ProductRevenueMoney> values) =>
        values.Aggregate(default(ProductRevenueMoney), (total, next) =>
            new(total.Credits + next.Credits, total.Reversals + next.Reversals));

    private static IEnumerable<ProductRevenueTotal> ProductTotals(Dictionary<ProductRevenueBucket, ProductRevenueMoney> values) =>
        values.Where(row => row.Key.Product is not null).GroupBy(row => row.Key.Product!.Key)
            .Select(group => new ProductRevenueTotal(group.First().Key.Product!, RevenueTotals(group.Select(row => row.Value))));

    private async Task<(RentalReportSection[], string, string?, bool)> ProductRevenueAsync(RentalReportFilter filter, int offset, int limit, CancellationToken ct)
    {
        const string basis = "Valores pela data da baixa e do estorno. O principal é distribuído pelo orçamento aprovado ou pela identificação do acervo no acerto. "
            + "O rateio usa os componentes conhecidos e conserva os centavos de cada movimento. O filtro de busca preserva os totais da filial.";
        var amounts = await ProductRevenueAmountsAsync(filter, await ProductInventoryAsync(false, ct), ct);
        var byCategory = filter.View == RevenueByCategory;
        var found = amounts.Where(row => row.Key.Product is not null || byCategory && row.Key.Category is not null).ToArray();
        var assigned = RevenueTotals(found.Select(row => row.Value));
        var missing = amounts.Where(row => row.Key.Reason is not null && !(byCategory && row.Key.Category is not null))
            .GroupBy(row => row.Key.Reason!).OrderBy(group => group.Key).Select(group => (group.Key, Money: RevenueTotals(group.Select(row => row.Value)))).ToArray();
        var all = RevenueTotals(amounts.Values);
        var unassigned = RevenueTotals(missing.Select(row => row.Money));

        var productRows = ProductTotals(amounts).Select(row => (Name: row.Product.Name, Category: row.Product.Category, Money: row.Amounts));
        var categoryRows = found.GroupBy(row => row.Key.Product?.Category ?? row.Key.Category!, StringComparer.OrdinalIgnoreCase)
            .Select(group => (Name: group.Key, Category: group.Key, Money: RevenueTotals(group.Select(row => row.Value))));
        var selected = (byCategory ? categoryRows : productRows).Where(row => MatchCustomer(row.Name, filter.Selection?.Search)
            || MatchCustomer(row.Category, filter.Selection?.Search)).OrderByDescending(row => row.Money.Net)
            .ThenBy(row => row.Name, StringComparer.OrdinalIgnoreCase).ThenBy(row => row.Category, StringComparer.OrdinalIgnoreCase).ToArray();
        var rows = selected.Skip(offset).Take(limit).Select(row =>
        {
            object? share = assigned.Net > 0m ? Share(row.Money.Net / assigned.Net) : null;
            object?[] values = [row.Money.Credits, row.Money.Reversals, row.Money.Net, share];
            return new RentalReportRow(byCategory ? [row.Name, .. values] : [row.Name, row.Category, .. values]);
        }).ToArray();
        string[] amountsColumns = ["Créditos (R$)", "Estornos (R$)", "Receita líquida (R$)"];
        string[] headings = byCategory ? ["Categoria", .. amountsColumns, "Participação no atribuído"]
            : ["Produto", "Categoria", .. amountsColumns, "Participação no atribuído"];
        return ([
            new("Conciliação da filial", ["Total", .. amountsColumns], [
                new(["Receita de caixa", all.Credits, all.Reversals, all.Net]),
                new(["Receita atribuída", assigned.Credits, assigned.Reversals, assigned.Net]),
                new(["Valores em separado", unassigned.Credits, unassigned.Reversals, unassigned.Net])]),
            new(byCategory ? "Receita por categoria de produto" : "Receita por produto", headings, rows),
            new("Valores em separado", ["Origem", .. amountsColumns], missing.Select(row =>
                new RentalReportRow([row.Key, row.Money.Credits, row.Money.Reversals, row.Money.Net])).ToArray())
        ], basis, null, offset + rows.Length < selected.Length);
    }
}
