using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record SstPcmsoNoticeInput(bool Enabled, TimeOnly? Time, string? Place, int Version = 0, bool? NotifyEmployer = null, string? EmployerEmail = null);
public sealed record SstPcmsoNoticeConfiguration(Guid SiteId, string Site, bool Enabled, TimeOnly? Time, string Place, int Version,
    bool NotifyEmployer, string? EmployerEmail);
public sealed record SstPcmsoConferenceFilter(Guid? Site = null, string? Status = null, bool Failed = false, int Page = 1, int NoticePage = 1);
public sealed record SstPcmsoDue(Guid Program, Guid Revision, ushort Protocol, string Procedure, DateOnly? Last, DateOnly? Due);
public sealed record SstPcmsoConferenceWorker(Guid Id, string Name, string Registration, Guid SiteId, string Site, string Status, SstPcmsoDue? Obligation);
public sealed record SstPcmsoConferenceUnit(Guid Id, string Site, string Employer, int Active, int Overdue, int Missing, int Soon, int Next,
    int NoRule, int Current, bool Automatic, bool EmployerAutomatic = false);
public sealed record SstPcmsoConferenceNotice(Guid? Exam, ushort? Number, string Worker, string Site, DateOnly ExamDay,
    DateTimeOffset Created, DateTimeOffset? Sent, string Status, string Recipient = "Trabalhador");
public sealed record SstPcmsoConference(DateOnly Date, IReadOnlyList<SstPcmsoConferenceUnit> Units, IReadOnlyList<SstPcmsoConferenceWorker> Workers,
    bool HasNext, IReadOnlyList<SstPcmsoConferenceNotice> Notices, int NoticeCount, int FailedCount, bool HasMoreNotices);

public sealed partial class SstPcmso
{
    public const string ConferencePath = "/pcmso/conferencia";
    public const string ConferenceOverdue = "Vencidos";
    public const string ConferenceMissing = "Sem registro";
    public const string ConferenceSoon = "Até 30 dias";
    public const string ConferenceNext = "31 a 60 dias";
    public const string ConferenceNoRule = "Sem regra";
    public const string ConferenceCurrent = "Em dia";
    public static IReadOnlyList<string> ConferenceStates { get; } =
        [ConferenceOverdue, ConferenceMissing, ConferenceSoon, ConferenceNext, ConferenceNoRule, ConferenceCurrent];
    public bool MayReadConference => MayManage && MayReport;

    private IQueryable<SstPcmsoNoticeSetting> NoticeSettings => Local(db.SstPcmsoNoticeSettings);

    private void RequireConference()
    {
        RequireManage();
        access.Require(Permission.Reports);
    }

    public async Task<SstPcmsoNoticeConfiguration> ReadNoticeSettingAsync(Guid site, CancellationToken ct)
    {
        RequireConference();
        var establishment = await structure.ActiveEstablishmentAsync(site, ct);
        var row = await NoticeSettings.AsNoTracking().SingleOrDefaultAsync(item => item.EstablishmentId == site, ct);
        if (row?.NotifyEmployer == true) await LogAsync(site, "sst.pcmso_convocacao_consultar", null, ct);
        return new(site, establishment.Name, row?.Enabled ?? false, row?.Time, row?.Place ?? "", row?.Version ?? 0,
            row?.NotifyEmployer ?? false, notices.EmployerAddress(row));
    }

