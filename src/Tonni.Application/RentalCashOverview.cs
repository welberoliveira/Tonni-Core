using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record RentalCashForecast(string Window, decimal Receivables, decimal Payables);
public sealed record RentalDayActivity(int Rentals, decimal Agreed, int CompleteReturns, int PartialReturns, int Cancellations);
public sealed record RentalCashOverview(decimal Revenue, decimal Expenses, RentalDayActivity? Day,
    IReadOnlyList<RentalCashForecast> Forecast)
{
    public decimal Result => Revenue - Expenses;
}

internal sealed record RentalAccrual(DateOnly Day, string Group, bool Expense, decimal Amount, string DreLine, bool Manual = false);
internal sealed record RentalForecastDay(DateOnly DueOn, decimal Receivables, decimal Payables);

public sealed partial class WorkshopCash
{
    public const string RentalIncome = "Receita avulsa";
    public const string RentalExpense = "Despesa operacional";
    public static IReadOnlyList<string> RentalEntryCategories { get; } =
        [RentalIncome, RentalExpense, "Manutenção do acervo", "Frete", "Taxas", "Outras despesas"];
    public static IReadOnlyList<string> RentalCategories { get; } = [Receipt, "Conta a pagar", "Compra", .. RentalEntryCategories];
    private const string OrderRevenue = "Cobranças de ordens";
    private const string OtherRevenue = "Cobranças avulsas";
    private const string UnbilledOrders = "Ordens encerradas sem cobrança";
    private const string PurchasingCosts = "Compras com conta a pagar";
    private const string OtherPayables = "Demais contas a pagar";
    internal static IReadOnlyList<string> ReservedRentalCategoryNames { get; } =
        [.. RentalCategories, OrderRevenue, OtherRevenue, UnbilledOrders, PurchasingCosts, OtherPayables];

    private static string DefaultRentalCategory(string kind) => kind == EntryIn ? RentalIncome : RentalExpense;

    private string? EntryCategory(WorkshopCashInput input)
    {
        if (!IsRental)
        {
            if (input.FinancialCategoryId.HasValue) throw new InvalidData("Categorias financeiras estão disponíveis no caixa de Locação.");
            return null;
        }
        if (input.Kind == EntryIn && input.SupplierId.HasValue)
            throw new InvalidData("Use um fornecedor para uma despesa. Para crédito de cliente, registre uma baixa na cobrança.");
        if (input.FinancialCategoryId.HasValue)
        {
            if (!string.IsNullOrWhiteSpace(input.Category)) throw new InvalidData("Selecione uma única categoria financeira.");
            return null;
        }
        var selected = string.IsNullOrWhiteSpace(input.Category) ? DefaultRentalCategory(input.Kind!) : input.Category;
        if (!RentalEntryCategories.Contains(selected) || (input.Kind == EntryIn) != (selected == RentalIncome))
            throw new InvalidData("Escolha uma categoria compatível com a entrada ou a saída.");
        return selected;
    }

    private async Task<string?> ManagedEntryCategoryAsync(WorkshopCashInput input, Guid? previous, string? snapshot, CancellationToken ct)
    {
        if (input.FinancialCategoryId is not Guid selected) return null;
        var category = await RentalFinancialCategories.Within(db, Company, Branch).AsNoTracking().SingleOrDefaultAsync(row => row.Id == selected, ct)
            ?? throw new InvalidData("Selecione uma categoria financeira da filial.");
        if (category.Kind != (input.Kind == EntryIn ? RentalFinancialCategories.Income : RentalFinancialCategories.Expense))
            throw new InvalidData("Escolha uma categoria compatível com a entrada ou a saída.");
        if (selected != previous && !category.Active) throw new InvalidData("A categoria está arquivada. Selecione uma categoria ativa.");
        return selected == previous ? snapshot ?? category.Name : category.Name;
    }

    internal async Task<(Guid? Id, string? Name)> ReadCategoryFilterAsync(string? category, CancellationToken ct)
    {
        if (string.IsNullOrEmpty(category)) return default;
        if (IsRental)
        {
            if (RentalCategories.Contains(category)) return (null, category);
            if (Guid.TryParseExact(category, "D", out var id))
            {
                var name = await RentalFinancialCategories.Within(db, Company, Branch).Where(row => row.Id == id)
                    .Select(row => row.Name).SingleOrDefaultAsync(ct);
                if (name is not null) return (id, name);
            }
        }
        throw new InvalidData("Escolha uma categoria financeira da lista.");
    }

    private static IQueryable<WorkshopCashEntry> CategoryEntries(IQueryable<WorkshopCashEntry> entries,
        string category, Guid? categoryId) => categoryId.HasValue ? entries.Where(row => row.FinancialCategoryId == categoryId)
        : entries.Where(row => row.FinancialCategoryId == null && (row.Category ?? (row.Kind == EntryIn ? RentalIncome : RentalExpense)) == category);

