using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record WorkshopCommercialFilter(string? Search = null, string? Status = null, DateOnly? CreatedFrom = null,
    DateOnly? CreatedTo = null, DateOnly? BusinessFrom = null, DateOnly? BusinessTo = null, string? City = null, string? Sort = null, int Page = 1);
public sealed record WorkshopCommercialPage<T>(WorkshopCommercialFilter Filter, bool ShowLocations, int Count, int Pages, int ValuedCount,
    decimal Total, decimal? Average, IReadOnlyList<T> Rows);
public sealed record WorkshopQuoteListRow(WorkshopQuoteRow Quote, DateOnly CreatedOn, string? City);
public sealed record WorkshopCounterListRow(WorkshopCounterRow Sale, DateOnly CreatedOn, DateOnly? SoldOn, string? Address, string? City);
public sealed record WorkshopSaleLocation(string? Address, string? City);

public static class WorkshopCommercialLists
{
    public const string Recent = "recentes";
    public static IReadOnlyDictionary<string, string> Sorts { get; } = new Dictionary<string, string>
    {
        [Recent] = "Criação mais recente", ["antigos"] = "Criação mais antiga", ["cliente"] = "Cliente de A a Z",
        ["cliente-desc"] = "Cliente de Z a A", ["valor"] = "Menor valor", ["valor-desc"] = "Maior valor",
        ["cidade"] = "Cidade de A a Z", ["cidade-desc"] = "Cidade de Z a A"
    };

    internal static WorkshopCommercialFilter Normalize(WorkshopCommercialFilter filter, bool showLocations, string businessDate)
    {
        var term = CompanyService.Text(filter.Search, "Busca", 150, false);
        var city = CompanyService.Text(filter.City, "Cidade", 100, false);
        var sort = string.IsNullOrWhiteSpace(filter.Sort) ? Recent : filter.Sort.Trim();
        if (!Sorts.ContainsKey(sort)) throw new InvalidData("Selecione uma ordenação válida.");
        if (!showLocations && (city.Length > 0 || sort is "cidade" or "cidade-desc")) throw new AccessDenied();
        ValidatePeriod(filter.CreatedFrom, filter.CreatedTo, "criação");
        ValidatePeriod(filter.BusinessFrom, filter.BusinessTo, businessDate);
        return filter with { Search = term, City = city, Sort = sort };
    }

    private static void ValidatePeriod(DateOnly? from, DateOnly? to, string field)
    {
        if (from is { Year: < 1000 or > 9998 } || to is { Year: < 1000 or > 9998 } || from > to)
            throw new InvalidData($"Confira as datas de {field}.");
    }

    internal static IQueryable<ClientAddress> Addresses(TonniDb db, AllowedUnit unit) =>
        db.ClientAddresses.AsNoTracking().Where(row => unit.Can(Permission.Clients)
            && row.CompanyId == unit.CompanyId && row.BranchId == unit.BranchId);

    internal static (int Index, int Pages) Page(int total, int requested, int size)
    {
        var pages = total == 0 ? 1 : (total - 1) / size + 1;
        return (Math.Clamp(requested, 1, pages), pages);
    }
}

