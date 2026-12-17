namespace Tonni.Application;

public sealed partial class PestReports
{
    private static (PestReportMetric[], PestReportGroup[]) Summarize(string view, PestReportRow[] rows) => view switch
    {
        Operations => OperationMetrics(rows),
        Commercial => CommercialMetrics(rows),
        Financial => FinancialMetrics(rows),
        _ => StockMetrics(rows)
    };

    private static (PestReportMetric[], PestReportGroup[]) OperationMetrics(PestReportRow[] rows)
    {
        var visits = rows.Where(row => row.Kind == Visit).ToArray();
        var completed = visits.Where(row => row.Status == PestVisits.Completed).ToArray();
        var returns = completed.Count(row => row.Return);
        var inspections = rows.Where(row => row.Kind == Inspection).ToArray();
        return
        (
            [new("Visitas realizadas", completed.Length), new("Retornos realizados", returns),
                new("Taxa de retorno", completed.Length == 0 ? null : decimal.Round(100m * returns / completed.Length, 2), "percentual"),
                new("Inspeções confirmadas", inspections.Length)],
            [.. By("Situação das visitas", visits, row => row.Status),
             .. By("Visitas realizadas por técnico", completed, row => row.Person),
             .. By("Evidência nas inspeções", inspections, row => row.Item)]
        );
    }

    private static (PestReportMetric[], PestReportGroup[]) CommercialMetrics(PestReportRow[] rows)
    {
        var opportunities = rows.Where(row => row.Kind == Opportunity).ToArray();
        var quotes = rows.Where(row => row.Kind == Quote).ToArray();
        var converted = opportunities.Count(row => row.Status == PestCommercial.Contracted);
        var metrics = new List<PestReportMetric> { new("Oportunidades", opportunities.Length), new("Oportunidades contratadas", converted),
            new("Taxa de contratação", opportunities.Length == 0 ? null : decimal.Round(100m * converted / opportunities.Length, 2), "percentual") };
        if (quotes.Length > 0)
        {
            metrics.Add(new("Orçamentos no recorte", quotes.Length));
            metrics.Add(new("Aprovados ou convertidos", quotes.Count(row => row.Status is PestCommercial.Approved or PestCommercial.Converted)));
        }
        return
        (
            metrics.ToArray(),
            [.. By("Oportunidades por origem", opportunities, row => row.Origin),
             .. By("Etapas do funil", opportunities, row => row.Status),
             .. By("Situação dos orçamentos", quotes, row => row.Status, true),
             .. By("Orçamentos por responsável pelo cadastro", quotes, row => row.Person, true),
             .. SellerRanking(quotes)]
        );
    }

    private static IEnumerable<PestReportGroup> SellerRanking(IEnumerable<PestReportRow> quotes) =>
        quotes.Where(row => row.SellerId.HasValue && row.Status is PestCommercial.Approved or PestCommercial.Converted)
            .GroupBy(row => row.SellerId)
            .Select(group => new PestReportGroup("Ranking por vendedor", group.First().SellerName!, group.Count(), group.Sum(row => row.Amount)))
            .OrderByDescending(group => group.Amount).ThenByDescending(group => group.Count).ThenBy(group => group.Name, StringComparer.CurrentCultureIgnoreCase);

    private static (PestReportMetric[], PestReportGroup[]) FinancialMetrics(PestReportRow[] rows)
    {
        var revenue = rows.Where(row => row.Kind == Revenue).ToArray();
        var expense = rows.Where(row => row.Kind == Expense).ToArray();
        var activeRevenue = revenue.Where(Active).ToArray();
        var activeExpense = expense.Where(Active).ToArray();
        return
        (
            [new("Receita faturada", activeRevenue.Sum(row => row.Amount), "moeda"), new("Recebido desses títulos", activeRevenue.Sum(row => row.Paid), "moeda"),
             new("Saldo a receber", activeRevenue.Sum(row => row.Balance), "moeda"), new("Despesas lançadas", activeExpense.Sum(row => row.Amount), "moeda"),
             new("Pago dessas despesas", activeExpense.Sum(row => row.Paid), "moeda"), new("Saldo a pagar", activeExpense.Sum(row => row.Balance), "moeda")],
            [.. By("Receita por origem", activeRevenue, row => row.Origin, true),
             .. By("Situação das cobranças", revenue, row => row.Status, true),
             .. By("Despesas por tipo", expense, row => row.Item, true),
             .. By("Comissões por favorecido", activeExpense.Where(row => row.Item == PestExpenses.Commission), row => row.Person, true)]
        );
    }

    private static (PestReportMetric[], PestReportGroup[]) StockMetrics(PestReportRow[] rows)
    {
        var consumption = rows.Where(row => row.Kind == PestInventory.Application).ToArray();
        var supplies = rows.Where(row => row.Kind is PestInventory.Entrance or PestInventory.PurchaseReceipt).ToArray();
        var adjustments = rows.Where(row => row.Kind == PestInventory.PurchaseReversal);
        var costs = rows.Where(row => row.Kind == ProductCost && Active(row)).ToArray();
        var metrics = new List<PestReportMetric>
        {
            new("Baixas em aplicações", consumption.Length), new("Entradas de produtos", supplies.Length)
        };
        if (costs.Length > 0) metrics.Add(new("Custos de produto lançados", costs.Sum(row => row.Amount), "moeda"));
        return
        (
            metrics.ToArray(),
            [.. ByProduct("Consumo confirmado por produto", consumption),
             .. ByProduct("Entradas por produto", supplies.Concat(adjustments)),
             .. By("Custos de produto por serviço", costs, row => row.Service, true)]
        );
    }

    private static bool Active(PestReportRow row) => row.Status != WorkshopPayables.Cancelled;

    private static IEnumerable<PestReportGroup> By(string label, IEnumerable<PestReportRow> rows, Func<PestReportRow, string?> key, bool money = false) =>
        rows.GroupBy(row => key(row) is { Length: > 0 } name ? name : "Sem identificação", StringComparer.OrdinalIgnoreCase)
            .OrderByDescending(group => group.Count()).ThenBy(group => group.Key, StringComparer.CurrentCultureIgnoreCase)
            .Select(group => new PestReportGroup(label, group.Key, group.Count(), money ? group.Where(Active).Sum(row => row.Amount) : null));

    private static IEnumerable<PestReportGroup> ByProduct(string label, IEnumerable<PestReportRow> rows) =>
        rows.GroupBy(row => (row.Item, row.Unit)).OrderBy(group => group.Key.Item, StringComparer.CurrentCultureIgnoreCase).ThenBy(group => group.Key.Unit)
            .Select(group => new PestReportGroup(label, group.Key.Item ?? "", group.Count(), Unit: group.Key.Unit, Quantity: group.Sum(row => row.Quantity)));
}
