using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record SstCompanyDashboardFilter(string? EmployerGroup, Guid? Employer, Guid? Establishment,
    string? Period, DateOnly? From, DateOnly? Through, int? CatPage = null);

public sealed record SstCompanyCat(Guid Id, ushort Number, string Establishment, DateTimeOffset FirstAcceptance)
{
    public string Code => RecordCode.Format(Number, SstEsocialEvents.Prefix);
}

public sealed record SstCompanyHealth(SstAbsenceDashboard Absences, int AcceptedCats, IReadOnlyList<SstCompanyCat> Cats, bool HasNextCatPage,
    SstInssSummary Benefits);

public sealed record SstCompanyDashboardData(DateOnly From, DateOnly Through, string Period, int Establishments, int CurrentWorkers,
    IReadOnlyList<SstAccidentCount> Investigations, SstAccidentRates AccidentRates,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] SstCompanyHealth? Health,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] SstFapPanel? Fap);

public sealed class SstCompanyDashboard(TonniDb db, Access access, AccessService audit, SstAgenda agenda, SstCertificates certificates,
    SstAccidents accidents, SstFapRecords fap, SstInssBenefits benefits, SstExposureRecords exposure)
{
    public const string Path = "/painel-empregador";
    public const string Title = "Painel por empregador";

    public void Require()
    {
        if (db.ProductSlug != "sst") throw new MissingRecord();
        access.Require(Permission.Operations);
        access.Require(Permission.Reports);
    }

    public async Task<IReadOnlyList<SstEmployerSiteOption>> SitesAsync(CancellationToken ct)
    {
        Require();
        return (await agenda.SitesAsync(false, ct)).Select(site =>
            new SstEmployerSiteOption(site.Id, site.EmployerId, site.Employer, site.EmployerGroup, site.Establishment)).ToArray();
    }

    public async Task<SstCompanyDashboardData> ReadAsync(SstCompanyDashboardFilter filter, CancellationToken ct)
    {
        Require();
        var today = SstEsocialProfiles.Today;
        var period = string.IsNullOrEmpty(filter.Period) ? (filter.From.HasValue || filter.Through.HasValue ? "datas" : "doze") : filter.Period;
        var (start, end) = SstCertificates.ResolvePeriod(period, filter.From, filter.Through, today);
        var scopedSites = SstEmployerScope.Sites(db, access, filter.Employer, filter.EmployerGroup, filter.Establishment);
        var allSiteIds = scopedSites.Select(site => site.Id);
        var activeSiteIds = scopedSites.Where(site => site.Active
            && Local(db.ClientUnits).Any(unit => unit.Id == site.ClientUnitId && unit.Active)).Select(site => site.Id);
        var activeSites = await activeSiteIds.CountAsync(ct);
        var workers = await (from person in Local(db.SstWorkers)
                             join item in Local(db.Catalog) on person.Id equals item.Id
                             where item.Active && activeSiteIds.Contains(person.EstablishmentId)
                                 && (person.AdmittedOn == null || person.AdmittedOn <= today)
                             select person.Id).CountAsync(ct);
        var investigations = await accidents.TotalsAsync(filter.Establishment, start, end, ct, filter.Employer, filter.EmployerGroup);
        SstCompanyHealth? health = null;
        if (access.Unit.Can(Permission.Clinical))
        {
            var absences = await certificates.DashboardAsync(new(Employer: filter.Employer, Site: filter.Establishment,
                From: start, To: end, EmployerGroup: filter.EmployerGroup), "datas", false, ct);
            var (totalCats, cats, hasNext) = await CatsAsync(allSiteIds, start, end, filter.CatPage ?? 1, ct);
            var benefitTotals = await benefits.ReportAsync(new(filter.EmployerGroup, filter.Employer, filter.Establishment,
                From: start, To: end), ct);
            health = new(absences with { Ranking = absences.Ranking.Take(10).ToArray() }, totalCats, cats, hasNext, benefitTotals);
        }

        SstFapPanel? fapPanel = null;
        if (fap.MayRead)
        {
            var selected = filter.Establishment.HasValue && await scopedSites.AnyAsync(ct);
            var rates = selected ? await fap.PanelRowsAsync(filter.Establishment!.Value, start.Year, end.Year, ct) : [];
            fapPanel = new(selected, rates);
        }
        var accidentRates = await exposure.CalculateAsync(scopedSites, activeSiteIds, filter.Establishment, start, end, ct);
        audit.Log(access.BranchId, "sst.painel_empregador");
        await db.SaveChangesAsync(ct);
        return new(start, end, period, activeSites, workers, investigations, accidentRates, health, fapPanel);
    }

    private async Task<(int Total, IReadOnlyList<SstCompanyCat> Rows, bool HasNext)> CatsAsync(IQueryable<Guid> sites,
        DateOnly start, DateOnly end, int page, CancellationToken ct)
    {
        const int pageSize = 25;
        var firstInstant = SstAccidents.StartOfDay(start);
        var afterLastInstant = SstAccidents.StartOfDay(end.AddDays(1));
        var receipts = Local(db.SstEsocialEventRevisions)
            .Where(row => row.Status == SstEsocialEvents.Accepted && row.Receipt != "")
            .GroupBy(row => row.EventId)
            .Select(group => new { EventId = group.Key, FirstAccepted = group.Min(row => row.Updated) });
        var productionCats = SstEsocialEvents.VisibleEvents(db, access).AsNoTracking()
            .Where(item => item.Kind == SstEsocialSources.Accident && item.Environment == IntegrationCatalog.Production);
        var accepted = from entry in productionCats
                       join origin in Local(db.SstAccidents) on entry.SourceId equals origin.Id
                       join receipt in receipts on entry.Id equals receipt.EventId
                       where sites.Contains(origin.EstablishmentId) && receipt.FirstAccepted >= firstInstant && receipt.FirstAccepted < afterLastInstant
                       select new { entry.Id, entry.SequenceNumber, origin.Establishment, receipt.FirstAccepted };
        var total = await accepted.CountAsync(ct);
        var rows = await accepted.OrderByDescending(row => row.FirstAccepted).ThenByDescending(row => row.SequenceNumber)
            .Skip((Math.Clamp(page, 1, 10000) - 1) * pageSize).Take(pageSize + 1)
            .Select(row => new SstCompanyCat(row.Id, row.SequenceNumber, row.Establishment, row.FirstAccepted)).ToArrayAsync(ct);
        return (total, rows.Take(pageSize).ToArray(), rows.Length > pageSize);
    }

    private IQueryable<T> Local<T>(IQueryable<T> rows) where T : class, IBranchRecord =>
        SstEsocialProfiles.Scope(rows.AsNoTracking(), access.CompanyId, access.BranchId);
}