    public async Task SaveNoticeSettingAsync(Guid site, SstPcmsoNoticeInput input, CancellationToken ct)
    {
        RequireConference();
        await LockAsync(ct);
        await structure.ActiveEstablishmentAsync(site, ct);
        var assignment = await NoticeSettings.SingleOrDefaultAsync(item => item.EstablishmentId == site, ct);
        if ((assignment?.Version ?? 0) != input.Version) throw new ConcurrentEdit();
        var notifyEmployer = input.NotifyEmployer ?? assignment?.NotifyEmployer ?? false;
        var priorAddress = notices.EmployerAddress(assignment);
        var address = notifyEmployer ? SstExamNotices.ValidEmployerAddress(input.EmployerEmail ?? priorAddress) : null;
        var logistics = input.Enabled || notifyEmployer
            ? SstExamNotices.Logistics(new(input.Time ?? assignment?.Time, input.Place ?? assignment?.Place))
            : new(assignment?.Time, assignment?.Place ?? "");
        if (assignment is null)
        {
            if (!input.Enabled && !notifyEmployer) return;
            assignment = new() { CompanyId = Company, BranchId = Branch, EstablishmentId = site };
            db.SstPcmsoNoticeSettings.Add(assignment);
        }
        else
        {
            if (assignment.Enabled == input.Enabled && assignment.NotifyEmployer == notifyEmployer &&
                assignment.Time == logistics.Time && assignment.Place == logistics.Place && address == priorAddress) return;
            assignment.Version++;
        }
        assignment.Enabled = input.Enabled;
        assignment.NotifyEmployer = notifyEmployer;
        assignment.Time = logistics.Time;
        assignment.Place = logistics.Place!;
        if (address != priorAddress)
            assignment.ProtectedEmployerEmail = address is null ? null : notices.ProtectEmployerAddress(site, address);
        await LogAsync(site, "sst.pcmso_convocacao_configurar", null, ct);
    }

    private Task<SstPcmsoNoticeInput?> AutomaticNoticeAsync(Guid site, CancellationToken ct) => NoticeSettings.AsNoTracking()
        .Where(row => row.EstablishmentId == site && (row.Enabled || row.NotifyEmployer))
        .Select(row => new SstPcmsoNoticeInput(row.Enabled, row.Time, row.Place, row.Version, row.NotifyEmployer, null)).SingleOrDefaultAsync(ct);

    public async Task<IReadOnlyList<SstPcmsoConferenceUnit>> ExportConferenceAsync(Guid? site, CancellationToken ct)
    {
        RequireConference();
        var data = await ConferenceRowsAsync(site, SstTrainings.Today, ct);
        await LogAsync(site ?? Branch, "sst.pcmso_conferencia_exportar", null, ct);
        return data.Units;
    }

    public async Task<SstPcmsoConference> ConferenceAsync(SstPcmsoConferenceFilter filter, CancellationToken ct)
    {
        RequireConference();
        if (!string.IsNullOrEmpty(filter.Status) && !ConferenceStates.Contains(filter.Status)) throw new InvalidData("Escolha uma situação de exame.");
        var today = SstTrainings.Today;
        var data = await ConferenceRowsAsync(filter.Site, today, ct);
        var workers = data.Workers.Where(row => string.IsNullOrEmpty(filter.Status) || row.Status == filter.Status)
            .Skip((Math.Clamp(filter.Page, 1, 10_000) - 1) * PageSize).Take(PageSize + 1).ToArray();
        var since = DateTimeOffset.UtcNow.AddDays(-30);
        var workerNotices = from notice in Local(db.SstExamNotices).AsNoTracking()
                            join exam in Local(db.SstExams).AsNoTracking() on notice.ExamId equals exam.Id
                            join job in Local(db.Jobs).AsNoTracking() on notice.JobId equals job.Id
                            where notice.Created >= since && job.Kind == SstExamNotices.JobKind
                               && (!filter.Site.HasValue || exam.EstablishmentId == filter.Site)
                            select new { notice.Id, Exam = (Guid?)exam.Id, SiteId = exam.EstablishmentId, notice.Day,
                                notice.Created, notice.Sent, job.Done, job.Failed };
        var employerNotices = from notice in Local(db.SstPcmsoEmployerNotices).AsNoTracking()
                              join job in Local(db.Jobs).AsNoTracking() on notice.JobId equals job.Id
                              where notice.Created >= since && job.Kind == SstExamNotices.EmployerJobKind
                                 && (!filter.Site.HasValue || notice.EstablishmentId == filter.Site)
                              select new { notice.Id, Exam = (Guid?)null, SiteId = notice.EstablishmentId, notice.Day,
                                  notice.Created, notice.Sent, job.Done, job.Failed };
        var history = workerNotices.Concat(employerNotices);
        var counts = await history.GroupBy(_ => 1).Select(rows => new { Total = rows.Count(), Failed = rows.Count(row => row.Failed != null) })
            .SingleOrDefaultAsync(ct);
        var page = await history.Where(row => !filter.Failed || row.Failed != null).OrderByDescending(row => row.Created)
            .ThenByDescending(row => row.Id).Skip((Math.Clamp(filter.NoticePage, 1, 10_000) - 1) * PageSize).Take(PageSize + 1).ToArrayAsync(ct);
        var examIds = page.Where(row => row.Exam.HasValue).Select(row => row.Exam!.Value).ToArray();
        var examsInPage = await Local(db.SstExams).AsNoTracking().Where(row => examIds.Contains(row.Id))
            .Select(row => new { row.Id, row.Number, row.Worker, row.Establishment }).ToDictionaryAsync(row => row.Id, ct);
        var siteIds = page.Where(row => row.Exam is null).Select(row => row.SiteId).Distinct().ToArray();
        var names = await Local(db.SstEstablishments).AsNoTracking().Where(row => siteIds.Contains(row.Id))
            .ToDictionaryAsync(row => row.Id, row => row.Name, ct);
        var dispatch = page.Select(row =>
        {
            var exam = row.Exam is Guid id ? examsInPage.GetValueOrDefault(id) : null;
            return new SstPcmsoConferenceNotice(row.Exam, exam?.Number, exam?.Worker ?? "Contato do empregador",
                exam?.Establishment ?? names.GetValueOrDefault(row.SiteId, ""), row.Day, row.Created, row.Sent,
                row.Sent is not null ? "Enviada" : row.Failed is not null ? "Falha de envio" : row.Done is not null ? "Desatualizada" : "Na fila",
                row.Exam.HasValue ? "Trabalhador" : "Empregador");
        }).ToArray();
        await LogAsync(filter.Site ?? Branch, "sst.pcmso_conferencia_consultar", null, ct);
        return new(today, data.Units, workers.Take(PageSize).ToArray(), workers.Length > PageSize, dispatch.Take(PageSize).ToArray(),
            counts?.Total ?? 0, counts?.Failed ?? 0, dispatch.Length > PageSize);
    }

