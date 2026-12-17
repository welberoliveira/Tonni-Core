using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record SecurityTimelineRow(DateTimeOffset Date, string Action, Guid? OccurrenceId, ushort? Sequence, string Site, string? System,
    Guid? OrderId, string Status, string? Actor, Guid? VisitId, string? VisitKind, Guid? AssetId, string? Asset, string? AssetSerial)
{
    public string? Number => Sequence is { } number ? RecordCode.Format(number, "OC") : null;
}
public sealed record SecurityPerformanceRow(Guid SiteId, string Site, string Technician, int Occurrences, int Open, int Resolved, int WithinDeadline,
    int ResolvedWithDeadline, int Visits, double? AverageMinutes, int Reopened);

public sealed class SecurityAnalytics(TonniDb db, Access access, AccessService audit, Product product, SecurityOperations security)
{
    private static readonly TimeZoneInfo SaoPaulo = TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo");

    private sealed record TimelineEntry
    {
        public Guid EventId { get; init; }
        public DateTimeOffset Date { get; init; }
        public string Action { get; init; } = "";
        public Guid? OccurrenceId { get; init; }
        public ushort? Sequence { get; init; }
        public string Site { get; init; } = "";
        public string? System { get; init; }
        public Guid? OrderId { get; init; }
        public string Status { get; init; } = "";
        public string? Actor { get; init; }
        public Guid? VisitId { get; init; }
        public string? VisitKind { get; init; }
        public Guid? AssetId { get; init; }
        public string? Asset { get; init; }
        public string? AssetSerial { get; init; }
    }

    public async Task<IReadOnlyList<SecurityTimelineRow>> HistoryAsync(Guid? site, Guid? system, DateOnly from, DateOnly to, int offset,
        int count, CancellationToken ct, string? type = null, Guid? asset = null)
    {
        security.Require();
        var (start, end) = Range(from, to);
        var kind = asset.HasValue && string.IsNullOrEmpty(type) ? "todos" : type;
        var query = kind switch
        {
            null or "" or "ocorrencias" => OccurrenceHistory(site, system, asset),
            "visitas" => VisitHistory(site, system, asset),
            "todos" => OccurrenceHistory(site, system, asset).Concat(VisitHistory(site, system, asset)),
            _ => throw new InvalidData("Selecione um tipo de evento válido.")
        };
        var entries = await query.Where(row => row.Date >= start && row.Date < end)
            .OrderByDescending(row => row.Date).ThenBy(row => row.EventId).ThenBy(row => row.Action)
            .Skip(offset).Take(count).ToListAsync(ct);
        audit.Log(asset ?? system ?? site ?? Guid.Empty, "seguranca.historico_consultar");
        await db.SaveChangesAsync(ct);
        return entries.Select(row => new SecurityTimelineRow(row.Date, row.Action, row.OccurrenceId, row.Sequence, row.Site,
            row.System, row.OrderId, row.Status, row.Actor, row.VisitId, row.VisitKind, row.AssetId, row.Asset, row.AssetSerial)).ToArray();
    }

