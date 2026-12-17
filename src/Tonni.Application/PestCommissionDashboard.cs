using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record PestCommissionFilter(string? Month, string? Search, string? Person, string? Status = null);
public sealed record PestCommissionPerson(string Key, string Name);
public sealed record PestCommissionAmounts(decimal Paid, decimal Closed, decimal Open, decimal Waiting)
{
    public decimal Total => Paid + Closed + Open + Waiting;
}
public sealed record PestCommissionMonthRow(DateOnly Month, PestCommissionAmounts Amounts);
public sealed record PestCommissionPersonRow(PestCommissionPerson Person, PestCommissionAmounts Amounts, decimal Execution, decimal Daily, decimal Sales, decimal Other);
public sealed record PestCommissionEntry(Guid Id, string Code, string Person, string Category, string Description, DateOnly IssuedOn,
    decimal Amount, decimal Paid, bool Waiting, Guid? OrderId, Guid? ReceivableId, Guid? ClosingId, int Version)
{
    public decimal Balance => Amount - Paid;
}
public sealed record PestCommissionHeader(Guid Id, string Code, DateOnly Month, string Payee, string Actor, DateTimeOffset Created,
    DateTimeOffset? Reopened, string? ReopenedBy, string? ReopenReason, int Version);
public sealed record PestCommissionClosingRow(PestCommissionHeader Header, decimal Amount, decimal Paid, decimal WaitingBalance, string Status,
    int Services, decimal Execution, decimal Daily, decimal Sales, decimal Other)
{
    public decimal ReadyBalance => Header.Reopened.HasValue ? 0 : Amount - Paid - WaitingBalance;
}
public sealed record PestCommissionDashboard(DateOnly Month, IReadOnlyList<PestCommissionPerson> Choices, IReadOnlyList<PestCommissionMonthRow> Months,
    IReadOnlyList<PestCommissionPersonRow> People, IReadOnlyList<PestCommissionClosingRow> Closings, IReadOnlyList<PestCommissionEntry> Waiting,
    decimal PaidInMonth, decimal PayableAcrossMonths, decimal MonthlyCommissions, decimal MonthlyDaily);

