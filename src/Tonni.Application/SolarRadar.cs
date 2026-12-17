using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record SolarRadarFilter(string? State = null, string? Origin = null, Guid? Responsible = null, DateOnly? From = null, DateOnly? Through = null);
public sealed record SolarRadarRow(Guid Id, string Code, DateOnly Day, string Title, string Client, string State, string Origin, string Responsible,
    bool HasProposal, decimal? NegotiationAmount, string? AmountSource);
public sealed record SolarRadarGroup(string Name, int Opportunities, int Proposals, decimal? NegotiationAmount);
public sealed record SolarRadarReport(SolarRadarFilter Filter, string Company, string Branch, bool Finance, int Count, int Proposals,
    int NegotiationCount, int? PricedNegotiations, decimal? NegotiationAmount, IReadOnlyList<SolarRadarGroup> ByState,
    IReadOnlyList<SolarRadarGroup> ByOrigin, IReadOnlyList<SolarRadarRow> Rows, int Page, bool More);

public sealed partial class SolarSales
{
    public const string RadarTitle = "Radar e relatórios comerciais";
    public const string NoOrigin = "Sem origem";
    public static bool CanReadRadar(AllowedUnit unit) => unit.Can(Permission.Operations) && unit.Can(Permission.Reports);
    public bool ShowRadar => product.Slug == "energia-solar" && CanReadRadar(access.Unit) && access.SolarModuleEnabled(SolarPlanModules.Radar);

    private void RequireRadar()
    {
        Require();
        access.Require(Permission.Reports);
        SolarPlanModules.Require(access, SolarPlanModules.Radar);
    }

    public async Task<IReadOnlyList<SolarResponsible>> RadarPeopleAsync(CancellationToken ct)
    {
        RequireRadar();
        if (!Administrator) return [new(Actor, access.User.Name)];
        var names = await (from row in Visible.AsNoTracking()
                           join person in db.Accounts.AsNoTracking() on row.ResponsibleId equals person.Id
                           select new { person.Id, person.Name }).Distinct().OrderBy(row => row.Name).ThenBy(row => row.Id).ToListAsync(ct);
        return names.Select(row => new SolarResponsible(row.Id, row.Name)).ToArray();
    }

    public async Task<SolarRadarReport> ReadRadarAsync(SolarRadarFilter filter, int page, bool export, CancellationToken ct)
    {
        RequireRadar();
        var state = string.IsNullOrEmpty(filter.State) ? null : filter.State;
        var origin = string.IsNullOrEmpty(filter.Origin) ? null : filter.Origin;
        if (state is not null && !States.Contains(state) || origin is not (null or NoOrigin) && !Origins.Contains(origin)
            || filter.Responsible == Guid.Empty)
            throw new InvalidData("Confira a etapa, a origem e o responsável selecionados.");
        if (!Administrator && filter.Responsible.HasValue && filter.Responsible != Actor) throw new AccessDenied();
        var through = filter.Through ?? Today;
        var from = filter.From ?? new DateOnly(through.Year, through.Month, 1);
        if (from.Year < 2000 || through.Year > 2100 || from > through) throw new InvalidData("Informe um período válido para o cadastro das oportunidades.");
        var offset = SolarEngineering.BrazilianOffset;
        var start = new DateTimeOffset(from.ToDateTime(TimeOnly.MinValue), offset).ToUniversalTime();
        var end = new DateTimeOffset(through.AddDays(1).ToDateTime(TimeOnly.MinValue), offset).ToUniversalTime();
        var opportunities = Opportunities(new(State: state, Origin: origin, Responsible: filter.Responsible))
            .Where(row => row.Created >= start && row.Created < end);
        if (origin == NoOrigin) opportunities = opportunities.Where(row => row.Origin == "");
        var events = Local(db.SolarOpportunityEvents).AsNoTracking().Where(row => row.State == Proposal);
        var workEvents = Local(db.WorkEvents).AsNoTracking().Where(row => row.Stage == "propostas" && !row.Held);
        var revisedProposals = Local(db.SolarProposalRevisions).AsNoTracking().Where(row => row.RegisteredEventId != null && row.PublishedAt != null);
        var finance = Finance;
        var source = await opportunities.OrderByDescending(row => row.Created).ThenByDescending(row => row.Number)
            .Select(row => new
            {
                row.Id, row.Number, row.Created, row.Title, row.Client, row.State, row.Origin, row.ResponsibleName,
                HasProposal = events.Any(change => change.OpportunityId == row.Id) || workEvents.Any(evt => evt.OrderId == row.Order),
                Estimate = finance && row.State == Negotiating ? row.Estimate : null,
                ProposalAmount = finance && row.State == Negotiating && row.Order.HasValue
                    ? revisedProposals.Where(revision => revision.OrderId == row.Order).OrderByDescending(revision => revision.Number)
                        .Select(revision => (decimal?)revision.Total).FirstOrDefault() : null
            }).ToListAsync(ct);
        var rows = source.Select(row => new SolarRadarRow(row.Id, RecordCode.Format(row.Number, "OP"), DateOnly.FromDateTime(row.Created.ToOffset(offset).Date),
            row.Title, row.Client, row.State, row.Origin.Length == 0 ? NoOrigin : row.Origin, row.ResponsibleName, row.HasProposal,
            row.ProposalAmount ?? row.Estimate, row.ProposalAmount.HasValue ? "Proposta registrada" : row.Estimate.HasValue ? "Estimativa do funil" : null)).ToArray();
        var stateOrder = States.ToArray();
        var byState = rows.GroupBy(row => row.State).OrderBy(group => Array.IndexOf(stateOrder, group.Key)).Select(Group).ToArray();
        var byOrigin = rows.GroupBy(row => row.Origin).OrderBy(group => group.Key, StringComparer.CurrentCultureIgnoreCase).Select(Group).ToArray();
        var index = Math.Clamp(page, 1, 3000);
        var shown = export ? rows : rows.Skip((index - 1) * PageSize).Take(PageSize).ToArray();
        audit.Log(Branch, export ? "solar.radar_exportar" : "solar.radar_consultar");
        await db.SaveChangesAsync(ct);
        return new(new(state, origin, filter.Responsible, from, through), access.Unit.Company, access.Unit.Branch, finance, rows.Length,
            rows.Count(row => row.HasProposal), rows.Count(row => row.State == Negotiating), finance ? rows.Count(row => row.NegotiationAmount.HasValue) : null,
            finance ? rows.Sum(row => row.NegotiationAmount) : null, byState, byOrigin, shown, index, !export && rows.Length > index * PageSize);

        SolarRadarGroup Group(IGrouping<string, SolarRadarRow> rows) => new(rows.Key, rows.Count(), rows.Count(row => row.HasProposal),
            finance ? rows.Sum(row => row.NegotiationAmount) : null);
    }
}