    private async Task<string?> CashSupplierAsync(Guid? id, Guid? existing, CancellationToken ct)
    {
        if (id is null) return null;
        return await Local(db.WorkshopSuppliers).AsNoTracking().Where(row => row.Id == id && (row.Active || row.Id == existing))
            .Select(row => row.Name).SingleOrDefaultAsync(ct) ?? throw new InvalidData("Escolha um fornecedor ativo da filial.");
    }

    public async Task<RentalCashOverview> RentalOverviewAsync(DateOnly from, DateOnly to, CancellationToken ct)
    {
        var accrual = await RentalAccrualsAsync(from, to, ct);
        var start = RentalDateStart(from);
        var activity = from == to ? await DayActivityAsync(start, start.AddDays(1), ct) : null;
        var forecast = await ForecastAsync(ct);
        await AuditAsync(Guid.Empty, "locacao.financeiro_resultado_consultar", ct);
        return new(accrual.Where(row => !row.Expense).Sum(row => row.Amount),
            accrual.Where(row => row.Expense).Sum(row => row.Amount), activity, forecast);
    }

    internal static void ValidateRentalPeriod(DateOnly from, DateOnly to)
    {
        if (from.Year < 1000 || to.Year > 9998 || to < from || to.DayNumber - from.DayNumber > 365)
            throw new InvalidData("Informe um período de até 366 dias.");
    }

    private static DateTimeOffset RentalDateStart(DateOnly day) =>
        new DateTimeOffset(day.ToDateTime(TimeOnly.MinValue), TimeSpan.FromHours(-3)).ToUniversalTime();

    internal async Task<IReadOnlyList<RentalAccrual>> RentalAccrualsAsync(DateOnly from, DateOnly to, CancellationToken ct, bool splitInvestments = false)
    {
        Require();
        if (!IsRental) throw new MissingRecord();
        ValidateRentalPeriod(from, to);
        var start = RentalDateStart(from);
        var end = RentalDateStart(to.AddDays(1));
        var receipts = Local(db.WorkshopReceivables).AsNoTracking();
        var billed = await receipts.Where(row => row.CancelledAt == null && row.IssuedOn >= from && row.IssuedOn <= to)
            .GroupBy(row => new { row.IssuedOn, Linked = row.OrderId != null })
            .Select(group => new { group.Key.IssuedOn, group.Key.Linked, Amount = group.Sum(row => row.Amount) }).ToArrayAsync(ct);
        var previous = await Local(db.Orders).AsNoTracking().Where(row => row.Closed >= start && row.Closed < end
            && !receipts.Any(title => title.OrderId == row.Id))
            .Select(row => new { Day = row.Closed!.Value, row.Amount }).ToArrayAsync(ct);
        var manual = await Local(db.WorkshopCashEntries).AsNoTracking()
            .Where(row => row.CancelledAt == null && row.Day >= from && row.Day <= to && (row.Kind == EntryIn || row.Kind == EntryOut))
            .GroupBy(row => new { row.Day, row.Kind, Category = row.ManagedCategory == null ? row.Category : row.ManagedCategory.Name,
                Managed = row.FinancialCategoryId != null, DreLine = row.ManagedCategory == null ? null : row.ManagedCategory.DreLine })
            .Select(group => new { group.Key.Day, group.Key.Kind, group.Key.Category, group.Key.Managed, group.Key.DreLine,
                Amount = group.Sum(row => row.Amount) }).ToArrayAsync(ct);
        var payables = Local(db.WorkshopPayables).AsNoTracking()
            .Where(row => row.CancelledAt == null && row.IssuedOn >= from && row.IssuedOn <= to);
        var costs = await payables.Where(row => !splitInvestments || row.PurchaseId == null)
            .GroupBy(row => new { row.IssuedOn, Purchase = row.PurchaseId != null, row.DreLine })
            .Select(group => new { group.Key.IssuedOn, group.Key.Purchase, group.Key.DreLine, Amount = group.Sum(row => row.Total) }).ToArrayAsync(ct);
        var purchaseAccruals = new List<RentalAccrual>();
        if (splitInvestments)
        {
            var items = Local(db.RentalPurchaseLines).AsNoTracking().Where(row => row.AddToAcervo && row.Received > 0);
            var purchases = await payables.Where(row => row.PurchaseId != null).Select(title => new
            {
                title.IssuedOn, title.Total, title.DreLine,
                Investment = items.Where(item => item.PurchaseId == title.PurchaseId).Sum(item => (decimal?)(item.Received * item.UnitPrice))
            }).ToArrayAsync(ct);
            foreach (var purchase in purchases)
            {
                var investment = Math.Clamp(purchase.Investment.GetValueOrDefault(), 0, purchase.Total);
                if (investment > 0)
                    purchaseAccruals.Add(new(purchase.IssuedOn, PurchasingCosts, true, investment, RentalDreLines.Investment));
                if (purchase.Total > investment)
                    purchaseAccruals.Add(new(purchase.IssuedOn, "Demais valores de compras", true, purchase.Total - investment,
                        purchase.DreLine ?? RentalDreLines.Unclassified));
            }
        }
        return billed.Select(row => new RentalAccrual(row.IssuedOn, row.Linked ? OrderRevenue : OtherRevenue, false, row.Amount, RentalDreLines.OperatingRevenue))
            .Concat(previous.GroupBy(row => DateOnly.FromDateTime(row.Day.ToOffset(TimeSpan.FromHours(-3)).DateTime))
                .Select(group => new RentalAccrual(group.Key, UnbilledOrders, false, group.Sum(row => row.Amount), RentalDreLines.OperatingRevenue)))
            .Concat(manual.Select(row => new RentalAccrual(row.Day, string.IsNullOrEmpty(row.Category) ? DefaultRentalCategory(row.Kind) : row.Category,
                row.Kind == EntryOut, row.Amount, row.DreLine ?? RentalDreLines.ForManualEntry(row.Kind, row.Category, row.Managed), Manual: true)))
            .Concat(costs.Select(row => new RentalAccrual(row.IssuedOn, row.Purchase ? PurchasingCosts : OtherPayables, true, row.Amount,
                row.DreLine ?? RentalDreLines.Unclassified)))
            .Concat(purchaseAccruals)
            .ToArray();
    }

