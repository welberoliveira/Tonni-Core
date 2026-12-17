using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record SolarCommercialTotals(int Proposals, int NewClients, int Accepted, int Converted, decimal? ApprovedRevenue)
{
    public decimal? Conversion => Proposals == 0 ? null : decimal.Round(Converted * 100m / Proposals, 1);
    public decimal? MeanSale => ApprovedRevenue.HasValue && Accepted > 0 ? decimal.Round(ApprovedRevenue.Value / Accepted, 2) : null;
}
public sealed record SolarCommercialPipeline(int Negotiations, decimal? NegotiationAmount, int AwaitingResponse, int ExpiringSoon);
public sealed record SolarCommercialCount(string Name, int Count);
public sealed record SolarCommercialDay(DateOnly Day, int Proposals, int Approved, decimal? Revenue);
public sealed record SolarCommercialSeller(string Name, int Proposals, int Accepted, decimal? Revenue);
public sealed record SolarCommercialActivity(Guid Opportunity, string Title, string State, DateTimeOffset At);
public sealed record SolarCommercialDashboard(DateOnly From, DateOnly Through, DateOnly PreviousFrom, DateOnly PreviousThrough, string Scope,
    bool CanViewTeam, bool Finance, SolarCommercialTotals Period, SolarCommercialTotals Prior, SolarCommercialPipeline Pipeline,
    IReadOnlyList<SolarCommercialCount> ByState, IReadOnlyList<SolarCommercialCount> ByOrigin, IReadOnlyList<SolarCommercialCount> ByProposalStatus,
    IReadOnlyList<SolarCommercialDay> Days, IReadOnlyList<SolarCommercialSeller> Sellers, IReadOnlyList<SolarCommercialActivity> Activity);

public sealed partial class SolarSales
{
    private const string MyCommercialScope = "meus";
    private const string TeamCommercialScope = "equipe";

    private sealed record CommercialEvent(DateOnly Day, Guid Seller, string Name, bool Converted, decimal? Value);

