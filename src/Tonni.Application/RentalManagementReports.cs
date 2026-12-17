using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record RentalReportTab(string Key, string Label);
public sealed record RentalReportFilter(string View, DateOnly From, DateOnly To, Guid? Equipment, string? Status, RentalReportSelection? Selection = null);
public sealed record RentalReportRow(IReadOnlyList<object?> Cells, string? Path = null);
public sealed record RentalReportSection(string Title, IReadOnlyList<string> Columns, IReadOnlyList<RentalReportRow> Rows);
public sealed record RentalManagementReport(RentalReportFilter Filter, string Title, string Company, string Branch, string Criterion,
    string? Equipment, IReadOnlyList<RentalReportSection> Sections, int Page, bool More);

public sealed partial class RentalManagementReports(TonniDb db, Access access, AccessService audit, Product product, WorkshopCash cash,
    WorkshopReceivables receivables, RentalBookings bookings)
{
    public const string Path = "/relatorios/locacao";
    public const string Title = "Relatórios de locação";
    public const string Revenue = "receita";
    public const string Dre = "dre";
    public const string Delinquency = "inadimplencia";
    public const string Booked = "locacoes";
    public const string Equipment = "equipamento";
    private const int PageSize = 30;
    private const int ExportLimit = 1500;
    private static readonly CultureInfo Culture = CultureInfo.GetCultureInfo("pt-BR");
    private static readonly RentalReportTab[] Views = [new(Revenue, "Receita"), new(Dre, "DRE gerencial"), new(Delinquency, "Inadimplência"),
        new(Booked, "Locações por período"), new(Equipment, "Histórico do equipamento"),
        new(Indicators, "Indicadores da filial"), new(CashJournal, "Extrato financeiro"), new(Receivables, "Parcelas e recebimentos"),
        new(Payables, "Contas a pagar"), new(Started, "Locações iniciadas"), new(Popular, "Produtos mais locados"),
        new(Occupancy, "Ocupação da frota"), new(Duration, "Tempo médio de locação"), new(LateReturns, "Atrasos de devolução"),
        new(Consolidated, "Consolidado financeiro"), new(DetailedRevenue, "Receitas detalhadas"), new(DetailedExpenses, "Despesas detalhadas"),
        new(CashForecast, "Fluxo de caixa projetado"), new(MonthlyClose, "Fechamento mensal"),
        new(ActiveCustomers, "Clientes mais ativos"), new(CustomerRevenue, "Receita por cliente"),
        new(InactiveCustomers, "Clientes inativos"), new(CustomerAbc, "Curva ABC de clientes"),
        new(RevenueByProduct, "Receita por produto"), new(RevenueByCategory, "Receita por categoria de produto"),
        new(WeeklyReport, "Relatório semanal gerencial")];

    private IQueryable<T> Local<T>(DbSet<T> set) where T : class, IBranchRecord =>
        set.AsNoTracking().Where(row => row.CompanyId == access.CompanyId && row.BranchId == access.BranchId);

    public static bool CanRead(AllowedUnit unit) => unit.Can(Permission.Reports);

    public static string? RequiredPermission(string view) => view switch
    {
        Revenue or Dre or Delinquency or CashJournal or Receivables or Payables or Consolidated or DetailedRevenue or DetailedExpenses
            or CashForecast or MonthlyClose or CustomerRevenue or CustomerAbc or RevenueByProduct or RevenueByCategory => Permission.Finance,
        Booked or Equipment or Started or Popular or Occupancy or Duration or LateReturns or ActiveCustomers or InactiveCustomers or WeeklyReport
            => Permission.Operations,
        _ => null
    };

    public static bool CanReadView(AllowedUnit unit, string view) => CanRead(unit)
        && (view is not (Occupancy or InactiveCustomers) || unit.Administrator)
        && Views.Any(tab => tab.Key == view) && (RequiredPermission(view) is not { } permission || unit.Can(permission));

    public static bool UsesPeriod(string view) => view is not (Occupancy or CashForecast);

    public static bool HasOptionalAmounts(string view) => view is Booked or Indicators or Popular or WeeklyReport;

    public static string Category(string view) => IsCustomerReport(view) ? "Clientes" : view switch
    {
        WeeklyReport => "Gerencial",
        _ => RequiredPermission(view) switch
        {
            Permission.Finance => "Financeiro",
            Permission.Operations => "Locação e operação",
            _ => "Gerencial"
        }
    };

    public static string Label(string key) => Views.Single(item => item.Key == key).Label;

    public IReadOnlyList<RentalReportTab> Tabs()
    {
        if (product.Slug != "locacao") throw new MissingRecord();
        if (!CanRead(access.Unit)) throw new AccessDenied();
        return Views.Where(tab => CanReadView(access.Unit, tab.Key)).ToArray();
    }

    public async Task<IReadOnlyList<RentalOption>> EquipmentAsync(CancellationToken ct)
    {
        Tabs();
        access.Require(Permission.Operations);
        return await Local(db.Catalog).OrderBy(row => row.Name).ThenBy(row => row.Code)
            .Select(row => new RentalOption(row.Id, row.Code + " · " + row.Name + (row.Active ? "" : " (arquivado)"))).ToArrayAsync(ct);
    }

    public async Task<RentalManagementReport> ReadAsync(string? view, DateOnly? from, DateOnly? to, Guid? equipment, string? status,
        int? page, bool export, CancellationToken ct, bool includeAmounts = true, RentalReportSelection? selection = null)
    {
        var tabs = Tabs();
        view = string.IsNullOrEmpty(view) ? tabs[0].Key : view;
        var selected = Views.FirstOrDefault(tab => tab.Key == view) ?? throw new InvalidData("Selecione um relatório disponível.");
        if (!tabs.Contains(selected)) throw new AccessDenied();
        var extra = await PrepareSelectionAsync(view, selection, ct);
        if (!UsesPeriod(view))
        {
            from = RentalAvailability.Today;
            to = from.Value.AddDays(extra?.ForecastDays ?? 0);
        }
        if (view == WeeklyReport)
        {
            var monday = WeekStart(RentalAvailability.Today);
            from ??= to.HasValue ? WeekStart(to.Value) : monday.AddDays(-7);
            to ??= WeekStart(from.Value).AddDays(6);
        }
        var anchor = from ?? to ?? RentalAvailability.Today;
        from ??= new DateOnly(anchor.Year, anchor.Month, 1);
        to ??= new DateOnly(anchor.Year, anchor.Month, DateTime.DaysInMonth(anchor.Year, anchor.Month));
        WorkshopCash.ValidateRentalPeriod(from.Value, to.Value);
        var filter = new RentalReportFilter(view, from.Value, to.Value, view == Equipment ? equipment : null, view == Booked ? status : null, extra);
        var number = export ? 1 : Math.Clamp(page ?? 1, 1, 10000);
        var offset = (number - 1) * PageSize;
        var limit = export ? ExportLimit : PageSize;
        var (sections, criterion, asset, more) = view switch
        {
            Revenue => await FinancialAsync(filter, ct),
            Dre => await DreAsync(filter, ct),
            Delinquency => await DelinquencyAsync(filter, ct),
            Booked => await BookingAsync(filter, offset, limit, includeAmounts, ct),
            Equipment => await EquipmentHistoryAsync(filter, offset, limit, ct),
            Indicators => await BranchIndicatorsAsync(filter, export, includeAmounts, ct),
            CashJournal => await CashJournalAsync(filter, offset, limit, export, ct),
            Receivables => await ReceivablesAsync(filter, number, limit, export, ct),
            Payables => await PayablesAsync(filter, number, limit, export, ct),
            Started => await StartsAsync(filter, offset, limit, ct),
            Popular => await PopularAsync(filter, offset, limit, includeAmounts, ct),
            Occupancy => await OccupancyAsync(filter.To, offset, limit, ct),
            Duration => await DurationAsync(filter, offset, limit, ct),
            LateReturns => await LateReturnsAsync(filter, offset, limit, ct),
            Consolidated => await ConsolidatedAsync(filter, export, ct),
            DetailedRevenue => await DetailedRevenueAsync(filter, offset, limit, export, ct),
            DetailedExpenses => await DetailedExpensesAsync(filter, number, offset, limit, export, ct),
            CashForecast => await CashForecastAsync(filter, ct),
            MonthlyClose => await MonthlyCloseAsync(filter, offset, limit, ct),
            ActiveCustomers => await ActiveCustomersAsync(filter, offset, limit, ct),
            CustomerRevenue => await CustomerRevenueAsync(filter, offset, limit, ct),
            InactiveCustomers => await InactiveCustomersAsync(filter, offset, limit, ct),
            CustomerAbc => await CustomerAbcAsync(filter, offset, limit, ct),
            RevenueByProduct or RevenueByCategory => await ProductRevenueAsync(filter, offset, limit, ct),
            WeeklyReport => await WeeklyAsync(filter, export, includeAmounts, ct),
            _ => throw new InvalidData("Selecione um relatório disponível.")
        };
        if (export && more) throw new InvalidData("Reduza o período para exportar até 1.500 registros por tabela.");
        if (extra is not null)
        {
            if (extra.Search is not null) criterion += $" Busca: {extra.Search}.";
            if (extra.Movement is not null) criterion += $" Movimento: {extra.Movement}.";
            if (extra.TitleStatus is not null) criterion += $" Situação: {extra.TitleStatus}.";
            if (extra.CustomerClass is not null) criterion += $" Classe exibida: {extra.CustomerClass}.";
        }
        audit.Log(filter.Equipment ?? Guid.Empty, "locacao.relatorio_" + (export ? "exportar." : "consultar.") + view);
        await db.SaveChangesAsync(ct);
        return new(filter, selected.Label, access.Unit.Company, access.Unit.Branch, criterion, asset, sections, number, more);
    }

    private async Task<(RentalReportSection[], string, string?, bool)> FinancialAsync(RentalReportFilter filter, CancellationToken ct)
    {
        var lines = await cash.RentalAccrualsAsync(filter.From, filter.To, ct);
        var revenue = lines.Where(row => !row.Expense).ToArray();
        const string basis = "Competência pela emissão dos títulos, encerramento de ordens sem cobrança e data de lançamentos avulsos da filial.";
        string[] columns = ["Grupo", "Valor (R$)"];
        var receipts = await cash.RentalSettlementsAsync(filter.From, filter.To, ct);
        var months = new List<RentalReportRow>();
        for (var month = new DateOnly(filter.From.Year, filter.From.Month, 1); month <= filter.To; month = month.AddMonths(1))
        {
            var period = month.Year * 100 + month.Month;
            var monthly = revenue.Where(row => row.Day.Year * 100 + row.Day.Month == period).ToArray();
            months.Add(new([month.ToString("MMMM/yyyy", Culture), monthly.Where(row => !row.Manual).Sum(row => row.Amount),
                monthly.Where(row => row.Manual).Sum(row => row.Amount), monthly.Sum(row => row.Amount),
                receipts.Where(row => row.Key.Year * 100 + row.Key.Month == period).Sum(row => row.Value)]));
        }
        months.Add(new(["Total", revenue.Where(row => !row.Manual).Sum(row => row.Amount),
            revenue.Where(row => row.Manual).Sum(row => row.Amount), revenue.Sum(row => row.Amount), receipts.Values.Sum()]));
        return ([
            new("Receita mensal", ["Mês", "Cobranças e ordens (R$)", "Receitas avulsas (R$)", "Receita por competência (R$)", "Baixas líquidas (R$)"], months),
            new("Composição da receita", columns, AccrualGroups(revenue, "Total de receitas"))
        ], basis + " As baixas líquidas seguem a data do recebimento ou do estorno.", null, false);
    }

    private static RentalReportRow[] AccrualGroups(IEnumerable<RentalAccrual> rows, string total) =>
        [.. rows.GroupBy(row => row.Group).OrderBy(group => group.Key).Select(group => new RentalReportRow([group.Key, group.Sum(row => row.Amount)])),
            new([total, rows.Sum(row => row.Amount)])];

    private async Task<(RentalReportSection[], string, string?, bool)> DelinquencyAsync(RentalReportFilter filter, CancellationToken ct)
    {
        var bands = await receivables.AgingAsync(null, null, filter.From, filter.To, ct);
        var rows = bands.Select(row => new RentalReportRow([row.Name, row.Count, row.Balance, row.LateCharges ?? 0,
            row.Balance + (row.LateCharges ?? 0)])).ToList();
        var principal = bands.Sum(row => row.Balance);
        var charges = bands.Sum(row => row.LateCharges ?? 0);
        rows.Add(new(["Total vencido", bands.Sum(row => row.Count), principal, charges, principal + charges]));
        return ([new("Saldo vencido por faixa", ["Atraso", "Parcelas", "Principal (R$)", "Encargos (R$)", "Total (R$)"], rows)],
            $"Parcelas com vencimento no período selecionado. Saldos e dias de atraso apurados em {RentalAvailability.Today:dd/MM/yyyy}.", null, false);
    }

    private async Task<(RentalReportSection[], string, string?, bool)> BookingAsync(RentalReportFilter filter, int offset, int limit, bool includeAmounts, CancellationToken ct)
    {
        var includeMoney = includeAmounts && access.Unit.Can(Permission.Finance);
        var (rows, totals) = await bookings.ReportPeriodAsync(filter.From, filter.To, filter.Status, offset, limit + 1, includeMoney, ct);
        var summary = totals.OrderBy(row => row.Status).Select(row => new RentalReportRow(
            includeMoney ? [row.Status, row.Count, row.Units, row.Amount] : [row.Status, row.Count, row.Units])).ToList();
        summary.Add(new(includeMoney ? ["Total", totals.Sum(row => row.Count), totals.Sum(row => row.Units), totals.Sum(row => row.Amount)]
            : ["Total", totals.Sum(row => row.Count), totals.Sum(row => row.Units)]));
        string[] columns = ["Reserva", "Cliente", "Início", "Fim previsto", "Situação atual", "Unidades"];
        return ([
            new("Totais por situação", includeMoney ? ["Situação atual", "Reservas", "Unidades", "Valor combinado (R$)"]
                : ["Situação atual", "Reservas", "Unidades"], summary),
            new("Reservas do período", includeMoney ? [.. columns, "Valor combinado (R$)"] : columns, rows.Take(limit).Select(row =>
                new RentalReportRow(includeMoney ? [row.Code, row.Client, row.Starts, row.Ends, row.Status, row.Quantity, row.Amount]
                    : [row.Code, row.Client, row.Starts, row.Ends, row.Status, row.Quantity], $"/reservas/{row.Id:D}")).ToArray())
        ], "Reservas cujo intervalo de ocupação cruza o período. A data final da reserva libera o equipamento.", null, rows.Length > limit);
    }

    private async Task<(RentalReportSection[], string, string?, bool)> EquipmentHistoryAsync(RentalReportFilter filter, int offset, int limit, CancellationToken ct)
    {
        const string criterion = "Locações, devoluções e manutenções registradas no período selecionado. As movimentações antigas usam o código patrimonial.";
        if (filter.Equipment is null) return ([], criterion, null, false);
        var asset = await Local(db.Catalog).SingleOrDefaultAsync(row => row.Id == filter.Equipment.Value, ct) ?? throw new MissingRecord();
        var modern = await bookings.ReportEquipmentAsync(asset.Id, asset.Code, filter.From, filter.To, offset, limit + 1, ct);
        var legacy = await LegacyHistoryAsync(asset.Code, filter.From, filter.To, offset, limit + 1, ct);
        var maintenance = await Local(db.RentalMaintenance).Where(row => row.AssetId == asset.Id
            && ((row.Starts >= filter.From && row.Starts <= filter.To) || (row.ReleasedOn >= filter.From && row.ReleasedOn <= filter.To)))
            .OrderByDescending(row => row.Starts).ThenByDescending(row => row.Number).Skip(offset).Take(limit + 1)
            .Select(row => new { row.Id, row.Number, row.Starts, row.Expected, row.ReleasedOn, row.Finished, row.Cancelled, row.Reason }).ToArrayAsync(ct);
        var today = RentalAvailability.Today;
        return ([
            new("Reservas e devoluções", ["Reserva", "Cliente", "Início", "Fim previsto", "Situação da reserva", "Devolução registrada", "Vistoria", "Condição"],
                modern.Take(limit).Select(row => new RentalReportRow([row.Code, row.Client, row.Starts, row.Ends, row.Status, row.Returned,
                    Inspection(row.Returned, row.Inspected), row.Condition], $"/reservas/{row.Id:D}")).ToArray()),
            new("Ordens anteriores sem ficha de reserva", ["Ordem", "Início", "Fim previsto", "Devolução registrada", "Vistoria", "Condição"], legacy.Take(limit).ToArray()),
            new("Manutenções", ["Protocolo", "Início", "Previsão", "Liberação", "Situação", "Motivo"], maintenance.Take(limit).Select(row =>
                new RentalReportRow([RecordCode.Format(row.Number, "MA"), row.Starts, row.Expected, row.ReleasedOn,
                    row.Cancelled ? RentalMaintenanceService.Cancelled : row.Finished.HasValue ? RentalMaintenanceService.Released
                        : row.Starts > today ? RentalMaintenanceService.Planned : RentalMaintenanceService.InProgress, row.Reason],
                    $"/manutencao/{row.Id:D}")).ToArray())
        ], criterion, $"{asset.Code} · {asset.Name}", modern.Length > limit || legacy.Length > limit || maintenance.Length > limit);
    }

    private async Task<RentalReportRow[]> LegacyHistoryAsync(string code, DateOnly start, DateOnly end, int offset, int limit, CancellationToken ct)
    {
        var orders = Local(db.Orders).Where(row => access.Unit.Administrator || row.AssignedId == access.User.Id);
        var newer = Local(db.RentalBookings);
        var returns = Local(db.RentalReturnedUnits);
        var rows = await (from reservation in Local(db.Reservations)
                          join order in orders on reservation.OrderId equals order.Id
                          join entry in returns on reservation.Id equals entry.Id into links
                          from entry in links.DefaultIfEmpty()
                          where reservation.Asset == code && !newer.Any(row => row.OrderId == order.Id)
                              && ((reservation.Starts <= end && reservation.Ends > start)
                                  || (entry != null && entry.ReturnedOn >= start && entry.ReturnedOn <= end))
                          orderby reservation.Starts descending, order.SequenceNumber descending, reservation.Id
                          select new { order.Id, order.SequenceNumber, reservation.Starts, reservation.Ends,
                              Returned = entry == null ? null : (DateOnly?)entry.ReturnedOn,
                              Inspected = entry != null && entry.InspectionEventId != null, Condition = entry == null ? null : entry.Condition })
            .Skip(offset).Take(limit).ToArrayAsync(ct);
        return rows.Select(row => new RentalReportRow([RecordCode.Format(row.SequenceNumber, RecordCode.OrderPrefix), row.Starts, row.Ends,
            row.Returned, Inspection(row.Returned, row.Inspected), row.Condition], $"/ordens/{row.Id:D}")).ToArray();
    }

    private static string? Inspection(DateOnly? returned, bool inspected) => returned is null ? null : inspected ? "Realizada" : "Pendente";
}
