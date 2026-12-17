using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

public sealed partial class RentalManagementReports
{
    public const string ActiveCustomers = "clientes-mais-ativos";
    public const string CustomerRevenue = "receita-por-cliente";
    public const string InactiveCustomers = "clientes-inativos";
    public const string CustomerAbc = "curva-abc-clientes";

    public static IReadOnlyList<string> CustomerClasses { get; } = ["A", "B", "C"];
    public static bool IsCustomerReport(string view) => view is ActiveCustomers or CustomerRevenue or InactiveCustomers or CustomerAbc;

    private sealed class CustomerActivity
    {
        public Guid ClientId { get; init; }
        public int Rentals { get; init; }
        public DateTime? LastRental { get; init; }
    }

    private sealed class CustomerActivityRow
    {
        public Guid Id { get; init; }
        public string Name { get; init; } = "";
        public int Rentals { get; init; }
        public DateTime? LastRental { get; init; }
    }

    private sealed class ReportCustomer
    {
        public Guid Id { get; init; }
        public string Name { get; init; } = "";
        public bool Active { get; init; }
    }

    private sealed record CustomerPayment(Guid ClientId, decimal Credits, decimal Reversals);
    private sealed record CustomerReceipt(Guid Id, string Name, int PositiveTitles, decimal BalanceOfPositiveTitles, decimal Credits, decimal Reversals)
    {
        public decimal Net => Credits - Reversals;
        public decimal? Average => PositiveTitles == 0 ? null : decimal.Round(BalanceOfPositiveTitles / PositiveTitles, 2, MidpointRounding.AwayFromZero);
    }

    private sealed record CustomerConcentration(CustomerReceipt Customer, string Class, decimal Share, decimal Accumulated);

    private IQueryable<ReportCustomer> ReportCustomers() =>
        from location in Local(db.ClientUnits)
        join customer in db.Clients.AsNoTracking() on location.ClientId equals customer.Id
        where customer.CompanyId == access.CompanyId
        select new ReportCustomer { Id = location.Id, Name = customer.Name, Active = location.Active };

    private IQueryable<CustomerActivity> Activity(IQueryable<DispatchFact> dispatches) =>
        from item in dispatches
        join order in OperationalOrders() on item.Order equals order.Id
        group item by order.ClientUnitId into rentals
        select new CustomerActivity { ClientId = rentals.Key, Rentals = rentals.Count(), LastRental = rentals.Max(row => row.Day) };

    private IQueryable<CustomerActivityRow> ActivityCustomers(IQueryable<CustomerActivity> source, string? search, bool activeOnly)
    {
        var customers = ReportCustomers();
        if (activeOnly) customers = customers.Where(row => row.Active);
        if (search is { Length: > 0 }) customers = customers.Where(row => row.Name.Contains(search));
        return from row in source
               join customer in customers on row.ClientId equals customer.Id
               select new CustomerActivityRow { Id = customer.Id, Name = customer.Name, Rentals = row.Rentals, LastRental = row.LastRental };
    }

    private string? CustomerAddress(Guid id) => access.Unit.Can(Permission.Clients) ? $"/clientes?id={id:D}" : null;

    private async Task<(RentalReportSection[], string, string?, bool)> ActiveCustomersAsync(RentalReportFilter filter, int offset, int limit, CancellationToken ct)
    {
        var candidates = ActivityCustomers(Activity(DispatchesBetween(filter.From, filter.To)), filter.Selection?.Search, activeOnly: false);
        var selection = await candidates.OrderByDescending(row => row.Rentals).ThenBy(row => row.Name).ThenBy(row => row.Id)
            .Skip(offset).Take(limit + 1).ToArrayAsync(ct);
        return ([new("Ranking por locações iniciadas", ["Cliente", "Locações", "Última saída no período"], selection.Take(limit).Select(row =>
                new RentalReportRow([row.Name, row.Rentals, DateOnly.FromDateTime(row.LastRental!.Value)], CustomerAddress(row.Id))).ToArray())],
            "Cada ordem é contada uma vez pela data da saída confirmada. O técnico consulta apenas ordens atribuídas.", null, selection.Length > limit);
    }

    private async Task<(RentalReportSection[], string, string?, bool)> InactiveCustomersAsync(RentalReportFilter filter, int offset, int limit, CancellationToken ct)
    {
        var today = RentalAvailability.Today;
        var reference = filter.To < today ? filter.To : today;
        var from = filter.From.ToDateTime(TimeOnly.MinValue);
        var until = reference.ToDateTime(TimeOnly.MinValue);
        var history = Activity(Dispatches().Where(row => row.Day <= until));
        var candidates = ActivityCustomers(history.Where(row => row.LastRental < from), filter.Selection?.Search, activeOnly: true);
        var selection = filter.From > reference ? [] : await candidates.OrderBy(row => row.LastRental).ThenBy(row => row.Name).ThenBy(row => row.Id)
            .Skip(offset).Take(limit + 1).ToArrayAsync(ct);
        var rows = selection.Take(limit).Select(row =>
        {
            var last = DateOnly.FromDateTime(row.LastRental!.Value);
            return new RentalReportRow([row.Name, last, reference.DayNumber - last.DayNumber, row.Rentals], CustomerAddress(row.Id));
        }).ToArray();
        return ([new("Clientes sem nova locação", ["Cliente", "Última saída", "Dias sem nova saída", "Locações anteriores"], rows)],
            filter.From > reference ? "O período começa após a data de hoje."
                : $"Clientes ativos no cadastro, com saída confirmada anterior ao início e sem nova saída até {reference:dd/MM/yyyy}.",
            null, selection.Length > limit);
    }

