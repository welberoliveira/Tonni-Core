using Microsoft.EntityFrameworkCore;

namespace Tonni.Application;

public sealed record PestFinanceAnalysisFilter(string? Month, string? Service, string? Region, string? Frequency, string? SiteType, string? Method);
public sealed record PestFinanceAnalysisOptions(string[] Services, string[] Regions, string[] Frequencies, string[] SiteTypes, string[] Methods);
public sealed record PestFinanceAnalysisTicket(string Name, int Payments, decimal Income)
{
    public decimal? Average => Payments > 0 ? Income / Payments : null;
}
public sealed record PestFinanceAnalysisMonth(DateOnly Month, decimal Income, decimal Outgoing, decimal PriorIncome);
public sealed record PestFinanceAnalysisSeason(int Year, decimal?[] Months);
public sealed record PestFinanceAnalysisCohort(DateOnly Quarter, int Clients, int?[] Returning);
public sealed record PestFinanceAnalysisService(string Name, int Payments, decimal Income, decimal Cost, int UnknownCosts,
    decimal? Average, decimal? Share, decimal Overdue)
{
    public decimal? Profit => UnknownCosts > 0 ? null : Income - Cost;
    public decimal? Margin => Profit is decimal profit && Income > 0 ? profit / Income * 100 : null;
}
public sealed record PestFinanceAnalysis(PestFinanceAnalysisFilter Filter, PestFinanceAnalysisOptions Options, DateOnly Month, DateOnly PositionDate,
    IReadOnlyList<PestFinanceAnalysisTicket> Tickets, IReadOnlyList<PestFinanceAnalysisMonth> History,
    IReadOnlyList<PestFinanceAnalysisService> Services, IReadOnlyList<PestFinanceAnalysisSeason> Seasonality,
    IReadOnlyList<PestFinanceAnalysisCohort> Cohorts);

public sealed partial class PestReports
{
    public const string FinanceAnalysisPath = "/financeiro/analises";
    public const string FinanceAnalysisTitle = "Análises financeiras";
    private const string NoService = "Sem serviço vinculado";
    private const string NoRegion = "Sem região cadastrada";
    private const string NoSiteType = "Sem tipo cadastrado";
    private const string NoMethod = "Sem forma informada";
    private const string SingleService = "Única";
    private const string OtherRecurring = "Outra recorrência";

