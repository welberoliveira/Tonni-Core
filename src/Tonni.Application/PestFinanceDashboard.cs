using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record PestFinanceMonth(DateOnly Month, decimal Income, decimal Expenses)
{
    public decimal Net => Income - Expenses;
    public decimal? MarginPercent => Income > 0 ? Net / Income * 100 : null;
}

public sealed record PestFinanceAge(string Band, int ReceivableParts, decimal ReceivableBalance, int ExpenseParts, decimal ExpenseBalance);
public sealed record PestFinanceDebtor(Guid ClientUnit, string Client, int Installments, decimal Balance, DateOnly OldestDue);
public sealed record PestFinanceRisk(Guid Order, string Contract, string Client, int Installments, decimal Balance, DateOnly OldestDue);
public sealed record PestFinanceExpenseGroup(string Name, decimal Amount);
public sealed record PestFinancePosition(decimal Receivables, decimal Payables, decimal Overdue, decimal ForecastNet);
public sealed record PestFinanceDashboard(DateOnly PositionDate, string Basis, PestFinanceMonth Selected,
    IReadOnlyList<PestFinanceMonth> History, IReadOnlyList<PestFinanceAge> Aging, IReadOnlyList<PestFinanceDebtor> Debtors,
    int RecurringContracts, decimal RecurringIncome, int ContractsAtRisk, decimal RecurringOverdue,
    IReadOnlyList<PestFinanceRisk> AtRisk, IReadOnlyList<PestFinanceExpenseGroup> ExpensesByKind,
    PestFinancePosition Position, decimal? AverageIncome, PestFinanceHealth Health, PestFinanceRecurringLoss RecurringLoss);

public sealed partial class PestReports
{
    public const string FinanceDashboardPath = "/financeiro/painel";
    public const string FinanceDashboardTitle = "Painel financeiro";
    public const string FinanceCash = "caixa";
    public const string FinanceAccrual = "competencia";

    public static bool CanReadFinanceDashboard(AllowedUnit unit) => unit.Can(Permission.Reports) && unit.Can(Permission.Finance);

