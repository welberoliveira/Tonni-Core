using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record SstEsocialDashboardFilter(Guid? Project = null, Guid? Establishment = null, string? Search = null,
    string? Kind = null, string? Status = null, string? Environment = null, DateOnly? From = null, DateOnly? Through = null);
public sealed record SstEsocialDashboardCount(string Kind, string Status, int Count);
public sealed record SstEsocialDashboardItem(Guid Id, ushort Number, string Employer, string Kind, string Environment, string Status,
    DateTimeOffset Created)
{
    public string Code => RecordCode.Format(Number, SstEsocialEvents.Prefix);
}
public sealed record SstEsocialDashboardResult(DateOnly From, DateOnly Through, IReadOnlyList<SstEsocialDashboardCount> Counts,
    IReadOnlyList<SstEsocialDashboardItem> Rows, bool More, string? ProjectLabel, string? EstablishmentLabel);
public sealed record SstEsocialDashboardChoices(IReadOnlyList<SstChoice> Projects, IReadOnlyList<SstChoice> Establishments);

public sealed partial class SstEsocialEvents
{
    public const string DashboardPath = "/eventos-esocial/painel";
    public const string DashboardTitle = "Painel do eSocial";

    public async Task<SstEsocialDashboardChoices> DashboardChoicesAsync(CancellationToken ct)
    {
        Require();
        var employers = SstEsocialProfiles.Employers(db, Company, Branch);
        var projects = await (from project in Local(db.SstProjects).AsNoTracking()
                              join employer in employers on project.ClientUnitId equals employer.Id
                              orderby project.Name, employer.Name, project.Id
                              select new SstChoice(project.Id, project.Name + " · " + employer.Name, project.EstablishmentId)).ToArrayAsync(ct);
        var sites = await (from site in Local(db.SstEstablishments).AsNoTracking()
                           join employer in employers on site.ClientUnitId equals employer.Id
                           orderby site.Name, employer.Name, site.Id
                           select new SstChoice(site.Id, site.Name + " · " + employer.Name, site.Id)).ToArrayAsync(ct);
        return new(projects, sites);
    }

    public async Task<SstEsocialDashboardResult> DashboardAsync(SstEsocialDashboardFilter input, int page, bool export, CancellationToken ct)
    {
        Require();
        if (export) access.Require(Permission.Reports);
        var through = input.Through ?? SstEsocialProfiles.Today;
        var from = input.From ?? through.AddDays(-Math.Min(through.DayNumber, 29));
        if (through == DateOnly.MaxValue || from > through || from.Year < 1000)
            throw new InvalidData("Confira a data inicial e a data final do painel.");
        var term = CompanyService.Text(input.Search, "Busca", 150, false);
        if (!string.IsNullOrEmpty(input.Kind) && !SstEsocialSources.Kinds.ContainsKey(input.Kind)
            || !string.IsNullOrEmpty(input.Status) && !Statuses.Contains(input.Status)
            || !string.IsNullOrEmpty(input.Environment) && !SstEsocialProfiles.Environments.Contains(input.Environment))
            throw new InvalidData("Confira o tipo, a situação e o ambiente do evento.");

        var project = input.Project is Guid projectId
            ? await Local(db.SstProjects).AsNoTracking().SingleOrDefaultAsync(row => row.Id == projectId, ct) ?? throw new MissingRecord()
            : null;
        var site = input.Establishment is Guid siteId
            ? await Local(db.SstEstablishments).AsNoTracking().SingleOrDefaultAsync(row => row.Id == siteId, ct) ?? throw new MissingRecord()
            : null;
        var start = ClimateAgenda.At(from, TimeOnly.MinValue);
        var end = ClimateAgenda.At(through.AddDays(1), TimeOnly.MinValue);
        var events = FilterEvents(new(term, input.Kind, project?.ClientUnitId ?? site?.ClientUnitId, input.Environment,
            input.Status, IncludeInactive: true), false).Where(row => row.Created >= start && row.Created < end);
        if (project?.StartsOn is DateOnly startsOn)
        {
            var projectStart = ClimateAgenda.At(startsOn, TimeOnly.MinValue);
            events = events.Where(row => row.Created >= projectStart);
        }
        if (project?.EndsOn is DateOnly endsOn && endsOn != DateOnly.MaxValue)
        {
            var projectEnd = ClimateAgenda.At(endsOn.AddDays(1), TimeOnly.MinValue);
            events = events.Where(row => row.Created < projectEnd);
        }
        if (site is not null && project is not null && (site.ClientUnitId != project.ClientUnitId
            || project.EstablishmentId.HasValue && project.EstablishmentId != site.Id))
            events = events.Where(row => false);
        else if ((site?.Id ?? project?.EstablishmentId) is Guid establishment)
            events = AtEstablishment(events, establishment);

        var grouped = await events.GroupBy(row => new { row.Kind, row.Status })
            .Select(group => new { group.Key.Kind, group.Key.Status, Count = group.Count() }).ToArrayAsync(ct);
        var counts = grouped.OrderBy(row => row.Kind).ThenBy(row => row.Status)
            .Select(row => new SstEsocialDashboardCount(row.Kind, row.Status, row.Count)).ToArray();
        var items = export ? [] : await events.OrderByDescending(row => row.Created).ThenByDescending(row => row.SequenceNumber)
            .Skip((Math.Clamp(page, 1, 3000) - 1) * Size).Take(Size + 1)
            .Select(row => new SstEsocialDashboardItem(row.Id, row.SequenceNumber, row.Employer, row.Kind,
                row.Environment, row.Status, row.Created)).ToArrayAsync(ct);
        audit.Log(Branch, export ? "sst.esocial_painel_exportar" : "sst.esocial_painel_consultar");
        await db.SaveChangesAsync(ct);
        return new(from, through, counts, items.Take(Size).ToArray(), items.Length > Size, project?.Name, site?.Name);
    }

    private IQueryable<EventCandidate> AtEstablishment(IQueryable<EventCandidate> events, Guid site)
    {
        var accidents = Local(db.SstAccidents).AsNoTracking().Where(row => row.EstablishmentId == site);
        var exams = Local(db.SstExams).AsNoTracking().Where(row => row.EstablishmentId == site && row.OrderId != null);
        var certificates = Local(db.SstCertificates).AsNoTracking().Where(row => row.EstablishmentId == site);
        var reports = Local(db.SstTechnicalReports).AsNoTracking().Where(row => row.EstablishmentId == site);
        return events.Where(row =>
            row.Kind == SstEsocialSources.Accident && accidents.Any(origin => origin.Id == row.SourceId)
            || row.Kind == SstEsocialSources.Medical && exams.Any(origin => origin.OrderId == row.OrderId)
            || row.Kind == SstEsocialSources.Absence && certificates.Any(origin => origin.Id == row.SourceId)
            || row.Kind == SstEsocialSources.Exposure && reports.Any(origin => origin.Id == row.SourceId && origin.ClientUnitId == row.EmployerId));
    }
}