    private IQueryable<TimelineEntry> OccurrenceHistory(Guid? site, Guid? system, Guid? assetId)
    {
        var occurrences = Cases(access.BranchId);
        var reopenings = db.SecurityReopenings.AsNoTracking().Where(row => row.CompanyId == access.CompanyId && row.BranchId == access.BranchId);
        if (site.HasValue) occurrences = occurrences.Where(row => row.SiteId == site);
        if (system.HasValue) occurrences = occurrences.Where(row => row.SystemId == system);
        if (assetId.HasValue) occurrences = occurrences.Where(row => row.AssetId == assetId);
        return from occurrence in occurrences
               join siteRow in db.SecuritySites.AsNoTracking() on occurrence.SiteId equals siteRow.Id
               join installation in db.SecuritySystems.AsNoTracking() on occurrence.SystemId equals installation.Id into systems
               from installation in systems.DefaultIfEmpty()
               join asset in db.SecurityAssets.AsNoTracking() on occurrence.AssetId equals asset.Id into equipment
               from asset in equipment.DefaultIfEmpty()
               join action in db.SecurityActions.AsNoTracking() on occurrence.Id equals action.OccurrenceId
               join actor in db.Accounts.AsNoTracking() on action.ActorId equals actor.Id into creators
               from actor in creators.DefaultIfEmpty()
               let previousVersion = reopenings.Where(row => row.OccurrenceId == occurrence.Id && row.OccurrenceVersion >= action.OccurrenceVersion)
                   .Min(row => (int?)row.OccurrenceVersion)
               let orderId = previousVersion.HasValue
                   ? reopenings.Where(row => row.OccurrenceId == occurrence.Id && row.OccurrenceVersion == previousVersion)
                       .Select(row => row.OrderId).FirstOrDefault()
                   : occurrence.OrderId
               join order in VisibleOrders() on orderId equals order.Id into orders
               from order in orders.DefaultIfEmpty()
               where action.CompanyId == access.CompanyId && action.BranchId == access.BranchId
               select new TimelineEntry
               {
                   EventId = action.Id, Date = action.Created, Action = action.Action, OccurrenceId = occurrence.Id,
                   Sequence = occurrence.SequenceNumber, Site = siteRow.Name, System = installation == null ? null : installation.Name,
                   OrderId = order == null ? null : order.Id, Status = occurrence.Status, Actor = actor == null ? null : actor.Name,
                   VisitId = null, VisitKind = null, AssetId = occurrence.AssetId, Asset = asset == null ? null : asset.Name,
                   AssetSerial = asset == null ? null : asset.Serial
               };
    }

    private IQueryable<TimelineEntry> VisitHistory(Guid? site, Guid? system, Guid? assetId)
    {
        var visits = SecurityScheduling.VisibleVisits(db, access).AsNoTracking();
        if (site.HasValue) visits = visits.Where(row => row.SiteId == site);
        if (system.HasValue) visits = visits.Where(row => row.SystemId == system);
        if (assetId.HasValue) visits = visits.Where(row => row.AssetId == assetId);
        var linked = from visit in visits
                     join siteRow in db.SecuritySites.AsNoTracking() on visit.SiteId equals siteRow.Id
                     join installation in db.SecuritySystems.AsNoTracking() on visit.SystemId equals installation.Id into systems
                     from installation in systems.DefaultIfEmpty()
                     join asset in db.SecurityAssets.AsNoTracking() on visit.AssetId equals asset.Id into equipment
                     from asset in equipment.DefaultIfEmpty()
                     join technician in db.Accounts.AsNoTracking() on visit.TechnicianId equals technician.Id into people
                     from technician in people.DefaultIfEmpty()
                     join order in VisibleOrders() on visit.OrderId equals order.Id into orders
                     from order in orders.DefaultIfEmpty()
                     where visit.OrderId == null || order != null
                     select new
                     {
                         visit.Id, visit.Kind, visit.Starts, visit.Cancelled, visit.OrderId, Site = siteRow.Name,
                         visit.AssetId, Asset = asset == null ? null : asset.Name, AssetSerial = asset == null ? null : asset.Serial,
                         System = installation == null ? null : installation.Name, Actor = technician == null ? null : technician.Name,
                         Closed = order == null ? null : order.Closed,
                         Status = visit.Cancelled != null ? "Cancelada" : order != null && order.Closed != null ? "Concluída" :
                             order != null ? "Em atendimento" : "Agendada"
                     };
        var moments = linked.Select(row => new { Row = row, Date = row.Starts, Action = "Visita programada" })
            .Concat(linked.Where(row => row.Cancelled != null)
                .Select(row => new { Row = row, Date = row.Cancelled!.Value, Action = "Visita cancelada" }))
            .Concat(linked.Where(row => row.Closed != null)
                .Select(row => new { Row = row, Date = row.Closed!.Value, Action = "Visita concluída" }));
        return moments.Select(entry => new TimelineEntry
        {
            EventId = entry.Row.Id, Date = entry.Date, Action = entry.Action, OccurrenceId = null, Sequence = null,
            Site = entry.Row.Site, System = entry.Row.System, OrderId = entry.Row.OrderId, Status = entry.Row.Status, Actor = entry.Row.Actor,
            VisitId = entry.Row.Id, VisitKind = entry.Row.Kind, AssetId = entry.Row.AssetId, Asset = entry.Row.Asset, AssetSerial = entry.Row.AssetSerial
        });
    }

