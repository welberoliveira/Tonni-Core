using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

public sealed partial class RentalManagementReports
{
    public const string WeeklyReport = "semanal-gerencial";

    public static DateOnly WeekStart(DateOnly day) => day.AddDays(-(((int)day.DayOfWeek + 6) % 7));

    private async Task<(RentalReportSection[], string, string?, bool)> WeeklyAsync(RentalReportFilter filter, bool export,
        bool includeAmounts, CancellationToken ct)
    {
        var dispatches = await DispatchDetails(DispatchesBetween(filter.From, filter.To)).GroupBy(row => row.Day)
            .Select(group => new { Day = group.Key!.Value, Orders = group.Count(), Units = group.Sum(row => row.Quantity) }).ToArrayAsync(ct);
        var visibleOrders = OperationalOrders().Select(row => row.Id);
        var first = filter.From.ToDateTime(TimeOnly.MinValue);
        var last = filter.To.ToDateTime(TimeOnly.MinValue);
        var receipts = await ReturnLots().Where(row => row.Day >= first && row.Day <= last && visibleOrders.Contains(row.Order))
            .GroupBy(row => row.Day).Select(group => new { Day = group.Key!.Value, Lots = group.Count(), Units = group.Sum(row => row.Quantity!.Value) })
            .ToArrayAsync(ct);
        var weekStarts = dispatches.ToLookup(row => WeekStart(DateOnly.FromDateTime(row.Day)));
        var weekReturns = receipts.ToLookup(row => WeekStart(DateOnly.FromDateTime(row.Day)));

        var weeks = new List<(DateOnly Monday, DateOnly From, DateOnly To)>();
        for (var monday = WeekStart(filter.From); monday <= filter.To; monday = monday.AddDays(7))
            weeks.Add((monday, monday < filter.From ? filter.From : monday, monday.AddDays(6) > filter.To ? filter.To : monday.AddDays(6)));

        var sections = new List<RentalReportSection>
        {
            new("Operação por semana", ["Início", "Fim", "Locações iniciadas", "Unidades entregues", "Recebimentos de devolução", "Unidades devolvidas"],
                weeks.Select(week => new RentalReportRow([week.From, week.To, weekStarts[week.Monday].Sum(row => row.Orders),
                    weekStarts[week.Monday].Sum(row => row.Units), weekReturns[week.Monday].Sum(row => row.Lots),
                    weekReturns[week.Monday].Sum(row => row.Units)])).ToArray())
        };
        var criterion = "Semanas de segunda a domingo, limitadas pelas datas escolhidas. A saída efetiva conta uma locação por ordem. "
            + "Os recebimentos de devolução incluem lotes parciais confirmados.";
        if (includeAmounts && access.Unit.Administrator && access.Unit.Can(Permission.Finance))
        {
            var journal = await cash.ReportAsync(filter.From, filter.To, null, null, export, ct);
            var cashByWeek = journal.Lines.ToLookup(row => WeekStart(row.Day));
            sections.Add(new("Caixa por semana", ["Início", "Fim", "Receitas líquidas (R$)", "Despesas líquidas (R$)", "Resultado (R$)"],
                weeks.Select(week =>
                {
                    var (income, expenses) = CashTotals(cashByWeek[week.Monday]);
                    return new RentalReportRow([week.From, week.To, income, expenses, income - expenses]);
                }).ToArray()));
            criterion += " O caixa usa a data de baixas, estornos e lançamentos avulsos da filial.";
        }
        return (sections.ToArray(), criterion, null, false);
    }
}