    private sealed record PeriodicRule(Guid Program, Guid Revision, ushort Number, SstPcmsoProtocol Protocol, Guid? Role, Guid? Group);

    private async Task<(SstPcmsoConferenceUnit[] Units, SstPcmsoConferenceWorker[] Workers)> ConferenceRowsAsync(Guid? site, DateOnly today, CancellationToken ct)
    {
        var units = await (from item in Local(db.SstEstablishments).AsNoTracking()
                           join unit in Local(db.ClientUnits).AsNoTracking() on item.ClientUnitId equals unit.Id
                           join employer in db.Clients.AsNoTracking().Where(row => row.CompanyId == Company) on unit.ClientId equals employer.Id
                           where item.Active && unit.Active && (!site.HasValue || item.Id == site)
                           orderby employer.Name, item.Name, item.Id
                           select new { item.Id, item.Name, Employer = employer.Name,
                               Automatic = NoticeSettings.Any(config => config.EstablishmentId == item.Id && config.Enabled),
                               EmployerAutomatic = NoticeSettings.Any(config => config.EstablishmentId == item.Id && config.NotifyEmployer) }).ToArrayAsync(ct);
        var scope = units.Select(row => row.Id).ToArray();
        var people = await (from worker in Local(db.SstWorkers).AsNoTracking() join item in Local(db.Catalog).AsNoTracking() on worker.Id equals item.Id
                            where item.Active && scope.Contains(worker.EstablishmentId)
                            orderby item.Name, item.Code, item.Id select new { worker.Id, worker.EstablishmentId, worker.RoleId, worker.ProtectedBirthDate, item.Name, item.Code }).ToArrayAsync(ct);
        var assignments = await (from link in Local(db.SstGroupWorkers).AsNoTracking()
                                 join exposureGroup in Local(db.SstGroups).AsNoTracking() on link.GroupId equals exposureGroup.Id
                                 where exposureGroup.Active && scope.Contains(link.EstablishmentId) select new { link.WorkerId, link.GroupId }).ToArrayAsync(ct);
        var groups = assignments.ToLookup(row => row.WorkerId, row => row.GroupId);
        var protocols = await (from program in Local(db.SstPcmsoPrograms).AsNoTracking()
                               join revision in Local(Latest(db)).AsNoTracking() on program.Id equals revision.ProgramId
                               where program.Active && scope.Contains(program.EstablishmentId) && today >= revision.StartsOn && today <= revision.EndsOn
                               orderby program.Number
                               select new { program.Id, program.EstablishmentId, program.GroupId, program.RoleId, Revision = revision.Id, revision.Protocols }).ToArrayAsync(ct);
        var rules = protocols.SelectMany(row => Protocols(row.Protocols).Select((rule, index) => new { Rule = rule, Number = (ushort)(index + 1) })
                .Where(entry => entry.Rule.Kind == SstExams.Periodic &&
                    (entry.Rule.IntervalMonths is >= 1 and <= 120 || entry.Rule.AgeBands is { Length: > 0 }))
                .Select(entry => new { Site = row.EstablishmentId, Rule = new PeriodicRule(row.Id, row.Revision, entry.Number, entry.Rule,
                    row.RoleId, row.GroupId) })).ToLookup(row => row.Site, row => row.Rule);
        var completed = await CompletedPeriodic(today).Where(row => scope.Contains(row.EstablishmentId))
            .GroupBy(row => new { row.WorkerId, row.Procedure })
            .Select(rows => new { rows.Key.WorkerId, rows.Key.Procedure, Day = rows.Max(row => row.PerformedOn) }).ToArrayAsync(ct);
        var history = completed.ToLookup(row => row.WorkerId);
        var sites = units.ToDictionary(row => row.Id, row => row.Name);
        var workers = people.Select(person =>
        {
            var latest = history[person.Id].GroupBy(row => row.Procedure, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(rows => rows.Key, rows => rows.Max(row => row.Day), StringComparer.OrdinalIgnoreCase);
            var scopeRules = rules[person.EstablishmentId].Where(rule => (!rule.Role.HasValue || rule.Role == person.RoleId)
                && (!rule.Group.HasValue || groups[person.Id].Contains(rule.Group.Value))).ToArray();
            var birthDate = scopeRules.Any(rule => rule.Protocol.AgeBands is { Length: > 0 })
                ? structure.ReadBirthDate(person.Id, person.ProtectedBirthDate) : null;
            var deadlines = scopeRules.Select(rule =>
                {
                    var procedure = rule.Protocol.Procedure!;
                    latest.TryGetValue(procedure, out var last);
                    if (last < birthDate) last = null;
                    var deadline = PeriodicDeadline(rule.Protocol, birthDate, last, today);
                    return deadline.Applicable ? new SstPcmsoDue(rule.Program, rule.Revision, rule.Number, procedure, last, deadline.Due) : null;
                }).OfType<SstPcmsoDue>().OrderBy(item => item.Due < today ? 0 : item.Due is null ? 1 : 2)
                .ThenBy(item => item.Due).FirstOrDefault();
            return new SstPcmsoConferenceWorker(person.Id, person.Name, person.Code, person.EstablishmentId, sites[person.EstablishmentId],
                ConferenceStatus(deadlines, today), deadlines);
        }).ToArray();
        var perSite = workers.ToLookup(row => row.SiteId);
        return (units.Select(unit =>
        {
            var counts = perSite[unit.Id].ToLookup(row => row.Status);
            return new SstPcmsoConferenceUnit(unit.Id, unit.Name, unit.Employer, perSite[unit.Id].Count(), counts[ConferenceOverdue].Count(),
                counts[ConferenceMissing].Count(), counts[ConferenceSoon].Count(), counts[ConferenceNext].Count(), counts[ConferenceNoRule].Count(),
                counts[ConferenceCurrent].Count(), unit.Automatic, unit.EmployerAutomatic);
        }).ToArray(), workers);
    }

    private IQueryable<SstExam> CompletedPeriodic(DateOnly through) => Local(db.SstExams).AsNoTracking().Where(row => row.Kind == SstExams.Periodic
        && row.Status == SstExams.Performed && row.PerformedOn != null && row.PerformedOn <= through);

    private static string ConferenceStatus(SstPcmsoDue? obligation, DateOnly today) => obligation is null ? ConferenceNoRule
        : obligation.Due is not DateOnly due ? ConferenceMissing : due < today ? ConferenceOverdue
        : due <= today.AddDays(30) ? ConferenceSoon : due <= today.AddDays(60) ? ConferenceNext : ConferenceCurrent;
}