    public async Task<PestFinanceDashboard> ReadFinanceDashboardAsync(string? month, string? basis, CancellationToken ct)
    {
        Require();
        access.Require(Permission.Finance);
        var today = WorkshopPayables.Today;
        var selected = FinanceReferenceMonth(month, today);
        var regime = string.IsNullOrEmpty(basis) ? FinanceCash : basis;
        if (regime is not (FinanceCash or FinanceAccrual)) throw new InvalidData("Selecione o regime de caixa ou competência.");

        var first = selected.AddMonths(-12);
        var end = selected.AddMonths(1);
        var titles = FinanceTitles();
        var expenses = FinanceExpenses();

        var activeTitles = titles.Where(row => row.Title.CancelledAt == null);
        var activeExpenses = expenses.Where(row => !row.Cancelled);
        var cashIncome = from entry in Local(db.WorkshopReceiptPayments)
                         join title in titles on entry.ReceivableId equals title.Title.Id
                         select new FinanceMovement { Day = entry.ReceivedOn, Amount = entry.Amount };
        var cashExpenses = from entry in Local(db.PestExpensePayments)
                           join expense in expenses on entry.ExpenseId equals expense.Id
                           select new FinanceMovement { Day = entry.PaidOn, Amount = entry.Amount, Kind = expense.Kind };
        var incomes = regime == FinanceCash ? cashIncome
            : activeTitles.Select(row => new FinanceMovement { Day = row.Competence, Amount = row.Title.Amount });
        var outgoings = regime == FinanceCash ? cashExpenses
            : activeExpenses.Select(row => new FinanceMovement { Day = row.IssuedOn, Amount = row.Amount, Kind = row.Kind });

        var history = await FinanceHistoryAsync(incomes, outgoings, first, end, ct);
        var expenseGroups = await outgoings.Where(row => row.Day >= selected && row.Day < end)
            .GroupBy(row => row.Kind).Select(rows => new { Name = rows.Key, Amount = rows.Sum(row => row.Amount) })
            .OrderByDescending(row => row.Amount).ThenBy(row => row.Name)
            .Select(row => new PestFinanceExpenseGroup(row.Name, row.Amount)).ToArrayAsync(ct);
        var average = await incomes.Where(row => row.Day >= selected && row.Day < end && row.Amount > 0)
            .AverageAsync(row => (decimal?)row.Amount, ct);

        var openReceivables = from part in Local(db.WorkshopReceivableParts)
                              join title in activeTitles on part.ReceivableId equals title.Title.Id
                              where part.Received < part.Amount
                              select new
                              {
                                  part.DueOn,
                                  Balance = part.Amount - part.Received,
                                  title.Title.ClientUnitId,
                                  title.Title.ClientName,
                                  title.Order,
                                  title.Period,
                                  title.Contract
                              };
        var openExpenses = from part in Local(db.PestExpenseParts)
                           join expense in activeExpenses on part.ExpenseId equals expense.Id
                           where part.Paid < part.Amount
                           select new FinancePart { DueOn = part.DueOn, Balance = part.Amount - part.Paid };
        var receivableBands = await FinanceAgingAsync(openReceivables.Select(row => new FinancePart { DueOn = row.DueOn, Balance = row.Balance }), today, ct);
        var expenseBands = await FinanceAgingAsync(openExpenses, today, ct);
        string[] bands = ["A vencer", "1 a 30 dias", "31 a 60 dias", "61 a 90 dias", "Mais de 90 dias"];
        var aging = bands.Select((label, index) => new PestFinanceAge(label, receivableBands.GetValueOrDefault(index).Count,
            receivableBands.GetValueOrDefault(index).Balance, expenseBands.GetValueOrDefault(index).Count,
            expenseBands.GetValueOrDefault(index).Balance)).ToArray();
        var forecastEnd = today.AddDays(30);
        var expectedIncome = await openReceivables.Where(row => row.DueOn >= today && row.DueOn < forecastEnd).SumAsync(row => row.Balance, ct);
        var expectedExpenses = await openExpenses.Where(row => row.DueOn >= today && row.DueOn < forecastEnd).SumAsync(row => row.Balance, ct);
        var position = new PestFinancePosition(aging.Sum(item => item.ReceivableBalance), aging.Sum(item => item.ExpenseBalance),
            aging.Skip(1).Sum(item => item.ReceivableBalance), expectedIncome - expectedExpenses);

        var overdue = openReceivables.Where(row => row.DueOn < today);
        var debtors = await overdue.GroupBy(row => row.ClientUnitId)
            .Select(rows => new { ClientUnit = rows.Key, Client = rows.Max(row => row.ClientName)!, Installments = rows.Count(),
                Balance = rows.Sum(row => row.Balance), OldestDue = rows.Min(row => row.DueOn) })
            .OrderByDescending(row => row.Balance).ThenBy(row => row.ClientUnit).Take(10)
            .Select(row => new PestFinanceDebtor(row.ClientUnit, row.Client, row.Installments, row.Balance, row.OldestDue)).ToArrayAsync(ct);
        var recurring = activeTitles.Where(row => row.Period == selected && row.Order.HasValue);
        var recurringIncome = await recurring.SumAsync(row => row.Title.Amount, ct);
        var recurringContracts = await recurring.Select(row => row.Order).Distinct().CountAsync(ct);
        var endedContracts = PestRecurringContracts.InBranch(db, access.CompanyId, access.BranchId).Where(row => row.Through <= today);
        var risks = overdue.Where(row => row.Period.HasValue && row.Order.HasValue
            && !endedContracts.Any(contract => contract.OrderId == row.Order));
        var atRisk = await risks.GroupBy(row => row.Order!.Value)
            .Select(rows => new { Order = rows.Key, Contract = rows.Max(row => row.Contract)!, Client = rows.Max(row => row.ClientName)!,
                Installments = rows.Count(), Balance = rows.Sum(row => row.Balance), OldestDue = rows.Min(row => row.DueOn) })
            .OrderByDescending(row => row.Balance).ThenBy(row => row.Order).Take(10)
            .Select(row => new PestFinanceRisk(row.Order, row.Contract, row.Client, row.Installments, row.Balance, row.OldestDue)).ToArrayAsync(ct);
        var riskCount = await risks.Select(row => row.Order).Distinct().CountAsync(ct);
        var recurringOverdue = await risks.SumAsync(row => row.Balance, ct);

        var health = await FinanceHealthAsync(selected, today, position, cashIncome, cashExpenses, regime == FinanceCash ? history : null, ct);
        var recurringLoss = await FinanceRecurringLossAsync(selected, today, ct);
        audit.Log(Guid.Empty, "dedet.painel_financeiro_consultar", detail: regime == FinanceCash ? "Caixa" : "Competência");
        await db.SaveChangesAsync(ct);
        return new(today, regime, history[^1], history, aging, debtors, recurringContracts, recurringIncome,
            riskCount, recurringOverdue, atRisk, expenseGroups, position, average, health, recurringLoss);
    }

