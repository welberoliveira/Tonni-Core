using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record ClimateOrderDirectoryFilter(string? Search = null, string? Status = null, Guid? Client = null,
    Guid? Technician = null, int Page = 1, int Size = ClimateOrderDirectory.DefaultPageSize, string? Timing = null);

public sealed record ClimateOrderDirectoryChoice(Guid Id, string Name);
public sealed record ClimateOrderDirectoryCounts(int All, int Overdue, int? ToBill);

public sealed record ClimateOrderDirectoryRow(ClimateOrderBoardItem Order, Guid ClientId, DateTimeOffset Created, bool Archived,
    bool Overdue, bool ReadyForClosing, Guid? OutstandingBill)
{
    public string Status => Archived ? "Arquivada" : ClimateOrderBoard.States.First(state => state.Id == Order.State).Label;
}
public sealed record ClimateOrderDirectoryPage(ClimateOrderDirectoryFilter Filter, ClimateOrderDirectoryCounts Counts, int Pages,
    IReadOnlyList<ClimateOrderDirectoryRow> Rows, IReadOnlyList<ClimateOrderDirectoryChoice> Clients,
    IReadOnlyList<ClimateOrderDirectoryChoice> Technicians);

public sealed class ClimateOrderDirectory(TonniDb db, Access access, AccessService audit, WorkService work, ClimateOrderBoard board,
    ClimateBilling billing, Product product)
{
    public const string Path = "/ordens";
    public const string All = "todas";
    public const string Overdue = "atrasadas";
    public const string ToBill = "a-cobrar";
    public const string Archived = "arquivadas";
    public const string WithTargets = "com-metas";
    public const string TimingLate = "fora-do-prazo";
    public const int DefaultPageSize = 25;
    public static IReadOnlyList<int> PageSizes => ClimateAssets.ReferencePageSizes;

    public async Task<ClimateOrderDirectoryPage> ReadAsync(ClimateOrderDirectoryFilter filter, CancellationToken ct)
    {
        if (product.Slug != "climatizacao") throw new MissingRecord();
        var visible = work.Visible().AsNoTracking();
        var finance = access.Unit.Can(Permission.Finance);
        var status = filter.Status ?? All;
        if (status is not (All or Overdue or ToBill or Archived) || !PageSizes.Contains(filter.Size))
            throw new InvalidData("Confira a situação e a quantidade de ordens por página.");
        if (status == ToBill && !finance) throw new AccessDenied();
        var search = CompanyService.Text(filter.Search, "Busca", 180, false);
        var matching = Match(visible, search, filter.Client, filter.Technician);
        var now = DateTimeOffset.UtcNow;
        matching = filter.Timing switch
        {
            null or "" => matching,
            WithTargets => matching.Where(order => order.ClimateArrivalDue != null || order.ClimateResolutionDue != null),
            TimingLate => matching.Where(order =>
                order.ClimateArrivalDue != null && (order.ClimateArrivedAt > order.ClimateArrivalDue ||
                    order.ClimateArrivedAt == null && order.ClimateResolvedAt == null && order.Closed == null && !order.Archived && order.ClimateArrivalDue < now)
                || order.ClimateResolutionDue != null && (order.ClimateResolvedAt > order.ClimateResolutionDue ||
                    order.ClimateResolvedAt == null && order.Closed == null && !order.Archived && order.ClimateResolutionDue < now)),
            _ => throw new InvalidData("Selecione um filtro de prazo válido.")
        };
        var current = matching.Where(order => !order.Archived);
        var today = WorkService.StartOfDueDay(ClimateAgenda.LocalDay(now));
        var late = current.Where(order => order.Closed == null && order.Due < today);
        var issued = finance ? billing.OutstandingOrderBills() : null;
        var pendingIssue = finance ? billing.EligibleOrders(null, null) : null;
        var dueBilling = finance
            ? current.Where(order => pendingIssue!.Any(item => item.Id == order.Id)
                || issued!.Any(item => item.OrderId == order.Id)) : null;
        var counts = new ClimateOrderDirectoryCounts(await current.CountAsync(ct), await late.CountAsync(ct),
            finance ? await dueBilling!.CountAsync(ct) : null);
        var selected = status switch
        {
            Overdue => late,
            ToBill => dueBilling!,
            Archived => matching.Where(order => order.Archived),
            _ => current
        };
        var total = status switch
        {
            Overdue => counts.Overdue,
            ToBill => counts.ToBill!.Value,
            Archived => await selected.CountAsync(ct),
            _ => counts.All
        };
        var pages = Math.Clamp((total + filter.Size - 1) / filter.Size, 1, 10000);
        var page = Math.Clamp(filter.Page, 1, pages);
        var ordered = status == Overdue ? selected.OrderBy(order => order.Due).ThenByDescending(order => order.SequenceNumber)
            : selected.OrderByDescending(order => order.Created).ThenByDescending(order => order.SequenceNumber);
        var slice = ordered.Skip((page - 1) * filter.Size).Take(filter.Size);
        var cards = await board.Cards(slice).ToListAsync(ct);
        cards = status == Overdue ? cards.OrderBy(row => row.Due).ThenByDescending(row => row.Number).ToList()
            : cards.OrderByDescending(row => row.Created).ThenByDescending(row => row.Number).ToList();

        var ready = new HashSet<Guid>();
        var bills = new Dictionary<Guid, Guid>();
        if (finance)
        {
            var ids = cards.Where(row => !row.Archived).Select(row => row.Id).ToArray();
            if (ids.Length > 0)
            {
                ready = (await pendingIssue!.Where(row => ids.Contains(row.Id)).Select(row => row.Id).ToListAsync(ct)).ToHashSet();
                var pending = await issued!.Where(row => ids.Contains(row.OrderId)).OrderByDescending(row => row.Number).ToListAsync(ct);
                bills = pending.GroupBy(row => row.OrderId).ToDictionary(group => group.Key, group => group.First().BillId);
            }
            audit.Log(access.BranchId, "clima.ordens_consultar_cobranca");
            await db.SaveChangesAsync(ct);
        }

        var results = cards.Select(row => new ClimateOrderDirectoryRow(row, row.ClientId, row.Created, row.Archived,
            !row.Archived && row.Closed is null && row.Due < today, ready.Contains(row.Id),
            bills.TryGetValue(row.Id, out var bill) ? bill : null)).ToArray();
        return new(filter with { Search = search.Length == 0 ? null : search, Status = status, Page = page },
            counts, pages, results, await ClientsAsync(visible, ct), await TechniciansAsync(visible, ct));
    }

    private IQueryable<WorkOrder> Match(IQueryable<WorkOrder> source, string term, Guid? client, Guid? technician)
    {
        if (client.HasValue) source = source.Where(order => order.ClientUnitId == client);
        if (technician.HasValue) source = technician == Guid.Empty ? source.Where(order => order.AssignedId == null)
            : source.Where(order => order.AssignedId == technician);
        if (term.Length == 0) return source;
        var number = RecordCode.Parse(term, RecordCode.OrderPrefix);
        var legacyPattern = RecordCode.LegacyIdPrefix(term, RecordCode.OrderPrefix) is { } fragment ? fragment + "%" : null;
        var names = from unit in db.ClientUnits.AsNoTracking()
                    join customer in db.Clients.AsNoTracking() on unit.ClientId equals customer.Id
                    where unit.CompanyId == access.CompanyId && unit.BranchId == access.BranchId && customer.Name.Contains(term)
                    select unit.Id;
        return source.Where(order => order.SequenceNumber == number
            || legacyPattern != null && EF.Functions.Like(order.Id.ToString().Replace("-", ""), legacyPattern)
            || order.Title.Contains(term) || names.Contains(order.ClientUnitId));
    }

    private async Task<IReadOnlyList<ClimateOrderDirectoryChoice>> ClientsAsync(IQueryable<WorkOrder> visible, CancellationToken ct)
    {
        var used = visible.Select(order => order.ClientUnitId);
        return await (from unit in db.ClientUnits.AsNoTracking()
                      join client in db.Clients.AsNoTracking() on unit.ClientId equals client.Id
                      where unit.CompanyId == access.CompanyId && unit.BranchId == access.BranchId && used.Contains(unit.Id)
                      orderby client.Name, unit.Id
                      select new ClimateOrderDirectoryChoice(unit.Id, client.Name)).ToArrayAsync(ct);
    }

    private async Task<IReadOnlyList<ClimateOrderDirectoryChoice>> TechniciansAsync(IQueryable<WorkOrder> visible, CancellationToken ct)
    {
        var used = visible.Select(order => order.AssignedId);
        return await db.Accounts.AsNoTracking().Where(account => used.Contains(account.Id))
            .OrderBy(account => account.Name).ThenBy(account => account.Id)
            .Select(account => new ClimateOrderDirectoryChoice(account.Id, account.Name)).ToArrayAsync(ct);
    }
}