    private IQueryable<WorkOrder> VisibleOrders() => db.Orders.AsNoTracking().Where(row => row.CompanyId == access.CompanyId
        && row.BranchId == access.BranchId && (access.Unit.Administrator || row.AssignedId == access.User.Id));

    public async Task<IReadOnlyList<SecurityOption>> SiteOptionsAsync(CancellationToken ct)
    {
        security.Require();
        return await db.SecuritySites.AsNoTracking().Where(row => row.CompanyId == access.CompanyId && row.BranchId == access.BranchId)
            .OrderBy(row => row.Name).Select(row => new SecurityOption(row.Id, row.Name + (row.Active ? "" : " (arquivada)"), null)).ToListAsync(ct);
    }

    public async Task<IReadOnlyList<SecurityOption>> SystemOptionsAsync(CancellationToken ct)
    {
        security.Require();
        return await db.SecuritySystems.AsNoTracking().Where(row => row.CompanyId == access.CompanyId && row.BranchId == access.BranchId)
            .OrderBy(row => row.Name).Select(row => new SecurityOption(row.Id, row.Name + (row.Active ? "" : " (arquivado)"), row.SiteId)).ToListAsync(ct);
    }

    public IReadOnlyList<AllowedUnit> ReportBranches()
    {
        if (product.Slug != "seguranca") throw new MissingRecord();
        access.Require(Permission.Reports);
        if (!access.Unit.Administrator) return [access.Unit];
        return access.Units.Where(unit => unit.CompanyId == access.CompanyId && unit.Administrator && unit.Can(Permission.Reports)).ToArray();
    }

    public async Task<IReadOnlyList<SecurityOption>> ReportTechniciansAsync(Guid branch, CancellationToken ct)
    {
        CheckBranch(branch);
        var people = from occurrence in Cases(branch)
                     join account in db.Accounts.AsNoTracking() on occurrence.AssigneeId equals account.Id
                     select new { account.Id, account.Name };
        return await people.Distinct().OrderBy(row => row.Name).Select(row => new SecurityOption(row.Id, row.Name, null)).ToListAsync(ct);
    }

    public async Task<IReadOnlyList<SecurityOption>> ReportSitesAsync(Guid branch, CancellationToken ct)
    {
        CheckBranch(branch);
        var sites = from site in db.SecuritySites.AsNoTracking()
                    join local in db.ClientUnits.AsNoTracking() on site.ClientUnitId equals local.Id
                    join client in db.Clients.AsNoTracking() on local.ClientId equals client.Id
                    where site.CompanyId == access.CompanyId && site.BranchId == branch
                    select new { site.Id, site.Name, Client = client.Name };
        if (!access.Unit.Administrator)
        {
            var assigned = Cases(branch);
            sites = sites.Where(site => assigned.Any(item => item.SiteId == site.Id));
        }
        return await sites.OrderBy(row => row.Name).ThenBy(row => row.Client)
            .Select(row => new SecurityOption(row.Id, row.Name + " · " + row.Client, null)).ToListAsync(ct);
    }

