using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record PestOriginFilter(DateOnly? From, DateOnly? To, bool All, string? Origin, string? Search);
public sealed record PestOriginWeek(DateOnly Start, int Opportunities, int Converted);
public sealed record PestOriginLine(Guid Id, string Code, DateOnly Day, string Name, string Contact, string? Phone, string? City, string? State,
    string Origin, string Stage, DateTimeOffset? FirstConversation, DateTimeOffset? LastConversation, DateTimeOffset? FirstAppointment,
    Guid? QuoteId, string? QuoteCode, string? QuoteStatus, int? Quotes, int? Approved, decimal? ApprovedValue, decimal? Billed)
{
    public bool Converted => Stage is PestCommercial.InContracting or PestCommercial.Contracted;
}
public sealed record PestOriginTally(string Name, int Opportunities, decimal? Share, int Converted, decimal? ConversionRate,
    int? Quotes, int? Approved, decimal? ApprovalRate, decimal? ApprovedValue, decimal? Billed);
public sealed record PestOriginReport(string Company, string Branch, PestOriginFilter Filter, bool Finance, PestOriginTally Totals,
    IReadOnlyList<PestOriginWeek> Weeks, IReadOnlyList<PestOriginTally> Origins, IReadOnlyList<PestOriginLine> Rows, int Page, bool HasNext);

public sealed partial class PestReports
{
    public const string OriginPath = "/relatorios/origens";
    public const string OriginTitle = "Origens comerciais";
    public bool MayReadOrigins => product.Slug == "dedetizacao" && CanReadOrigins(access.Unit);
    public static bool CanReadOrigins(AllowedUnit unit) => unit.Administrator && unit.Can(Permission.Operations) && unit.Can(Permission.Reports);

    public async Task<PestOriginReport> ReadOriginsAsync(PestOriginFilter input, int? page, bool export, CancellationToken ct)
    {
        Require();
        commercial.Require();
        var filter = NormalizeOriginFilter(input);
        var query = commercial.OpportunityViews();
        if (filter.Origin is { Length: > 0 } origin) query = origin == UnknownOrigin
            ? query.Where(item => item.Record.Origin == "") : query.Where(item => item.Record.Origin == origin);
        if (!filter.All)
        {
            var start = ClimateAgenda.At(filter.From!.Value, TimeOnly.MinValue);
            var limit = ClimateAgenda.At(filter.To!.Value.AddDays(1), TimeOnly.MinValue);
            query = query.Where(item => item.Record.Created >= start && item.Record.Created < limit);
        }
        var opportunities = await ReadRowsAsync(query.OrderByDescending(item => item.Record.Created).ThenByDescending(item => item.Record.Number), ct);
        var placeIds = opportunities.Select(item => item.Record.PlaceId).OfType<Guid>().Distinct().ToArray();
        var places = placeIds.Length == 0 ? [] : await Local(db.PestServicePlaces).Where(row => placeIds.Contains(row.Id))
            .Select(row => new { row.Id, row.City, row.State }).ToArrayAsync(ct);
        var byPlace = places.ToDictionary(row => row.Id);
        var matched = opportunities.Where(row =>
        {
            var place = row.Record.PlaceId is Guid key ? byPlace.GetValueOrDefault(key) : null;
            return OriginMatches(row, place?.City, filter.Search);
        }).ToArray();
        var ids = matched.Select(row => row.Record.Id).ToArray();
        var activity = await OriginActivityAsync(ids, ct);
        var rows = matched.Select(item =>
        {
            var lead = item.Record;
            var place = lead.PlaceId is Guid key ? byPlace.GetValueOrDefault(key) : null;
            var calls = activity.Conversations.GetValueOrDefault(lead.Id);
            var quote = activity.LatestQuote.GetValueOrDefault(lead.Id);
            var totals = activity.Quotes.GetValueOrDefault(lead.Id);
            return new PestOriginLine(lead.Id, item.Code, ClimateAgenda.LocalDay(lead.Created), lead.Client, lead.Contact, lead.Phone,
                place?.City, place?.State, lead.Origin.Length == 0 ? UnknownOrigin : lead.Origin, item.Status,
                calls?.First, calls?.Last, activity.FirstAppointment.GetValueOrDefault(lead.Id), quote?.Id,
                quote is null ? null : RecordCode.Format(quote.Number, PestCommercial.QuotePrefix), quote?.Status,
                CanReadFinance ? totals?.Count ?? 0 : null, CanReadFinance ? totals?.Approved ?? 0 : null,
                CanReadFinance ? totals?.Value ?? 0 : null, CanReadFinance ? activity.Billed.GetValueOrDefault(lead.Id) : null);
        }).ToArray();
        var total = Tally("Total", rows, rows.Length);
        var origins = rows.GroupBy(row => row.Origin, LocationComparer).Select(group => Tally(group.Key, group.ToArray(), rows.Length))
            .OrderByDescending(row => row.Opportunities).ThenBy(row => row.Name, LocationComparer).ToArray();
        var weeks = rows.GroupBy(row => row.Day.AddDays(-(((int)row.Day.DayOfWeek + 6) % 7))).OrderBy(group => group.Key)
            .Select(group => new PestOriginWeek(group.Key, group.Count(), group.Count(row => row.Converted))).ToArray();
        var index = Math.Clamp(page ?? 1, 1, 10000);
        audit.Log(Guid.Empty, export ? "dedet.origens_exportar" : "dedet.origens_consultar");
        await db.SaveChangesAsync(ct);
        return new(access.Unit.Company, access.Unit.Branch, filter, CanReadFinance, total, weeks, origins,
            export ? rows : rows.Skip((index - 1) * PageSize).Take(PageSize).ToArray(), index, !export && rows.Length > index * PageSize);
    }

