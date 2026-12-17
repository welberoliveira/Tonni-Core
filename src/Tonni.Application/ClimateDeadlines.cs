using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record ClimateDeadlineCategory(string Key, string Label);
public sealed record ClimateDeadlineFilter(string? Search = null, string? Category = null, string? State = null, int Days = 30,
    int Page = 1, int Size = 25);
public sealed record ClimateDeadlineRow(Guid Id, string Category, string Title, string Client, string? Code, DateOnly Due,
    string State, string Path);
public sealed record ClimateDeadlinePage(ClimateDeadlineFilter Filter, DateOnly Today, DateOnly Until, int Total, int Overdue,
    int DueToday, int Upcoming, int Pages, int Matched, IReadOnlyList<ClimateDeadlineCategory> Categories, IReadOnlyList<ClimateDeadlineRow> Rows);

public sealed class ClimateDeadlines(TonniDb db, Access access, AccessService audit, Product product, ClimateSitePmocs pmoc,
    ClimatePlans plans, ClimateAftercare aftercare, ClimateCommercial commercial, TimeProvider? clock = null)
{
    public const string Path = "/vencimentos";
    public const string Title = "Vencimentos";
    public const string Pmoc = "pmoc";
    public const string Contract = "contratos";
    public const string Routine = "rotinas";
    public const string Warranty = "garantias";
    public const string Quote = "orcamentos";
    public const string All = "todos";
    public const string Overdue = "vencidos";
    public const string Today = "hoje";
    public const string Upcoming = "proximos";
    public static IReadOnlyList<int> Windows { get; } = [7, 15, 30, 60, 90];

    private sealed record Source(ClimateDeadlineCategory Category, string? Prefix, IQueryable<ClimateDeadlineSourceRow> Rows);

    public static bool CanRead(AllowedUnit unit) => unit.Active && unit.Can(Permission.Operations);

    public async Task<ClimateDeadlinePage> ReadAsync(ClimateDeadlineFilter filter, CancellationToken ct)
    {
        if (product.Slug != "climatizacao") throw new MissingRecord();
        if (!CanRead(access.Unit)) throw new AccessDenied();

        var text = CompanyService.Text(filter.Search, "Busca", 150, false);
        var state = string.IsNullOrEmpty(filter.State) ? All : filter.State;
        var category = string.IsNullOrEmpty(filter.Category) ? null : filter.Category;
        if (state is not (All or Overdue or Today or Upcoming) || !Windows.Contains(filter.Days) ||
            !ClimateAssets.ReferencePageSizes.Contains(filter.Size) || category is not (null or Pmoc or Contract or Routine or Warranty or Quote))
            throw new InvalidData("Confira o tipo, a situação e a quantidade de dias ou itens por página.");

        var sources = VisibleSources();
        if (category is not null && !sources.Any(source => source.Category.Key == category)) throw new AccessDenied();
        var day = ClimateAgenda.LocalDay((clock ?? TimeProvider.System).GetUtcNow());
        var until = day.AddDays(filter.Days);

        var query = sources.Where(source => category is null || source.Category.Key == category).Select(source =>
        {
            var rows = source.Rows.Where(row => row.Due <= until);
            if (text.Length == 0) return rows;
            var code = source.Prefix is { } prefix ? RecordCode.Parse(text, prefix) : null;
            return rows.Where(row => row.Title.Contains(text) || row.Client.Contains(text) || code.HasValue && row.Number == code);
        }).Aggregate((left, right) => left.Concat(right));

        var counts = await query.GroupBy(_ => 1).Select(rows => new
        {
            Total = rows.Count(), Overdue = rows.Count(row => row.Due < day), Today = rows.Count(row => row.Due == day)
        }).SingleOrDefaultAsync(ct);
        var total = counts?.Total ?? 0;
        var overdue = counts?.Overdue ?? 0;
        var today = counts?.Today ?? 0;
        var upcoming = total - overdue - today;
        var (matched, selected) = state switch
        {
            Overdue => (overdue, query.Where(row => row.Due < day)),
            Today => (today, query.Where(row => row.Due == day)),
            Upcoming => (upcoming, query.Where(row => row.Due > day)),
            _ => (total, query)
        };
        var pages = Math.Max(1, (matched + filter.Size - 1) / filter.Size);
        var page = Math.Clamp(filter.Page, 1, pages);
        var rows = await selected.OrderBy(row => row.Due < day)
            .ThenBy(row => row.Due >= day ? (DateOnly?)row.Due : null)
            .ThenByDescending(row => row.Due < day ? (DateOnly?)row.Due : null)
            .ThenBy(row => row.Category).ThenBy(row => row.Id)
            .Skip((page - 1) * filter.Size).Take(filter.Size).ToArrayAsync(ct);

        var byCategory = sources.ToDictionary(source => source.Category.Key);
        var result = rows.Select(row =>
        {
            var source = byCategory[row.Category];
            var code = row.Number is ushort number && source.Prefix is { } prefix ? RecordCode.Format(number, prefix) : null;
            return new ClimateDeadlineRow(row.Id, row.Category, row.Title, row.Client, code, row.Due,
                row.Due < day ? "Vencido" : row.Due == day ? "Vence hoje" : "A vencer", $"/{row.Category}/{row.Id:D}");
        }).ToArray();
        audit.Log(access.BranchId, "clima.vencimentos_consultar");
        await db.SaveChangesAsync(ct);
        return new(filter with { Search = text, Category = category, State = state, Page = page },
            day, until, total, overdue, today, upcoming, pages, matched, sources.Select(source => source.Category).ToArray(), result);
    }

    private List<Source> VisibleSources()
    {
        var unit = access.Unit;
        var result = new List<Source>();
        if (ClimateSitePmocs.CanRead(unit))
            result.Add(new(new(Pmoc, "PMOC"), ClimateSitePmocs.Prefix, pmoc.DeadlinePlans()));
        if (unit.Administrator)
            result.Add(new(new(Contract, "Contrato"), null, plans.DeadlineContracts()));
        result.Add(new(new(Routine, "Rotina"), null, plans.DeadlineRoutines()));
        result.Add(new(new(Warranty, "Garantia"), ClimateAftercare.Prefix, aftercare.DeadlineWarranties()));
        if (ClimatePermissions.CanReadQuotes(unit))
            result.Add(new(new(Quote, "Orçamento"), ClimateCommercial.QuotePrefix, commercial.DeadlineQuotes()));
        return result;
    }
}