public sealed partial class WorkshopQuotes
{
    public async Task<WorkshopCommercialPage<WorkshopQuoteListRow>> DirectoryAsync(WorkshopCommercialFilter input, CancellationToken ct)
    {
        Require();
        var unit = access.Unit;
        var showLocations = unit.Can(Permission.Clients);
        var filter = WorkshopCommercialLists.Normalize(input, showLocations, "validade");
        var rows = ListScope(filter.Search!, filter.Status);
        if (filter.CreatedFrom is DateOnly from)
        {
            var start = WorkService.StartOfDueDay(from);
            rows = rows.Where(row => row.Created >= start);
        }
        if (filter.CreatedTo is DateOnly to)
        {
            var end = WorkService.StartOfDueDay(to.AddDays(1));
            rows = rows.Where(row => row.Created < end);
        }
        if (filter.BusinessFrom.HasValue) rows = rows.Where(row => row.ValidUntil >= filter.BusinessFrom.Value);
        if (filter.BusinessTo.HasValue) rows = rows.Where(row => row.ValidUntil <= filter.BusinessTo.Value);

        var addresses = WorkshopCommercialLists.Addresses(db, unit);
        var openings = db.ExtinguisherOrderOpenings.AsNoTracking().Where(row => row.CompanyId == access.CompanyId && row.BranchId == access.BranchId);
        var matches =
            from quote in rows
            join order in db.Orders.AsNoTracking() on new { quote.CompanyId, quote.BranchId, Id = quote.OrderId }
                equals new { order.CompanyId, order.BranchId, order.Id }
            let address = openings.Where(row => row.OrderId == order.Id).Select(row => row.AddressId).FirstOrDefault()
            let city = !showLocations ? null : addresses.Where(row => row.ClientUnitId == order.ClientUnitId && row.Id == address && row.City != "")
                .Select(row => row.City).FirstOrDefault() ?? addresses.Where(row => row.ClientUnitId == order.ClientUnitId && row.Active && row.City != "")
                .OrderBy(row => row.Name).ThenBy(row => row.Id).Select(row => row.City).FirstOrDefault()
            select new { Quote = quote, City = city };
        if (filter.City is { Length: > 0 } term) matches = matches.Where(row => row.City != null && row.City.Contains(term));

        var stats = await matches.GroupBy(_ => 1).Select(group => new { Count = group.Count(), Total = group.Sum(row => row.Quote.Total) })
            .SingleOrDefaultAsync(ct);
        var count = stats?.Count ?? 0;
        var total = stats?.Total ?? 0;
        var (page, pages) = WorkshopCommercialLists.Page(count, filter.Page, PageSize);
        var ordered = filter.Sort switch
        {
            "antigos" => matches.OrderBy(row => row.Quote.Created),
            "cliente" => matches.OrderBy(row => row.Quote.Client),
            "cliente-desc" => matches.OrderByDescending(row => row.Quote.Client),
            "valor" => matches.OrderBy(row => row.Quote.Total),
            "valor-desc" => matches.OrderByDescending(row => row.Quote.Total),
            "cidade" => matches.OrderBy(row => row.City == null).ThenBy(row => row.City),
            "cidade-desc" => matches.OrderBy(row => row.City == null).ThenByDescending(row => row.City),
            _ => matches.OrderByDescending(row => row.Quote.Created)
        };
        var selected = await ordered.ThenByDescending(row => row.Quote.SequenceNumber).Skip((page - 1) * PageSize).Take(PageSize).ToArrayAsync(ct);
        await AuditAsync(Guid.Empty, "listar", ct);
        return new(filter with { Page = page }, showLocations, count, pages, count, total,
            count == 0 ? null : total / count, selected.Select(row => new WorkshopQuoteListRow(View(row.Quote),
                WorkService.DueDay(row.Quote.Created), row.City)).ToArray());
    }
}