    public async Task<PestFinanceAnalysis> ReadFinanceAnalysisAsync(PestFinanceAnalysisFilter input, bool export, CancellationToken ct)
    {
        Require();
        access.Require(Tonni.Modules.Permission.Finance);
        var today = WorkshopPayables.Today;
        var month = FinanceReferenceMonth(input.Month, today);
        var filter = new PestFinanceAnalysisFilter(month.ToString("yyyy-MM", System.Globalization.CultureInfo.InvariantCulture),
            CompanyService.Text(input.Service, "Serviço", 2400, false), CompanyService.Text(input.Region, "Região", 120, false),
            CompanyService.Text(input.Frequency, "Frequência", 30, false), CompanyService.Text(input.SiteType, "Tipo de local", 40, false),
            CompanyService.Text(input.Method, "Pagamento", 50, false));
        var start = new DateOnly(month.Year - 2, 1, 1);
        var end = month.AddMonths(1);
        var sources = await ReadAnalysisSourcesAsync(start, month, end, today, ct);
        var metadata = await AnalysisMetadataAsync(sources.Income.Select(row => row.Scope)
            .Concat(sources.Expenses.Select(row => row.Scope)).Concat(sources.Overdue.Select(row => row.Scope))
            .Concat(sources.EarlierClients.Select(row => row.Scope)), ct);

        AnalysisDimension Describe(AnalysisScope scope) => metadata[scope];
        bool Match(AnalysisScope scope, string method)
        {
            var row = Describe(scope);
            return Same(row.Service, filter.Service) && Same(row.Region, filter.Region) && Same(row.Frequency, filter.Frequency)
                && Same(row.SiteType, filter.SiteType) && Same(AnalysisMethod(method), filter.Method);
        }

        var options = new PestFinanceAnalysisOptions(Options(metadata.Values, row => row.Service), Options(metadata.Values, row => row.Region),
            Options(metadata.Values, row => row.Frequency), Options(metadata.Values, row => row.SiteType),
            Options(sources.Income.Select(row => row.Method).Concat(sources.Expenses.Select(row => row.Method))
                .Concat(sources.Overdue.Select(row => row.Method)), AnalysisMethod));
        var incoming = sources.Income.Where(row => Match(row.Scope, row.Method)).ToArray();
        var outgoings = sources.Expenses.Where(row => Match(row.Scope, row.Method)).ToArray();
        var periodIncome = incoming.Where(row => row.Day >= month).ToArray();
        var periodPaid = periodIncome.Where(row => row.ActivePayment).ToArray();
        var overdue = sources.Overdue.Where(row => Match(row.Scope, row.Method)).ToArray();
        var incomeByMonth = incoming.GroupBy(row => PestBilling.Month(row.Day)).ToDictionary(group => group.Key, group => group.Sum(row => row.Amount));
        var expenseByMonth = outgoings.GroupBy(row => PestBilling.Month(row.Day)).ToDictionary(group => group.Key, group => group.Sum(row => row.Amount));
        var history = Enumerable.Range(0, 12).Select(index => month.AddMonths(index - 11))
            .Select(day => new PestFinanceAnalysisMonth(day, incomeByMonth.GetValueOrDefault(day), expenseByMonth.GetValueOrDefault(day),
                incomeByMonth.GetValueOrDefault(day.AddYears(-1)))).ToArray();
        var seasons = Enumerable.Range(start.Year, 3).Select(year => new PestFinanceAnalysisSeason(year,
            Enumerable.Range(1, 12).Select(number => new DateOnly(year, number, 1))
                .Select(day => day <= month ? incomeByMonth.GetValueOrDefault(day) : (decimal?)null).ToArray())).ToArray();
        var earlier = sources.EarlierClients.Where(row => Match(row.Scope, row.Method)).Select(row => row.Client).ToHashSet();
        var cohorts = AnalysisCohorts(incoming, earlier, month);

        var firstCosts = sources.FirstCollections.Where(row => Match(row.Scope, row.Method))
            .GroupBy(row => Describe(row.Scope).Service, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => (Known: group.Sum(row => row.Cost ?? 0), Unknown: group.Count(row => !row.Cost.HasValue)),
                StringComparer.OrdinalIgnoreCase);
        var byService = periodIncome.ToLookup(row => Describe(row.Scope).Service, StringComparer.OrdinalIgnoreCase);
        var arrears = overdue.ToLookup(row => Describe(row.Scope).Service, StringComparer.OrdinalIgnoreCase);
        var paidVolume = periodIncome.Sum(row => row.Amount);
        var services = byService.Select(group => group.Key).Union(arrears.Select(group => group.Key), StringComparer.OrdinalIgnoreCase)
            .Select(name =>
            {
                var group = byService[name];
                var paid = group.Where(row => row.ActivePayment).ToArray();
                var total = group.Sum(row => row.Amount);
                var cost = firstCosts.GetValueOrDefault(name);
                return new PestFinanceAnalysisService(name, paid.Length, total, cost.Known, cost.Unknown,
                    paid.Length > 0 ? paid.Average(row => row.Amount) : null, paidVolume > 0 ? total / paidVolume * 100 : null,
                    arrears[name].Sum(row => row.Amount));
            }).OrderByDescending(row => row.Income).ThenBy(row => row.Name, StringComparer.CurrentCultureIgnoreCase).ToArray();
        PestFinanceAnalysisTicket Ticket(string name, IEnumerable<AnalysisCash> rows)
        {
            var amounts = rows.Select(row => row.Amount).ToArray();
            return new(name, amounts.Length, amounts.Sum());
        }
        var tickets = new[]
        {
            Ticket("Geral", periodPaid),
            Ticket("Mensal", periodPaid.Where(row => Describe(row.Scope).Frequency == "Mensal")),
            Ticket("Recorrente", periodPaid.Where(row => Describe(row.Scope).Frequency != SingleService)),
            Ticket("Avulso", periodPaid.Where(row => Describe(row.Scope).Frequency == SingleService))
        };

        audit.Log(Guid.Empty, export ? "dedet.analises_financeiras_exportar" : "dedet.analises_financeiras_consultar");
        await db.SaveChangesAsync(ct);
        return new(filter, options, month, today, tickets, history, services, seasons, cohorts);
    }

    private static DateOnly AnalysisQuarter(DateOnly day) => new(day.Year, (day.Month - 1) / 3 * 3 + 1, 1);

    private static PestFinanceAnalysisCohort[] AnalysisCohorts(IEnumerable<AnalysisCash> income, IReadOnlySet<Guid> earlierClients, DateOnly month)
    {
        var quarter = AnalysisQuarter(month);
        var returning = income.Where(row => row.ActivePayment && !earlierClients.Contains(row.Client))
            .GroupBy(row => row.Client).Select(group => group.Select(row => AnalysisQuarter(row.Day)).ToHashSet())
            .ToLookup(quarters => quarters.Min());
        return Enumerable.Range(0, 6).Select(index => quarter.AddMonths((index - 5) * 3)).Select(origin =>
        {
            var clients = returning[origin].ToArray();
            var counts = Enumerable.Range(0, 6).Select(index => origin.AddMonths(index * 3))
                .Select(period => period <= quarter ? clients.Count(client => client.Contains(period)) : (int?)null).ToArray();
            return new PestFinanceAnalysisCohort(origin, clients.Length, counts);
        }).ToArray();
    }

    private static string AnalysisMethod(string? method) => string.IsNullOrWhiteSpace(method) ? NoMethod : method;
}
