using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record ClimateBillFilter(string? Search = null, string? Kind = null, string? State = null,
    Guid? Contract = null, Guid? Order = null, Guid? Recurrence = null, Guid? Client = null, string? Origin = null,
    DateOnly? From = null, DateOnly? To = null, string? Period = null, int Page = 1, int Size = 25, Guid? Category = null, Guid? Supplier = null, Guid? CostCenter = null);

public sealed record ClimateBillDirectoryPage(ClimateBillFilter Filter, int Total, int Pages, IReadOnlyList<ClimateBillRow> Rows,
    IReadOnlyList<ClimateChoice> Clients, IReadOnlyList<ClimateFinancialCategoryRow> Categories, IReadOnlyList<ClimateSupplierOption> Suppliers, IReadOnlyList<ClimateCostCenterRow> Centers);

public sealed partial class ClimateBilling
{
    public static IReadOnlyList<int> DirectorySizes => ClimateAssets.ReferencePageSizes;
    public static IReadOnlyDictionary<string, string> Origins { get; } = new Dictionary<string, string>
    {
        ["manual"] = "Manual", ["ordem"] = "Ordem de serviço", ["contrato"] = "Contrato",
        ["recorrencia"] = "Recorrência", ["fechamento"] = "Fechamento do mês", ["comissao"] = "Comissão"
    };

    public async Task<ClimateBillDirectoryPage> DirectoryAsync(ClimateBillFilter filter, CancellationToken ct)
    {
        Require();
        var day = Today;
        filter = Normalize(filter, day);
        var query = DirectoryRows(filter, day);
        var total = await query.CountAsync(ct);
        var pages = Math.Clamp((total + filter.Size - 1) / filter.Size, 1, 10000);
        filter = filter with { Page = Math.Clamp(filter.Page, 1, pages) };
        var rows = await ReadDirectoryRowsAsync(query, filter, day, false, ct);
        var clients = await (from unit in Scope(db.ClientUnits).AsNoTracking()
                             join client in db.Clients.AsNoTracking() on unit.ClientId equals client.Id
                             orderby client.Name, unit.Id
                             select new ClimateChoice(unit.Id, client.Name, null, null)).ToArrayAsync(ct);
        var categories = await ClimateFinancialCategories.ChoicesAsync(db, Company, Branch, true, ct);
        var suppliers = await ClimateSuppliers.OptionsAsync(db, Company, Branch, true, null, ct);
        var centers = await ClimateCostCenters.ChoicesAsync(db, Company, Branch, true, null, ct);
        return new(filter, total, pages, rows, clients, categories, suppliers, centers);
    }

    public async Task<IReadOnlyList<ClimateBillRow>> ReadListAsync(ClimateBillFilter filter, bool export, CancellationToken ct)
    {
        Require();
        var day = Today;
        filter = Normalize(filter, day);
        return await ReadDirectoryRowsAsync(DirectoryRows(filter, day), filter, day, export, ct);
    }

    private static ClimateBillFilter Normalize(ClimateBillFilter filter, DateOnly day)
    {
        filter = filter with { Kind = CleanFilter(filter.Kind), State = CleanFilter(filter.State), Origin = CleanFilter(filter.Origin),
            Period = CleanFilter(filter.Period) };
        if (!DirectorySizes.Contains(filter.Size) || filter.Kind is not (null or Monthly or Income or Expense)
            || filter.State is not null && !States.Contains(filter.State)
            || filter.Origin is not null && !Origins.ContainsKey(filter.Origin))
            throw new InvalidData("Confira o tipo, a origem, a situação e a quantidade por página.");

        var month = new DateOnly(day.Year, day.Month, 1);
        (DateOnly? from, DateOnly? to) = filter.Period switch
        {
            null or "personalizado" => (filter.From, filter.To),
            "qualquer" => (null, null),
            "atual" => (month, month.AddMonths(1).AddDays(-1)),
            "passado" => (month.AddMonths(-1), month.AddDays(-1)),
            _ => throw new InvalidData("Selecione um período válido.")
        };
        if (from is { Year: < 1000 } || to is { Year: < 1000 } || to < from)
            throw new InvalidData("Confira o período de vencimento.");

        var search = CompanyService.Text(filter.Search, "Busca", 150, false);
        return filter with { Search = search.Length == 0 ? null : search, From = from, To = to };
    }

