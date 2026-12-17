using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record SecurityOrderDirectoryFilter(string? Search = null, string? Status = null, string? Kind = null,
    string? Period = null, string? Sort = null)
{
    public const string RequestDate = "solicitacao";
    public const string Today = "hoje";
    public const string ThisWeek = "semana";
    public const string Archived = "arquivada";
    public static IReadOnlyDictionary<string, string> Sorts { get; } = new Dictionary<string, string>
    {
        [RequestDate] = "Data da solicitação", ["agendamento"] = "Data agendada", ["numero"] = "Número da ordem"
    };

    public string OrderBy => Sort ?? RequestDate;

    internal void Validate()
    {
        if (Search is { Length: > 180 }) throw new InvalidData("Use até 180 caracteres na busca.");
        if (Status is not null && !SecurityOrderReports.Statuses.ContainsKey(Status)) throw new InvalidData("Selecione uma situação válida.");
        if (Kind is not null && Kind != SecurityOrderReports.Unclassified && !SecurityOrderReports.Kinds.Contains(Kind))
            throw new InvalidData("Selecione um tipo de ordem válido.");
        if (Period is not (null or Today or ThisWeek)) throw new InvalidData("Selecione um período válido.");
        if (!Sorts.ContainsKey(OrderBy)) throw new InvalidData("Selecione uma ordenação válida.");
    }
}

public sealed record SecurityOrderDirectoryRow(Guid Id, string Number, string Title, string Client, string Kind, string Status,
    DateTimeOffset? Requested, DateTimeOffset? Scheduled, string[] Items, DateTimeOffset? ExecutionStartedAt = null);
public sealed record SecurityOrderDirectoryPage(IReadOnlyList<SecurityOrderDirectoryRow> Rows, IReadOnlyDictionary<string, int> StatusCounts, bool HasNext);
public sealed record SecurityOrderSetup(bool Company, bool Technician, bool Client, bool Checklist, bool Order);