    private async Task<CustomerReceipt[]> CustomerReceiptsAsync(RentalReportFilter filter, CancellationToken ct)
    {
        var amounts = await (from movement in Local(db.WorkshopReceiptPayments)
                             where movement.ReceivedOn >= filter.From && movement.ReceivedOn <= filter.To
                             join title in Local(db.WorkshopReceivables) on movement.ReceivableId equals title.Id
                             group movement by new { title.ClientUnitId, title.Id } into charge
                             select new CustomerPayment(charge.Key.ClientUnitId,
                                 charge.Sum(row => row.Amount > 0 ? row.Amount : 0m),
                                 -charge.Sum(row => row.Amount < 0 ? row.Amount : 0m))).ToArrayAsync(ct);
        if (amounts.Length == 0) return [];
        var names = await ReportCustomers().ToDictionaryAsync(row => row.Id, row => row.Name, ct);
        return amounts.GroupBy(row => row.ClientId).Select(customer =>
        {
            var positive = customer.Where(row => row.Credits > row.Reversals).ToArray();
            return new CustomerReceipt(customer.Key, names[customer.Key], positive.Length, positive.Sum(row => row.Credits - row.Reversals),
                customer.Sum(row => row.Credits), customer.Sum(row => row.Reversals));
        }).OrderByDescending(row => row.Net).ThenBy(row => row.Name, StringComparer.Create(Culture, ignoreCase: true)).ThenBy(row => row.Id).ToArray();
    }

    private static bool MatchCustomer(string name, string? search) => string.IsNullOrEmpty(search)
        || Culture.CompareInfo.IndexOf(name, search, CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) >= 0;

    private async Task<(RentalReportSection[], string, string?, bool)> CustomerRevenueAsync(RentalReportFilter filter, int offset, int limit, CancellationToken ct)
    {
        var items = (await CustomerReceiptsAsync(filter, ct)).Where(row => MatchCustomer(row.Name, filter.Selection?.Search)).ToArray();
        var credits = items.Sum(row => row.Credits);
        var reversals = items.Sum(row => row.Reversals);
        var rows = items.Skip(offset).Take(limit).Select(row => new RentalReportRow(
            [row.Name, row.PositiveTitles, row.Credits, row.Reversals, row.Net, row.Average], CustomerAddress(row.Id))).ToArray();
        return ([
            new("Movimentos dos clientes", ["Clientes com movimentos", "Créditos (R$)", "Estornos (R$)", "Receita líquida (R$)"],
                [new([items.Length, credits, reversals, credits - reversals])]),
            new("Receita e ticket por cliente", ["Cliente", "Cobranças com saldo líquido positivo", "Créditos (R$)", "Estornos (R$)",
                "Receita líquida (R$)", "Ticket médio (R$)"], rows)
        ], "O período usa a data da baixa e do estorno. O ticket é a média do recebido líquido nas cobranças com saldo líquido positivo no recorte. "
            + "Valores avulsos sem cliente ficam no consolidado financeiro.",
            null, offset + rows.Length < items.Length);
    }

    private async Task<(RentalReportSection[], string, string?, bool)> CustomerAbcAsync(RentalReportFilter filter, int offset, int limit, CancellationToken ct)
    {
        var items = await CustomerReceiptsAsync(filter, ct);
        var ranked = items.Where(row => row.Net > 0m).ToArray();
        var outside = items.Where(row => row.Net <= 0m).ToArray();
        var total = ranked.Sum(row => row.Net);
        var cumulative = 0m;
        var classification = new List<CustomerConcentration>(ranked.Length);
        foreach (var group in ranked.GroupBy(row => row.Net))
        {
            var customerClass = cumulative < total * 0.80m ? "A" : cumulative < total * 0.95m ? "B" : "C";
            foreach (var customer in group)
            {
                cumulative += customer.Net;
                classification.Add(new(customer, customerClass, customer.Net / total, cumulative / total));
            }
        }

        var selectedClass = filter.Selection?.CustomerClass;
        var found = classification.Where(row => (selectedClass is null || row.Class == selectedClass)
            && MatchCustomer(row.Customer.Name, filter.Selection?.Search)).ToArray();
        var rows = found.Skip(offset).Take(limit).Select(row => new RentalReportRow(
            [row.Customer.Name, row.Class, row.Customer.Net, Share(row.Share), Share(row.Accumulated)], CustomerAddress(row.Customer.Id))).ToArray();
        var groups = classification.ToLookup(row => row.Class);
        var summary = CustomerClasses.Select(customerClass =>
        {
            var group = groups[customerClass];
            var value = group.Sum(row => row.Customer.Net);
            return new RentalReportRow([customerClass, group.Count(), value, Share(total == 0 ? 0m : value / total)]);
        }).ToArray();
        return ([
            new("Distribuição na filial", ["Classe", "Clientes", "Receita líquida (R$)", "Participação"], summary),
            new("Concentração por cliente", ["Cliente", "Classe", "Receita líquida (R$)", "Participação", "Acumulado"], rows),
            new("Carteira fora da curva", ["Clientes com receita líquida zero ou negativa", "Saldo líquido (R$)"],
                [new([outside.Length, outside.Sum(row => row.Net)])])
        ], "A classificação usa a receita líquida positiva da filial. A inclui o grupo que alcança 80%. B segue até 95%. C reúne os demais. "
            + "Empates ficam na mesma classe. A busca e o filtro preservam o denominador e a posição acumulada.",
            null, offset + rows.Length < found.Length);
    }

    private static string Share(decimal value) => value.ToString("P1", Culture);
}