public sealed partial class WorkshopCounter
{
    public async Task<WorkshopCommercialPage<WorkshopCounterListRow>> DirectoryAsync(WorkshopCommercialFilter input, CancellationToken ct)
    {
        Require();
        var unit = access.Unit;
        var showLocations = unit.Can(Permission.Clients);
        var filter = WorkshopCommercialLists.Normalize(input, showLocations, "venda");
        var rows = ListScope(filter.Search!, filter.Status);
        if (filter.CreatedFrom is DateOnly from)
        {
            var start = WorkService.StartOfDueDay(from);
            rows = rows.Where(row => row.Created >= start);
        }
        if (filter.CreatedTo is DateOnly to)
        {
            var end = WorkService.StartOfDueDay(to.AddDays(1));
            rows = rows.Where(row => row.Created < end);
        }
        if (filter.BusinessFrom.HasValue) rows = rows.Where(row => row.SaleDay >= filter.BusinessFrom.Value);
        if (filter.BusinessTo.HasValue) rows = rows.Where(row => row.SaleDay <= filter.BusinessTo.Value);

        var addresses = WorkshopCommercialLists.Addresses(db, unit);
        var matches = from sale in rows
                      let city = !showLocations ? null : addresses.Where(row => row.ClientUnitId == sale.ClientUnitId && row.Active && row.City != "")
                          .OrderBy(row => row.Name).ThenBy(row => row.Id).Select(row => row.City).FirstOrDefault()
                      select new { Sale = sale, City = city };
        if (filter.City is { Length: > 0 } term) matches = matches.Where(row => row.City != null && row.City.Contains(term));

        var stats = await matches.GroupBy(_ => 1).Select(group => new
        {
            Count = group.Count(),
            Confirmed = group.Count(row => row.Sale.Posted != null && row.Sale.Cancelled == null),
            Total = group.Sum(row => row.Sale.Posted != null && row.Sale.Cancelled == null ? row.Sale.Total : 0)
        }).SingleOrDefaultAsync(ct);
        var count = stats?.Count ?? 0;
        var confirmed = stats?.Confirmed ?? 0;
        var total = stats?.Total ?? 0;
        var (page, pages) = WorkshopCommercialLists.Page(count, filter.Page, PageSize);
        var ordered = filter.Sort switch
        {
            "antigos" => matches.OrderBy(row => row.Sale.Created),
            "cliente" => matches.OrderBy(row => row.Sale.Client),
            "cliente-desc" => matches.OrderByDescending(row => row.Sale.Client),
            "valor" => matches.OrderBy(row => row.Sale.Total),
            "valor-desc" => matches.OrderByDescending(row => row.Sale.Total),
            "cidade" => matches.OrderBy(row => row.City == null).ThenBy(row => row.City),
            "cidade-desc" => matches.OrderBy(row => row.City == null).ThenByDescending(row => row.City),
            _ => matches.OrderByDescending(row => row.Sale.Created)
        };
        var selected = await ordered.ThenByDescending(row => row.Sale.SequenceNumber).Skip((page - 1) * PageSize).Take(PageSize)
            .Select(row => new { row.Sale, row.City, ItemCount = Items.Count(item => item.SaleId == row.Sale.Id) }).ToArrayAsync(ct);
        var locations = await SaleLocationsAsync(selected.Select(row => row.Sale.ClientUnitId).OfType<Guid>().Distinct().ToArray(), ct);
        await SaveAuditAsync(Guid.Empty, "oficina.balcao_listar", ct);
        return new(filter with { Page = page }, showLocations, count, pages, confirmed, total, confirmed == 0 ? null : total / confirmed,
            selected.Select(row => new WorkshopCounterListRow(View(row.Sale, row.ItemCount), WorkService.DueDay(row.Sale.Created), row.Sale.SaleDay,
                row.Sale.ClientUnitId is Guid client ? locations.GetValueOrDefault(client)?.Address : null, row.City)).ToArray());
    }

    private async Task<IReadOnlyDictionary<Guid, WorkshopSaleLocation>> SaleLocationsAsync(Guid[] ids, CancellationToken ct)
    {
        var unit = access.Unit;
        if (!unit.Can(Permission.Clients) || ids.Length == 0) return new Dictionary<Guid, WorkshopSaleLocation>();
        var addresses = await WorkshopCommercialLists.Addresses(db, unit)
            .Where(row => ids.Contains(row.ClientUnitId) && row.Active && row.City != "")
            .OrderBy(row => row.Name).ThenBy(row => row.Id)
            .Select(row => new { row.ClientUnitId, row.Street, row.Number, row.District, row.City }).ToArrayAsync(ct);
        var selected = addresses.GroupBy(row => row.ClientUnitId).ToDictionary(group => group.Key, group => group.First());
        var units = await db.ClientUnits.AsNoTracking().Where(row => row.CompanyId == unit.CompanyId && row.BranchId == unit.BranchId
            && ids.Contains(row.Id)).Select(row => new { row.Id, row.Address }).ToArrayAsync(ct);
        return units.ToDictionary(row => row.Id, row =>
        {
            var address = selected.GetValueOrDefault(row.Id);
            var text = address is null ? row.Address : string.Join(", ", new[] { address.Street, address.Number, address.District }.Where(part => part.Length > 0));
            return new WorkshopSaleLocation(text.Length == 0 ? null : text, address?.City);
        });
    }
}