public sealed partial class WorkService
{
    public async Task<SecurityOrderDirectoryPage> SecurityOrderDirectoryAsync(SecurityOrderDirectoryFilter filter, int offset, int take, CancellationToken ct)
    {
        if (product.Slug != "seguranca") throw new MissingRecord();
        var orders = Visible().AsNoTracking();
        filter.Validate();
        var facts = SecurityOrderFacts.Read(db, orders, access.CompanyId, access.BranchId);
        var query = from fact in facts
                    join local in db.ClientUnits.AsNoTracking() on new { fact.Order.CompanyId, fact.Order.BranchId, Id = fact.Order.ClientUnitId }
                        equals new { local.CompanyId, local.BranchId, local.Id }
                    join client in db.Clients.AsNoTracking() on new { local.CompanyId, Id = local.ClientId } equals new { client.CompanyId, client.Id }
                    select new { Fact = fact, Client = client.Name };
        if (!string.IsNullOrWhiteSpace(filter.Search))
        {
            var term = filter.Search.Trim();
            var code = RecordCode.Parse(term, RecordCode.OrderPrefix);
            var legacyPattern = RecordCode.LegacyIdPrefix(term, RecordCode.OrderPrefix) is { } fragment ? fragment + "%" : null;
            query = query.Where(row => row.Client.Contains(term) || row.Fact.Order.Title.Contains(term) || row.Fact.Order.SequenceNumber == code
                || legacyPattern != null && EF.Functions.Like(row.Fact.Order.Id.ToString().Replace("-", ""), legacyPattern));
        }
        if (filter.Kind is { } kind) query = query.Where(row => row.Fact.Kind == kind);
        if (filter.Period is { } period)
        {
            var today = SecurityScheduling.LocalDate(DateTimeOffset.UtcNow);
            var first = period == SecurityOrderDirectoryFilter.Today ? today : today.AddDays(-((int)today.DayOfWeek + 6) % 7);
            var start = SecurityScheduling.DayStart(first);
            var end = SecurityScheduling.DayStart(first.AddDays(period == SecurityOrderDirectoryFilter.Today ? 1 : 7));
            query = query.Where(row => row.Fact.Scheduled >= start && row.Fact.Scheduled < end);
        }

        var totals = await query.Where(row => !row.Fact.Order.Archived).GroupBy(row => row.Fact.Status)
            .Select(group => new { Status = group.Key, Total = group.Count() }).ToDictionaryAsync(row => row.Status, row => row.Total, ct);
        var counts = SecurityOrderReports.Statuses.Keys.Where(status => status != SecurityOrderDirectoryFilter.Archived)
            .ToDictionary(status => status, status => totals.GetValueOrDefault(status));

        var archived = filter.Status == SecurityOrderDirectoryFilter.Archived;
        query = query.Where(row => row.Fact.Order.Archived == archived);
        if (filter.Status is { } status && !archived) query = query.Where(row => row.Fact.Status == status);
        var sorted = filter.OrderBy switch
        {
            "agendamento" => query.OrderByDescending(row => row.Fact.Scheduled).ThenByDescending(row => row.Fact.Order.SequenceNumber),
            "numero" => query.OrderByDescending(row => row.Fact.Order.SequenceNumber),
            _ => query.OrderByDescending(row => row.Fact.Order.SecurityRequestedAt).ThenByDescending(row => row.Fact.Order.SequenceNumber)
        };
        take = Math.Clamp(take, 1, 100);
        var candidates = await sorted.ThenByDescending(row => row.Fact.Order.Created).ThenBy(row => row.Fact.Order.Id)
            .Skip(Math.Max(0, offset)).Take(take + 1).ToArrayAsync(ct);
        var page = candidates.Take(take).ToArray();
        if (page.Length == 0) return new([], counts, false);

        var ids = page.Select(row => row.Fact.Order.Id).ToArray();
        var primaryIds = page.Where(row => row.Fact.AssetId.HasValue).Select(row => row.Fact.AssetId!.Value).Distinct().ToArray();
        var primary = await db.SecurityAssets.AsNoTracking().Where(row => row.CompanyId == access.CompanyId && row.BranchId == access.BranchId
            && primaryIds.Contains(row.Id)).Select(row => new { row.Id, row.SequenceNumber, row.Name }).ToDictionaryAsync(row => row.Id, ct);
        var additional = (await ActiveAdditionalAssets(db, access.CompanyId, access.BranchId).AsNoTracking().Where(row => ids.Contains(row.OrderId))
            .OrderBy(row => row.SequenceNumber).ToArrayAsync(ct)).ToLookup(row => row.OrderId);
        var quoted = (await (from quote in db.SecurityQuotes.AsNoTracking()
                             join item in db.SecurityQuoteEquipment.AsNoTracking() on new { quote.CompanyId, quote.BranchId, QuoteId = quote.Id }
                                 equals new { item.CompanyId, item.BranchId, item.QuoteId }
                             where quote.CompanyId == access.CompanyId && quote.BranchId == access.BranchId
                                 && quote.OrderId.HasValue && ids.Contains(quote.OrderId.Value)
                             orderby item.Name
                             select new { Order = quote.OrderId!.Value, item.Name }).ToArrayAsync(ct)).ToLookup(row => row.Order, row => row.Name);

        return new(page.Select(row =>
        {
            var fact = row.Fact;
            var order = fact.Order;
            var items = new List<string>();
            if (fact.AssetId is Guid assetId && primary.TryGetValue(assetId, out var asset))
                items.Add(RecordCode.Format(asset.SequenceNumber, "EQ") + " · " + asset.Name);
            items.AddRange(additional[order.Id].Where(item => item.AssetId != fact.AssetId).Select(item => AdditionalReference(item).Label));
            items.AddRange(quoted[order.Id]);
            items.AddRange(SecurityOrderContent.Read(order).Services.Select(service => service.Name));
            return new SecurityOrderDirectoryRow(order.Id, order.Number, order.Title, row.Client, fact.Kind, fact.Status,
                order.SecurityRequestedAt, fact.Scheduled, items.Distinct(StringComparer.OrdinalIgnoreCase).ToArray(), order.SecurityExecutionStartedAt);
        }).ToArray(), counts, candidates.Length > take);
    }

    public async Task<SecurityOrderSetup> SecurityOrderSetupAsync(CancellationToken ct)
    {
        if (product.Slug != "seguranca") throw new MissingRecord();
        access.Require(Permission.Operations);
        access.RequireAdmin();
        var company = await db.Companies.AsNoTracking().SingleAsync(row => row.Id == access.CompanyId, ct);
        var technicianGrants = await (from membership in db.Memberships.AsNoTracking()
                                      join account in db.Accounts.AsNoTracking() on membership.AccountId equals account.Id
                                      where membership.CompanyId == access.CompanyId && membership.BranchId == access.BranchId
                                          && membership.Active && membership.Role == Roles.Technician && account.Active
                                      select membership.Permissions).ToArrayAsync(ct);
        var client = await db.ClientUnits.AnyAsync(row => row.CompanyId == access.CompanyId && row.BranchId == access.BranchId && row.Active, ct);
        var checklist = await db.SecurityChecklists.AnyAsync(row => row.CompanyId == access.CompanyId && row.BranchId == access.BranchId && row.Active, ct);
        return new(CompanyService.ReadSecurityCompanyProfile(company) is not null,
            technicianGrants.Any(grants => grants.Contains(Permission.Operations)), client, checklist, await Visible().AnyAsync(ct));
    }
}