    private sealed record ConversationRange(DateTimeOffset First, DateTimeOffset Last);
    private sealed record OriginQuote(Guid Opportunity, Guid Id, ushort Number, string Status, Guid? Order, decimal? Amount);
    private sealed record OriginQuoteTotals(int Count, int Approved, decimal Value);
    private sealed record OriginActivity(Dictionary<Guid, ConversationRange> Conversations, Dictionary<Guid, OriginQuote> LatestQuote,
        Dictionary<Guid, OriginQuoteTotals> Quotes, Dictionary<Guid, DateTimeOffset?> FirstAppointment, Dictionary<Guid, decimal> Billed);

    private async Task<OriginActivity> OriginActivityAsync(Guid[] ids, CancellationToken ct)
    {
        if (ids.Length == 0) return new([], [], [], [], []);
        var calls = await Local(db.PestConversations).Where(row => ids.Contains(row.OpportunityId) && row.Archived == null)
            .GroupBy(row => row.OpportunityId).Select(group => new
            {
                Id = group.Key, First = group.Min(row => row.Occurred), Last = group.Max(row => row.Occurred)
            }).ToDictionaryAsync(row => row.Id, row => new ConversationRange(row.First, row.Last), ct);
        var quotes = await ReadRowsAsync(Quotes.Where(row => row.OpportunityId.HasValue && ids.Contains(row.OpportunityId.Value)
            && (CanReadFinance || row.OrderId.HasValue)).OrderBy(row => row.Number).Select(row =>
                new OriginQuote(row.OpportunityId!.Value, row.Id, row.Number, row.Status, row.OrderId, CanReadFinance ? row.Amount : null)), ct);
        var byOrder = quotes.Where(row => row.Order.HasValue).ToDictionary(row => row.Order!.Value, row => row.Opportunity);
        var orders = byOrder.Keys.ToArray();
        var visits = orders.Length == 0 ? [] : await Local(db.PestVisits)
            .Where(row => orders.Contains(row.OrderId) && row.Kind == PestVisits.Appointment && row.Cancelled == null)
            .GroupBy(row => row.OrderId).Select(group => new { Id = group.Key, First = group.Min(row => row.Starts) }).ToArrayAsync(ct);
        var first = visits.GroupBy(row => byOrder[row.Id]).ToDictionary(group => group.Key, group => (DateTimeOffset?)group.Min(row => row.First));
        if (!CanReadFinance) return new(calls, [], [], first, []);
        var byOpportunity = quotes.ToLookup(row => row.Opportunity);
        var latest = byOpportunity.ToDictionary(group => group.Key, group => group
            .OrderByDescending(row => row.Status is PestCommercial.Converted or PestCommercial.Approved or PestCommercial.Draft)
            .ThenByDescending(row => row.Number).First());
        var totals = byOpportunity.ToDictionary(group => group.Key, group =>
        {
            var approved = group.Where(row => row.Status is PestCommercial.Converted or PestCommercial.Approved).ToArray();
            return new OriginQuoteTotals(group.Count(), approved.Length, approved.Sum(row => row.Amount ?? 0));
        });
        return new(calls, latest, totals, first, await OriginBilledAsync(byOrder, orders, ct));
    }