    public async Task<IReadOnlyList<SecurityPerformanceRow>> PerformanceAsync(Guid branch, Guid? siteId, Guid? technician, string? category,
        DateOnly from, DateOnly to, bool export, CancellationToken ct)
    {
        CheckBranch(branch);
        var (start, end) = Range(from, to);
        var occurrences = Cases(branch);
        var reopenings = db.SecurityReopenings.Where(row => row.CompanyId == access.CompanyId && row.BranchId == branch);
        if (siteId.HasValue) occurrences = occurrences.Where(row => row.SiteId == siteId);
        if (technician.HasValue) occurrences = occurrences.Where(row => row.AssigneeId == technician);
        if (!string.IsNullOrWhiteSpace(category))
        {
            if (!SecurityOperations.Categories.Contains(category)) throw new InvalidData("Selecione uma categoria válida.");
            occurrences = occurrences.Where(row => row.Category == category);
        }
        var query = from occurrence in occurrences
                    join site in db.SecuritySites.AsNoTracking() on occurrence.SiteId equals site.Id
                    join account in db.Accounts.AsNoTracking() on occurrence.AssigneeId equals account.Id into technicians
                    from account in technicians.DefaultIfEmpty()
                    let opened = occurrence.Occurred >= start && occurrence.Occurred < end
                    let reopened = reopenings.Any(row => row.OccurrenceId == occurrence.Id && row.Reopened >= start && row.Reopened < end)
                    where opened || reopened
                    let firstVisit = db.WorkEvents.Where(row => row.CompanyId == access.CompanyId && row.BranchId == branch
                        && (row.OrderId == occurrence.OrderId || reopenings.Any(history => history.OccurrenceId == occurrence.Id && history.OrderId == row.OrderId))
                        && row.Stage == "checklists" && !row.Held)
                        .OrderBy(row => row.Created).Select(row => (DateTimeOffset?)row.Created).FirstOrDefault()
                    select new { Site = site.Name, occurrence.SiteId, occurrence.AssigneeId, Technician = account == null ? null : account.Name,
                        occurrence.Occurred, occurrence.Due, occurrence.Resolved, Opened = opened, Reopened = reopened, FirstVisit = firstVisit };
        var cases = await query.ToListAsync(ct);
        var report = cases.GroupBy(row => new { row.SiteId, row.Site, row.AssigneeId, row.Technician }).Select(group =>
        {
            var opened = group.Where(row => row.Opened).ToArray();
            var completed = opened.Count(row => row.Resolved.HasValue);
            var closedWithDue = opened.Count(row => row.Resolved.HasValue && row.Due.HasValue);
            var onTime = opened.Count(row => row.Resolved.HasValue && row.Due.HasValue && row.Resolved.Value <= row.Due.Value);
            var elapsed = opened.Where(row => row.FirstVisit.HasValue && row.FirstVisit.Value >= row.Occurred)
                .Select(row => (row.FirstVisit!.Value - row.Occurred).TotalMinutes).ToArray();
            return new SecurityPerformanceRow(group.Key.SiteId, group.Key.Site, group.Key.Technician ?? "A definir", opened.Length, opened.Length - completed,
                completed, onTime, closedWithDue, elapsed.Length, elapsed.Length > 0 ? elapsed.Average() : null, group.Count(row => row.Reopened));
        }).OrderBy(row => row.Site).ThenBy(row => row.Technician).ToArray();
        audit.Log(Guid.Empty, export ? "seguranca.desempenho_exportar" : "seguranca.desempenho_consultar", branch: branch);
        await db.SaveChangesAsync(ct);
        return report;
    }

    private IQueryable<SecurityOccurrence> Cases(Guid branch) => db.SecurityOccurrences.AsNoTracking()
        .Where(row => row.CompanyId == access.CompanyId && row.BranchId == branch && (access.Unit.Administrator || row.AssigneeId == access.User.Id));

    private void CheckBranch(Guid branch)
    {
        if (!ReportBranches().Any(unit => unit.BranchId == branch)) throw new AccessDenied();
    }

    internal static (DateTimeOffset Start, DateTimeOffset End) Range(DateOnly from, DateOnly to)
    {
        if (from.Year < 2000 || to.Year > 2100 || from > to || to.DayNumber - from.DayNumber > 365)
            throw new InvalidData("Informe um período válido de até 366 dias.");
        DateTimeOffset At(DateOnly day) => TimeZoneInfo.ConvertTimeToUtc(day.ToDateTime(TimeOnly.MinValue), SaoPaulo);
        return (At(from), At(to.AddDays(1)));
    }
}