    private static DateOnly FinanceReferenceMonth(string? month, DateOnly today)
    {
        if (string.IsNullOrEmpty(month)) return PestBilling.Month(today);
        if (DateOnly.TryParseExact(month + "-01", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var selected)
            && selected.Year is >= 2000 and <= 2100) return selected;
        throw new InvalidData("Informe um mês de referência válido.");
    }

    private IQueryable<FinanceTitle> FinanceTitles()
    {
        var titles = from title in Local(db.WorkshopReceivables)
                     join origin in Local(db.PestReceivableOrigins) on title.Id equals origin.ReceivableId into sources
                     from source in sources.DefaultIfEmpty()
                     select new FinanceTitle
                     {
                         Title = title,
                         Order = source == null ? title.OrderId : (Guid?)source.OrderId,
                         Visit = source == null ? null : source.VisitId,
                         Period = source == null ? null : source.Period,
                         Contract = source == null ? "" : source.Contract,
                         Competence = source == null ? title.IssuedOn : source.Period ?? source.ServedOn
                     };
        return access.Unit.Administrator ? titles : titles.Where(row => VisibleOrders.Any(order => order.Id == row.Order));
    }

    private IQueryable<PestExpense> FinanceExpenses()
    {
        var expenses = Local(db.PestExpenses);
        return access.Unit.Administrator ? expenses : expenses.Where(row => VisibleOrders.Any(order => order.Id == row.OrderId));
    }

    private sealed class FinanceTitle
    {
        public required WorkshopReceivable Title { get; init; }
        public Guid? Order { get; init; }
        public Guid? Visit { get; init; }
        public DateOnly? Period { get; init; }
        public string Contract { get; init; } = "";
        public DateOnly Competence { get; init; }
    }

    private sealed class FinanceMovement
    {
        public DateOnly Day { get; init; }
        public decimal Amount { get; init; }
        public string Kind { get; init; } = "";
    }

    private sealed class FinancePart
    {
        public DateOnly DueOn { get; init; }
        public decimal Balance { get; init; }
    }

    private static async Task<PestFinanceMonth[]> FinanceHistoryAsync(IQueryable<FinanceMovement> income,
        IQueryable<FinanceMovement> expenses, DateOnly first, DateOnly end, CancellationToken ct)
    {
        var monthlyIncome = await FinanceMonthsAsync(income, first, end, ct);
        var monthlyExpenses = await FinanceMonthsAsync(expenses, first, end, ct);
        var length = (end.Year - first.Year) * 12 + end.Month - first.Month;
        return Enumerable.Range(0, length).Select(offset => first.AddMonths(offset))
            .Select(day => new PestFinanceMonth(day, monthlyIncome.GetValueOrDefault((day.Year, day.Month)),
                monthlyExpenses.GetValueOrDefault((day.Year, day.Month)))).ToArray();
    }

    private static async Task<Dictionary<(int Year, int Month), decimal>> FinanceMonthsAsync(
        IQueryable<FinanceMovement> rows, DateOnly first, DateOnly end, CancellationToken ct) =>
        await rows.Where(row => row.Day >= first && row.Day < end).GroupBy(row => new { row.Day.Year, row.Day.Month })
            .Select(batch => new { batch.Key.Year, batch.Key.Month, Amount = batch.Sum(row => row.Amount) })
            .ToDictionaryAsync(row => (row.Year, row.Month), row => row.Amount, ct);

    private static async Task<Dictionary<int, (int Count, decimal Balance)>> FinanceAgingAsync(
        IQueryable<FinancePart> rows, DateOnly today, CancellationToken ct)
    {
        var recent = today.AddDays(-30);
        var middle = today.AddDays(-60);
        var old = today.AddDays(-90);
        return await rows.GroupBy(row => row.DueOn >= today ? 0 : row.DueOn >= recent ? 1 : row.DueOn >= middle ? 2 : row.DueOn >= old ? 3 : 4)
            .Select(batch => new { Index = batch.Key, Count = batch.Count(), Balance = batch.Sum(row => row.Balance) })
            .ToDictionaryAsync(row => row.Index, row => (row.Count, row.Balance), ct);
    }
}