    public async Task<SolarCommercialDashboard> CommercialDashboardAsync(string? period, string? requestedScope, CancellationToken ct)
    {
        RequireRadar();
        var scope = requestedScope ?? (Administrator ? TeamCommercialScope : MyCommercialScope);
        if (scope is not (MyCommercialScope or TeamCommercialScope)) throw new InvalidData("Escolha a visão Meus ou Equipe.");
        if (scope == TeamCommercialScope && !Administrator) throw new AccessDenied();
        var today = Today;
        var from = new DateOnly(today.Year, today.Month, 1);
        if (period is not null && (!DateOnly.TryParseExact(period + "-01", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out from)
            || from.Year < 2000 || from > today))
            throw new InvalidData("Informe um mês válido até a competência atual.");

        var monthEnd = from.AddMonths(1).AddDays(-1);
        var through = today < monthEnd ? today : monthEnd;
        var previous = from.AddMonths(-1);
        var previousThrough = monthEnd == through ? from.AddDays(-1) : previous.AddDays(Math.Min(through.Day, DateTime.DaysInMonth(previous.Year, previous.Month)) - 1);
        var currentStart = DashboardStart(from);
        var previousEnd = DashboardStart(previousThrough.AddDays(1));
        var start = DashboardStart(previous);
        var end = DashboardStart(through.AddDays(1));
        var finance = Finance;
        var leads = Visible.AsNoTracking();
        if (scope == MyCommercialScope) leads = leads.Where(row => row.ResponsibleId == Actor);
        var origins = await leads.Where(row => row.Created >= currentStart && row.Created < end)
            .GroupBy(row => new { row.State, row.Origin }).Select(group => new SolarCommercialLeadCounts
            { State = group.Key.State, Origin = group.Key.Origin, Count = group.Count() }).ToListAsync(ct);
        var firstContacts = from lead in leads
                            join consumer in Local(db.SolarConsumers).AsNoTracking() on lead.UnitId equals consumer.Id
                            join link in Local(db.ClientUnits).AsNoTracking() on consumer.ClientUnitId equals link.Id
                            group lead by link.ClientId into client
                            select client.Min(row => row.Created);
        var buyers = await firstContacts.Where(date => date >= start && date < end).ToArrayAsync(ct);

        var orders = from intake in Local(db.SolarOrderIntakes).AsNoTracking()
                     join lead in leads on intake.OpportunityId equals lead.Id
                     join order in Local(db.Orders).AsNoTracking() on intake.OrderId equals order.Id
                     join seller in db.Accounts.AsNoTracking() on lead.ResponsibleId equals seller.Id
                     where Administrator || order.AssignedId == Actor
                     select new CommercialOrder
                     { Id = order.Id, Seller = seller.Id, SellerName = seller.Name, State = lead.State, Archived = order.Archived };
        var proposals = Local(db.WorkEvents).AsNoTracking().Where(row => row.Stage == "propostas" && !row.Held);
        var approvals = Local(db.WorkEvents).AsNoTracking().Where(row => row.Stage == "aceite" && !row.Held);
        var revisions = Local(db.SolarProposalRevisions).AsNoTracking();
        var registered = await (from operation in orders
                                join offer in proposals on operation.Id equals offer.OrderId
                                where offer.Created >= start && offer.Created < end
                                    && !proposals.Any(older => older.OrderId == offer.OrderId && older.ResultVersion < offer.ResultVersion)
                                select new
                                {
                                    offer.Created, operation.Seller, operation.SellerName,
                                    Converted = approvals.Any(approved => approved.OrderId == offer.OrderId
                                        && approved.Created < (offer.Created >= currentStart ? end : previousEnd))
                                }).ToArrayAsync(ct);
        var accepted = await (from operation in orders
                              join approval in approvals on operation.Id equals approval.OrderId
                              where approval.Created >= start && approval.Created < end
                                  && !approvals.Any(older => older.OrderId == approval.OrderId && older.ResultVersion < approval.ResultVersion)
                              select new
                              {
                                  approval.Created, operation.Seller, operation.SellerName,
                                  Total = finance ? revisions.Where(row => row.OrderId == approval.OrderId && row.AcceptedEventId == approval.Id)
                                      .Select(row => (decimal?)row.Total).FirstOrDefault() : null,
                                  Legacy = finance ? proposals.Where(row => row.OrderId == approval.OrderId && row.ResultVersion < approval.ResultVersion)
                                      .OrderByDescending(row => row.ResultVersion).Select(row => row.Values).FirstOrDefault() : null
                              }).ToArrayAsync(ct);
        var pipeline = await (from operation in orders
                              where !operation.Archived && (operation.State == Proposal || operation.State == Negotiating)
                                  && proposals.Any(row => row.OrderId == operation.Id)
                              select new
                              {
                                  operation.State,
                                  Total = finance ? revisions.Where(row => row.OrderId == operation.Id && row.Active && row.RegisteredEventId != null)
                                      .OrderByDescending(row => row.Number).Select(row => (decimal?)row.Total).FirstOrDefault() : null,
                                  Until = revisions.Where(row => row.OrderId == operation.Id && row.Active && row.RegisteredEventId != null)
                                      .OrderByDescending(row => row.Number).Select(row => (DateOnly?)row.ValidUntil).FirstOrDefault(),
                                  Legacy = proposals.Where(row => row.OrderId == operation.Id).OrderByDescending(row => row.ResultVersion)
                                      .Select(row => row.Values).FirstOrDefault()
                              }).ToArrayAsync(ct);
        var statuses = await (from operation in orders
                              join revision in revisions on operation.Id equals revision.OrderId
                              where revision.PublishedAt >= currentStart && revision.PublishedAt < end
                              select new
                              {
                                  revision.Active, Accepted = revision.AcceptedEventId != null, revision.ValidUntil,
                                  Registered = revision.RegisteredEventId != null, operation.State,
                                  Replaced = revisions.Any(newer => newer.OrderId == operation.Id && newer.Active
                                      && newer.PublishedAt != null && newer.Number > revision.Number)
                              }).ToArrayAsync(ct);
        var activity = await (from lead in leads
                              join entry in Local(db.SolarOpportunityEvents).AsNoTracking() on lead.Id equals entry.OpportunityId
                              where entry.Created >= currentStart && entry.Created < end
                              orderby entry.Created descending, entry.Id descending
                              select new SolarCommercialActivity(lead.Id, lead.Title, entry.State, entry.Created)).Take(8).ToArrayAsync(ct);

        var offers = registered.Select(row => new CommercialEvent(DashboardDay(row.Created), row.Seller, row.SellerName, row.Converted, null)).ToArray();
        var won = accepted.Select(row => new CommercialEvent(DashboardDay(row.Created), row.Seller, row.SellerName,
            true, row.Total ?? DashboardAmount(row.Legacy))).ToArray();
        var currentOffers = offers.Where(row => row.Day >= from).ToArray();
        var currentWon = won.Where(row => row.Day >= from).ToArray();
        var previousTotals = Totals(offers.Where(row => row.Day <= previousThrough), won.Where(row => row.Day <= previousThrough),
            buyers.Count(date => DashboardDay(date) <= previousThrough));
        var currentTotals = Totals(currentOffers, currentWon, buyers.Count(date => date >= currentStart));
        var offeredByDay = currentOffers.ToLookup(row => row.Day);
        var soldByDay = currentWon.ToLookup(row => row.Day);
        var byDay = Enumerable.Range(0, through.DayNumber - from.DayNumber + 1).Select(index => from.AddDays(index))
            .Select(day => new SolarCommercialDay(day, offeredByDay[day].Count(), soldByDay[day].Count(),
                finance ? soldByDay[day].Sum(row => row.Value) : null)).ToArray();
        var offeredBySeller = currentOffers.ToLookup(row => row.Seller);
        var soldBySeller = currentWon.ToLookup(row => row.Seller);
        var ranking = currentOffers.Concat(currentWon).Select(row => (row.Seller, row.Name)).Distinct()
            .Select(seller => new SolarCommercialSeller(seller.Name, offeredBySeller[seller.Seller].Count(),
                soldBySeller[seller.Seller].Count(), finance ? soldBySeller[seller.Seller].Sum(row => row.Value) : null))
            .OrderByDescending(row => row.Accepted).ThenByDescending(row => row.Proposals).ThenBy(row => row.Name).Take(10).ToArray();
        var byState = States.Select(state => new SolarCommercialCount(state, origins.Where(row => row.State == state).Sum(row => row.Count))).ToArray();
        var byOrigin = origins.GroupBy(row => row.Origin.Length == 0 ? NoOrigin : row.Origin)
            .Select(group => new SolarCommercialCount(group.Key, group.Sum(row => row.Count))).OrderByDescending(row => row.Count).ThenBy(row => row.Name).ToArray();
        var byStatus = statuses.GroupBy(row => !row.Active ? "Arquivada" : row.Accepted ? "Aceita"
                : row.Replaced ? "Substituída" : row.State == Lost ? "Perdida" : row.ValidUntil < today ? "Validade encerrada"
                : row.Registered ? "Registrada" : "Publicada")
            .Select(group => new SolarCommercialCount(group.Key, group.Count())).OrderByDescending(row => row.Count).ThenBy(row => row.Name).ToArray();
        var open = pipeline.Select(row => new { row.State, Amount = finance ? row.Total ?? DashboardAmount(row.Legacy) : null,
            Until = row.Until ?? DashboardValidity(row.Legacy) }).Where(row => !row.Until.HasValue || row.Until >= today).ToArray();
        var negotiated = open.Where(row => row.State == Negotiating).ToArray();
        var summary = new SolarCommercialPipeline(negotiated.Length, finance ? negotiated.Sum(row => row.Amount) : null,
            open.Count(row => row.State == Proposal), open.Count(row => row.Until <= today.AddDays(7)));

        audit.Log(Branch, "solar.painel_comercial_consultar");
        await db.SaveChangesAsync(ct);
        return new(from, through, previous, previousThrough, scope, Administrator, finance, currentTotals, previousTotals, summary,
            byState, byOrigin, byStatus, byDay, ranking, activity);

        SolarCommercialTotals Totals(IEnumerable<CommercialEvent> quoted, IEnumerable<CommercialEvent> confirmed, int newBuyers)
        {
            var offer = quoted.ToArray();
            var approvalsInPeriod = confirmed.ToArray();
            return new(offer.Length, newBuyers, approvalsInPeriod.Length, offer.Count(row => row.Converted),
                finance ? approvalsInPeriod.Sum(row => row.Value) : null);
        }
    }

    private sealed class SolarCommercialLeadCounts
    {
        public required string State { get; init; }
        public required string Origin { get; init; }
        public int Count { get; init; }
    }

    private sealed class CommercialOrder
    {
        public Guid Id { get; init; }
        public Guid Seller { get; init; }
        public required string SellerName { get; init; }
        public required string State { get; init; }
        public bool Archived { get; init; }
    }

    private static DateTimeOffset DashboardStart(DateOnly day) =>
        new DateTimeOffset(day.ToDateTime(TimeOnly.MinValue), SolarEngineering.BrazilianOffset).ToUniversalTime();
    private static DateOnly DashboardDay(DateTimeOffset time) => DateOnly.FromDateTime(time.ToOffset(SolarEngineering.BrazilianOffset).Date);

    private static decimal? DashboardAmount(string? values) => values is not null
        && WorkService.Parse(values).GetValueOrDefault("valor") is string raw
        && decimal.TryParse(raw.Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var amount) && amount >= 0
            ? amount : null;

    private static DateOnly? DashboardValidity(string? values) => values is not null
        && DateOnly.TryParseExact(WorkService.Parse(values).GetValueOrDefault("validade"), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day)
            ? day : null;
}