    internal Task<Dictionary<DateOnly, decimal>> RentalSettlementsAsync(DateOnly from, DateOnly to, CancellationToken ct)
    {
        Require();
        if (!IsRental) throw new MissingRecord();
        return Local(db.WorkshopReceiptPayments).AsNoTracking().Where(row => row.ReceivedOn >= from && row.ReceivedOn <= to)
            .GroupBy(row => row.ReceivedOn).Select(group => new { Day = group.Key, Amount = group.Sum(row => row.Amount) })
            .ToDictionaryAsync(row => row.Day, row => row.Amount, ct);
    }

    private async Task<RentalDayActivity> DayActivityAsync(DateTimeOffset start, DateTimeOffset end, CancellationToken ct)
    {
        var bookings = Local(db.RentalBookings).AsNoTracking();
        var booked = bookings.Where(row => row.Confirmed >= start && row.Confirmed < end);
        var count = await booked.CountAsync(ct);
        var agreed = await booked.SumAsync(row => row.AgreedAmount, ct) ?? 0;
        var returns = await Local(db.WorkEvents).AsNoTracking().Where(row => row.Stage == WorkService.RentalReturnStage && !row.Held
            && row.Created >= start && row.Created < end).Select(row => row.Values).ToListAsync(ct);
        var partial = returns.Count(row => WorkService.Parse(row).GetValueOrDefault("tipo_devolucao") == "Parcial");
        var cancelled = await bookings.CountAsync(row => row.Cancelled >= start && row.Cancelled < end, ct);
        return new(count, agreed, returns.Count - partial, partial, cancelled);
    }

    private async Task<RentalCashForecast[]> ForecastAsync(CancellationToken ct)
    {
        var today = WorkshopPayables.Today;
        var days30 = today.AddDays(30);
        var days60 = today.AddDays(60);
        var items = await RentalForecastDaysAsync(today.AddDays(90), ct);
        var bands = items.ToLookup(row => row.DueOn < today ? 0 : row.DueOn <= days30 ? 1 : row.DueOn <= days60 ? 2 : 3);
        string[] windows = ["Vencidas", "Hoje até 30 dias", "31 a 60 dias", "61 a 90 dias"];
        return windows.Select((label, index) => new RentalCashForecast(label, bands[index].Sum(row => row.Receivables),
            bands[index].Sum(row => row.Payables))).ToArray();
    }

    internal async Task<RentalForecastDay[]> RentalForecastDaysAsync(DateOnly through, CancellationToken ct)
    {
        Require();
        if (!IsRental) throw new MissingRecord();
        var receivables = await (from part in Local(db.WorkshopReceivableParts).AsNoTracking()
            join title in Local(db.WorkshopReceivables).AsNoTracking() on part.ReceivableId equals title.Id
            where title.CancelledAt == null && part.Amount > part.Received && part.DueOn <= through
            group part by part.DueOn into day
            select new RentalForecastDay(day.Key, day.Sum(row => row.Amount - row.Received), 0m)).ToArrayAsync(ct);
        var payables = await (from part in Local(db.WorkshopPayableParts).AsNoTracking()
            join title in Local(db.WorkshopPayables).AsNoTracking() on part.PayableId equals title.Id
            where title.CancelledAt == null && part.Amount > part.Paid && part.DueOn <= through
            group part by part.DueOn into day
            select new RentalForecastDay(day.Key, 0m, day.Sum(row => row.Amount - row.Paid))).ToArrayAsync(ct);
        return [.. receivables, .. payables];
    }
}