    private static string? CleanFilter(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private IQueryable<ClimateBill> DirectoryRows(ClimateBillFilter filter, DateOnly day)
    {
        var rows = Scope(db.ClimateBills).AsNoTracking();
        if (filter.Contract.HasValue) rows = rows.Where(row => row.ContractId == filter.Contract);
        if (filter.Order.HasValue)
        {
            var links = Scope(db.ClimateClosingOrders);
            rows = rows.Where(row => row.OrderId == filter.Order || links.Any(link => link.OrderId == filter.Order && link.BillId == row.Id));
        }
        if (filter.Recurrence.HasValue) rows = rows.Where(row => row.RecurrenceId == filter.Recurrence);
        if (filter.Client.HasValue) rows = rows.Where(row => row.ClientUnitId == filter.Client);
        if (filter.Category.HasValue) rows = rows.Where(row => row.FinancialCategoryId == filter.Category);
        if (filter.Supplier.HasValue) rows = rows.Where(row => row.SupplierId == filter.Supplier);
        if (filter.CostCenter.HasValue)
            rows = rows.Where(row => row.CostCenterId == (filter.CostCenter == Guid.Empty ? null : filter.CostCenter));
        if (filter.From.HasValue) rows = rows.Where(row => row.DueOn >= filter.From);
        if (filter.To.HasValue) rows = rows.Where(row => row.DueOn <= filter.To);
        if (filter.Kind is { } kind) rows = rows.Where(row => row.Kind == kind);
        if (filter.Search is { } term)
        {
            var number = RecordCode.Parse(term, Prefix).GetValueOrDefault();
            rows = rows.Where(row => row.SequenceNumber == number || row.ClientName.Contains(term) || row.Description.Contains(term) || row.Category.Contains(term)
                || row.SupplierName.Contains(term) || row.CostCenterName.Contains(term));
        }
        rows = filter.Origin switch
        {
            "comissao" => rows.Where(row => row.CommissionCostId != null),
            "recorrencia" => rows.Where(row => row.RecurrenceId != null && row.CommissionCostId == null),
            "fechamento" => rows.Where(row => row.Category == ClosingCategory && row.RecurrenceId == null && row.CommissionCostId == null),
            "ordem" => rows.Where(row => row.OrderId != null && row.CommissionCostId == null && row.RecurrenceId == null && row.Category != ClosingCategory),
            "contrato" => rows.Where(row => row.ContractId != null && row.OrderId == null && row.CommissionCostId == null
                && row.RecurrenceId == null && row.Category != ClosingCategory),
            "manual" => rows.Where(row => row.ContractId == null && row.OrderId == null && row.CommissionCostId == null
                && row.RecurrenceId == null && row.Category != ClosingCategory),
            _ => rows
        };
        return filter.State switch
        {
            "Em aberto" => rows.Where(row => row.Cancelled == null && row.DueOn >= day && row.Settled == 0 && row.Settled < row.Amount),
            "Parcial" => rows.Where(row => row.Cancelled == null && row.DueOn >= day && row.Settled > 0 && row.Settled < row.Amount),
            "Vencido" => rows.Where(row => row.Cancelled == null && row.DueOn < day && row.Settled < row.Amount),
            "Quitado" => rows.Where(row => row.Cancelled == null && row.Settled == row.Amount),
            "Cancelado" => rows.Where(row => row.Cancelled != null),
            _ => rows
        };
    }

    private async Task<IReadOnlyList<ClimateBillRow>> ReadDirectoryRowsAsync(IQueryable<ClimateBill> query, ClimateBillFilter filter,
        DateOnly day, bool export, CancellationToken ct)
    {
        var offset = export ? 0 : (Math.Clamp(filter.Page, 1, 10000) - 1) * filter.Size;
        var rows = await query.OrderBy(row => row.DueOn).ThenBy(row => row.SequenceNumber)
            .Skip(offset).Take(export ? 10001 : filter.Size).ToListAsync(ct);
        if (rows.Count > 10000) throw new InvalidData("Reduza o período para exportar até 10.000 registros.");
        audit.Log(Branch, export ? "clima.financeiro_exportar" : "clima.financeiro_consultar");
        await db.SaveChangesAsync(ct);
        return rows.Select(row => View(row, day)).ToArray();
    }
}