    private async Task<Dictionary<Guid, decimal>> OriginBilledAsync(Dictionary<Guid, Guid> byOrder, Guid[] orders, CancellationToken ct)
    {
        if (orders.Length == 0) return [];
        var billed = from receipt in Local(db.WorkshopReceivables)
            join source in Local(db.PestReceivableOrigins) on receipt.Id equals source.ReceivableId into links
            from source in links.DefaultIfEmpty()
            where receipt.CancelledAt == null
            select new { Order = source == null ? receipt.OrderId : (Guid?)source.OrderId, receipt.Amount };
        var totals = await billed.Where(row => row.Order.HasValue && orders.Contains(row.Order.Value)).GroupBy(row => row.Order!.Value)
            .Select(group => new { Id = group.Key, Amount = group.Sum(row => row.Amount) }).ToArrayAsync(ct);
        return totals.GroupBy(row => byOrder[row.Id]).ToDictionary(group => group.Key, group => group.Sum(row => row.Amount));
    }

    private PestOriginTally Tally(string name, PestOriginLine[] rows, int all)
    {
        var converted = rows.Count(row => row.Converted);
        var quotes = rows.Sum(row => row.Quotes);
        var approved = rows.Sum(row => row.Approved);
        return new(name, rows.Length, Rate(rows.Length, all), converted, Rate(converted, rows.Length),
            CanReadFinance ? quotes : null, CanReadFinance ? approved : null, CanReadFinance ? Rate(approved ?? 0, quotes ?? 0) : null,
            CanReadFinance ? rows.Sum(row => row.ApprovedValue) : null, CanReadFinance ? rows.Sum(row => row.Billed) : null);
    }

    private static bool OriginMatches(PestOpportunityView item, string? city, string? term)
    {
        if (Matches(item.Record.Client, term) || Matches(item.Record.Contact, term) || Matches(city ?? "", term) || Matches(item.Code, term)) return true;
        return term is not null && term.All(ch => char.IsAsciiDigit(ch) || ch is '+' or '(' or ')' or '-' or '.' or ' ')
            && string.Concat(term.Where(char.IsAsciiDigit)) is { Length: > 0 } digits
            && (string.Concat((item.Record.Phone ?? "").Where(char.IsAsciiDigit)).Contains(digits, StringComparison.Ordinal)
                || string.Concat(item.Record.Contact.Where(char.IsAsciiDigit)).Contains(digits, StringComparison.Ordinal));
    }

    private static decimal? Rate(int value, int total) => total == 0 ? null : decimal.Round(100m * value / total, 2);

    private static PestOriginFilter NormalizeOriginFilter(PestOriginFilter input)
    {
        var to = input.To ?? PestMonitoring.Today;
        var from = input.From ?? new DateOnly(to.Year, to.Month, 1);
        if (!input.All && (from.Year < 2000 || to.Year > 2100 || to < from || to.DayNumber - from.DayNumber > 365))
            throw new InvalidData("Escolha um período válido de até 366 dias entre 2000 e 2100.");
        var origin = CompanyService.Text(input.Origin, "Origem", 80, false);
        if (origin.Length > 0 && origin != UnknownOrigin && !PestCommercial.Origins.Contains(origin))
            throw new InvalidData("Selecione uma origem válida.");
        return new(input.All ? null : from, input.All ? null : to, input.All, origin,
            CompanyService.Text(input.Search, "Busca", 150, false));
    }
}