public sealed partial class PestCommissionClosings(TonniDb db, Access access, AccessService audit, PestExpenses expenses,
    Microsoft.AspNetCore.DataProtection.IDataProtectionProvider protection)
{
    public const string Path = "/comissoes";
    public const string Title = "Fechamentos de comissões";
    public const string Prefix = "FC";
    public const string ClosedPaid = "Fechado e pago";
    public const string ClosedPending = "Fechado, a pagar";
    public const string Reopened = "Reaberto";
    public static IReadOnlyList<string> ClosingStatuses { get; } = [ClosedPending, ClosedPaid, PestExpenses.Waiting, Reopened];
    public static readonly CultureInfo Portuguese = CultureInfo.GetCultureInfo("pt-BR");
    public bool CanManage => expenses.CanManage;
    private Guid Company => access.CompanyId;
    private Guid Branch => access.BranchId;
    private string Actor => access.User.Name[..Math.Min(150, access.User.Name.Length)];
    private IQueryable<PestCommissionClosing> Closings => Local(db.PestCommissionClosings);
    public void RequireManager() => expenses.Require(true);

    public async Task<PestCommissionDashboard> DashboardAsync(PestCommissionFilter filter, bool export, CancellationToken ct)
    {
        expenses.Require();
        var month = ReadMonth(filter.Month);
        var first = new DateOnly(month.Year, 1, 1);
        var search = CompanyService.Text(filter.Search, "Busca por pessoa", 150, false);
        var person = PersonFilter(filter.Person);
        if (!string.IsNullOrEmpty(filter.Status) && !ClosingStatuses.Contains(filter.Status)) throw new InvalidData("Selecione uma situação de fechamento válida.");
        var source = CommissionRows(search);
        var year = await Entries(Period(source, first, first.AddYears(1))).ToArrayAsync(ct);
        var choice = year.GroupBy(row => Key(row.Record)).Select(group => Person(group.OrderByDescending(item => item.Record.IssuedOn)
            .ThenByDescending(item => item.Record.Number).First().Record)).OrderBy(row => row.Name, StringComparer.Create(Portuguese, true)).ToArray();
        if (person is not null && !choice.Any(row => row.Key == person)) choice = [.. choice, new(person, "Pessoa selecionada")];
        var selected = year.Where(row => person is null || Key(row.Record) == person).ToArray();
        var current = selected.Where(row => PestExpenses.CommissionInfo(row.Record).Month == month).ToArray();
        var months = selected.ToLookup(row => PestExpenses.CommissionInfo(row.Record).Month);
        var people = current.GroupBy(row => Key(row.Record)).Select(group =>
        {
            var values = group.ToArray();
            decimal Category(string category) => values.Where(row => PestExpenses.CommissionInfo(row.Record).Category == category).Sum(row => row.Record.Amount);
            return new PestCommissionPersonRow(Person(values.OrderByDescending(row => row.Record.IssuedOn).ThenByDescending(row => row.Record.Number).First().Record),
                Totals(values), Category(PestExpenses.Execution), Category(PestExpenses.Daily), Category(PestExpenses.Sale), Category(PestExpenses.Unclassified));
        }).OrderBy(row => row.Person.Name, StringComparer.Create(Portuguese, true)).ToArray();
        var inMonth = await (from pay in Local(db.PestExpensePayments).AsNoTracking()
                             join row in source on pay.ExpenseId equals row.Id
                             where pay.PaidOn >= month && pay.PaidOn < month.AddMonths(1)
                             select new { row.Payee, row.CommissionPersonId, pay.Amount }).ToArrayAsync(ct);
        var payable = await Entries(source.Where(row => row.Paid < row.Amount)).Where(row => !row.Waiting)
            .Select(row => new { row.Record.Payee, row.Record.CommissionPersonId, Balance = row.Record.Amount - row.Record.Paid }).ToArrayAsync(ct);
        var closings = Closings.AsNoTracking().Where(row => row.Month == month);
        if (search.Length > 0) closings = closings.Where(row => row.Payee.Contains(search));
        if (person is not null) closings = closings.Where(row => row.PersonKey == person);
        var records = await closings.OrderByDescending(row => row.Number).ToArrayAsync(ct);
        var closingEntries = await (from item in Local(db.PestCommissionClosingItems).AsNoTracking()
                                    join header in closings on item.ClosingId equals header.Id
                                    join expense in Entries(Local(db.PestExpenses).AsNoTracking()) on item.ExpenseId equals expense.Record.Id
                                    select new { item.ClosingId, item.Amount, item.Category, expense.Record.OrderId, expense.Record.Paid, expense.Waiting }).ToArrayAsync(ct);
        var grouped = closingEntries.ToLookup(row => row.ClosingId);
        var list = records.Select(row =>
        {
            var items = grouped[row.Id];
            var amount = items.Sum(item => item.Amount);
            var paid = row.Reopened.HasValue ? 0 : items.Sum(item => item.Paid);
            var waiting = row.Reopened.HasValue ? 0 : items.Where(item => item.Waiting).Sum(item => item.Amount - item.Paid);
            decimal Category(string category) => items.Where(item => item.Category == category).Sum(item => item.Amount);
            return new PestCommissionClosingRow(Header(row), amount, paid, waiting, Status(row, paid, amount, waiting > 0),
                items.Select(item => item.OrderId).OfType<Guid>().Distinct().Count(), Category(PestExpenses.Execution), Category(PestExpenses.Daily),
                Category(PestExpenses.Sale), Category(PestExpenses.Unclassified));
        }).Where(row => string.IsNullOrEmpty(filter.Status) || row.Status == filter.Status).ToArray();
        audit.Log(Branch, export ? "dedet.comissao_exportar" : "dedet.comissao_consultar");
        await db.SaveChangesAsync(ct);
        return new(month, choice, Enumerable.Range(0, 12).Select(first.AddMonths).Select(day => new PestCommissionMonthRow(day, Totals(months[day]))).ToArray(),
            people, list, current.Where(row => row.Waiting && row.Record.Paid < row.Record.Amount).Select(View).ToArray(),
            inMonth.Where(row => person is null || Key(row.CommissionPersonId, row.Payee) == person).Sum(row => row.Amount),
            payable.Where(row => person is null || Key(row.CommissionPersonId, row.Payee) == person).Sum(row => row.Balance),
            people.Sum(row => row.Execution + row.Sales + row.Other), people.Sum(row => row.Daily));
    }

    public static DateOnly ReadMonth(string? input)
    {
        if (string.IsNullOrEmpty(input)) return PestExpenses.MonthOf(WorkshopPayables.Today);
        if (input.Length != 7 || !DateOnly.TryParseExact(input + "-01", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None,
            out var month) || month.Year is < 2000 or > 2100) throw new InvalidData("Informe a competência no formato mês e ano.");
        return month;
    }

    private static string? PersonFilter(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        if (Guid.TryParse(value, out var id) && id != Guid.Empty) return id.ToString("D");
        if (value.StartsWith("nome:", StringComparison.Ordinal) && value.Length is > 5 and <= 155) return Key(null, value[5..]);
        throw new InvalidData("Selecione uma pessoa da carteira de comissões.");
    }

    private IQueryable<PestExpense> CommissionRows(string search = "")
    {
        var rows = Local(db.PestExpenses).AsNoTracking().Where(row => row.Kind == PestExpenses.Commission && !row.Cancelled);
        return search.Length == 0 ? rows : rows.Where(row => row.Payee.Contains(search));
    }

    private static IQueryable<PestExpense> Period(IQueryable<PestExpense> rows, DateOnly start, DateOnly before) =>
        rows.Where(row => row.CommissionMonth >= start && row.CommissionMonth < before || row.CommissionMonth == null && row.IssuedOn >= start && row.IssuedOn < before);

    private IQueryable<ExpenseEntry> Entries(IQueryable<PestExpense> expensesInPeriod) =>
        from row in expensesInPeriod
        join receivable in Local(db.WorkshopReceivables).AsNoTracking() on row.ReceivableId equals (Guid?)receivable.Id into receivables
        from receivable in receivables.DefaultIfEmpty()
        select new ExpenseEntry { Record = row, Waiting = receivable != null && (receivable.CancelledAt != null || receivable.Received < receivable.Amount) };

    private static PestCommissionAmounts Totals(IEnumerable<ExpenseEntry> rows)
    {
        decimal paid = 0, closed = 0, open = 0, waiting = 0;
        foreach (var row in rows)
        {
            paid += row.Record.Paid;
            var balance = row.Record.Amount - row.Record.Paid;
            if (row.Waiting) waiting += balance;
            else if (row.Record.CommissionClosingId.HasValue) closed += balance;
            else open += balance;
        }
        return new(paid, closed, open, waiting);
    }

    private static string Key(PestExpense row) => Key(row.CommissionPersonId, row.Payee);
    private static string Key(Guid? id, string payee) => id?.ToString("D") ?? "nome:" + payee.Trim().ToUpperInvariant();
    private static PestCommissionPerson Person(PestExpense row) => new(Key(row), row.Payee);
    private static PestCommissionHeader Header(PestCommissionClosing row) => new(row.Id, RecordCode.Format(row.Number, Prefix),
        row.Month, row.Payee, row.Actor, row.Created, row.Reopened, row.ReopenedBy, row.ReopenReason, row.Version);
    private static string Status(PestCommissionClosing row, decimal paid, decimal amount, bool waiting) => row.Reopened.HasValue ? Reopened
        : paid == amount ? ClosedPaid : waiting ? PestExpenses.Waiting : ClosedPending;
    private static PestCommissionEntry View(ExpenseEntry item)
    {
        var row = item.Record;
        return new(row.Id, RecordCode.Format(row.Number, PestExpenses.Prefix), row.Payee, PestExpenses.CommissionInfo(row).Category,
            row.Description, row.IssuedOn, row.Amount, row.Paid, item.Waiting, row.OrderId, row.ReceivableId, row.CommissionClosingId, row.Version);
    }

    private IQueryable<T> Local<T>(IQueryable<T> rows) where T : class, IBranchRecord =>
        rows.Where(row => row.CompanyId == Company && row.BranchId == Branch);

    private sealed class ExpenseEntry
    {
        public required PestExpense Record { get; init; }
        public bool Waiting { get; init; }
    }
}
