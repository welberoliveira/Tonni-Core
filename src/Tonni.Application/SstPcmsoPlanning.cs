using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record SstPcmsoProtocolFilter(Guid? Site, Guid? Role, string? Kind, string? Search);
public sealed record SstPcmsoProtocolRow(Guid Program, Guid Revision, int Number, string Code, string Title, string Site, string Scope,
    DateOnly StartsOn, DateOnly EndsOn, ushort Index, SstPcmsoProtocol Protocol);
public sealed record SstPcmsoProtocolPage(IReadOnlyList<SstPcmsoProtocolRow> Rows, bool HasNext);
public sealed record SstPcmsoPlanInput(Guid Revision, ushort Protocol, DateOnly? Day, Guid? Worker = null, Guid[]? Workers = null,
    SstExamNoticeLogistics? Invitation = null, bool SkipAutomaticNotice = false, int? AutomaticVersion = null);
public sealed record SstPcmsoPlanWorker(Guid Id, string Name, string Registration, DateOnly? NextOn, bool HasContact = false);
public sealed record SstPcmsoPlan(Guid Program, string Code, Guid Revision, ushort Protocol, DateOnly Day, SstPcmsoProtocol Rule,
    int Eligible, int Existing, int BeforeInterval, IReadOnlyList<SstPcmsoPlanWorker> Workers, SstPcmsoNoticeInput? AutomaticNotice = null, int WithoutAgeRule = 0);
public sealed record SstPcmsoPlanResult(int Created, IReadOnlyList<Guid> Exams, int Invitations = 0, int WithoutContact = 0,
    bool EmployerNoticeQueued = false);
public sealed record SstPcmsoExamOrigin(Guid Program, Guid Revision, ushort Number, string Title, int Edition, ushort Protocol)
{
    public string Code => RecordCode.Format(Number, SstPcmso.Prefix);
}

public sealed partial class SstPcmso
{
    private const int BatchSize = 100;

    public async Task<SstPcmsoProtocolPage> ProtocolListAsync(SstPcmsoProtocolFilter filter, int page, CancellationToken ct)
    {
        Require();
        if (!string.IsNullOrEmpty(filter.Kind) && !SstExams.Kinds.Contains(filter.Kind)) throw new InvalidData("Selecione um tipo de exame válido.");
        var term = CompanyService.Text(filter.Search, "Busca", 150, false);
        var rows = await (from revision in Local(Latest(db)).AsNoTracking()
                          join program in Local(db.SstPcmsoPrograms) on revision.ProgramId equals program.Id
                          join site in Local(db.SstEstablishments) on program.EstablishmentId equals site.Id
                          where program.Active && (!filter.Site.HasValue || site.Id == filter.Site)
                             && (!filter.Role.HasValue || program.RoleId == filter.Role)
                          orderby site.Name, program.Number
                          select new { program.Id, program.Number, site.Name, revision.Scope, revision.Title,
                              Revision = revision.Id, Edition = revision.Number, revision.StartsOn, revision.EndsOn, revision.Protocols }).ToArrayAsync(ct);
        var filtered = rows.SelectMany(row => Protocols(row.Protocols).Select((rule, index) => new SstPcmsoProtocolRow(row.Id, row.Revision, row.Edition,
                RecordCode.Format(row.Number, Prefix), row.Title, row.Name, row.Scope, row.StartsOn, row.EndsOn, (ushort)(index + 1), rule)))
            .Where(row => (string.IsNullOrEmpty(filter.Kind) || row.Protocol.Kind == filter.Kind) && (term.Length == 0
                || row.Protocol.Procedure!.Contains(term, StringComparison.CurrentCultureIgnoreCase) || row.Title.Contains(term, StringComparison.CurrentCultureIgnoreCase)
                || row.Code.Contains(term, StringComparison.OrdinalIgnoreCase) || row.Scope.Contains(term, StringComparison.CurrentCultureIgnoreCase)))
            .Skip((Math.Clamp(page, 1, 10000) - 1) * PageSize).Take(PageSize + 1).ToArray();
        return new(filtered.Take(PageSize).ToArray(), filtered.Length > PageSize);
    }

    public async Task<SstPcmsoPlan> PlanAsync(Guid id, SstPcmsoPlanInput input, CancellationToken ct)
    {
        RequireManage();
        var (program, revision, rule, day) = await PlanningSourceAsync(id, input, ct);
        var local = Workers(program);
        if (input.Worker.HasValue) local = local.Where(worker => worker.Id == input.Worker);
        else if (input.Workers is { Length: > 0 } selected) local = local.Where(worker => selected.Contains(worker.Id));
        var workers = await (from worker in local
            join person in Local(db.Catalog) on worker.Id equals person.Id
            orderby person.Name, person.Code, person.Id
            select new { worker.Id, worker.ProtectedBirthDate, person.Name, person.Code }).ToArrayAsync(ct);
        if (input.Worker.HasValue && workers.Length == 0) throw new InvalidData("Selecione um trabalhador ativo no recorte do programa.");

        var periodic = rule.Kind == SstExams.Periodic;
        var linked = LinkedExams(id).Where(row => row.Kind == rule.Kind && row.Procedure == rule.Procedure);
        var duplicates = await (from exam in Local(db.SstExams)
            join worker in local on exam.WorkerId equals worker.Id
            where exam.Kind == rule.Kind && exam.Procedure == rule.Procedure && exam.Day == day && exam.Status != SstExams.Canceled
            select exam.WorkerId).Distinct().ToArrayAsync(ct);
        var scheduled = await (from source in Local(db.SstPcmsoExams)
            join exam in linked on source.ExamId equals exam.Id
            join worker in local on exam.WorkerId equals worker.Id
            where source.ScheduledFor == day || exam.Status == SstExams.Scheduled || exam.Status == SstExams.Invited
            select exam.WorkerId).Distinct().ToArrayAsync(ct);
        var openPeriodic = periodic ? await (from exam in Local(db.SstExams)
            join worker in local on exam.WorkerId equals worker.Id
            where exam.Kind == rule.Kind && exam.Procedure == rule.Procedure && exam.EstablishmentId == program.EstablishmentId
                && (exam.Status == SstExams.Scheduled || exam.Status == SstExams.Invited)
            select exam.WorkerId).Distinct().ToArrayAsync(ct) : [];
        var existing = duplicates.Concat(scheduled).Concat(openPeriodic).ToHashSet();
        var completed = periodic ? CompletedPeriodic(SstTrainings.Today).Where(row => row.Procedure == rule.Procedure
            && row.EstablishmentId == program.EstablishmentId) : linked.Where(row => row.PerformedOn.HasValue);
        var ageBanded = rule.AgeBands is { Length: > 0 };
        var last = rule.IntervalMonths.HasValue || ageBanded ? await (from exam in completed
            join worker in local on exam.WorkerId equals worker.Id
            group exam by exam.WorkerId into perWorker
            select new { Id = perWorker.Key, Day = perWorker.Max(row => row.PerformedOn) }).ToDictionaryAsync(row => row.Id, row => row.Day!.Value, ct)
            : new Dictionary<Guid, DateOnly>();
        var remaining = workers.Where(worker => !existing.Contains(worker.Id)).ToArray();
        var candidates = remaining.Select(worker =>
        {
            var birthDate = ageBanded ? structure.ReadBirthDate(worker.Id, worker.ProtectedBirthDate) : null;
            var lastExam = last.TryGetValue(worker.Id, out var prior) ? prior : (DateOnly?)null;
            var deadline = PeriodicDeadline(rule, birthDate, lastExam, day);
            return deadline.Applicable ? new SstPcmsoPlanWorker(worker.Id, worker.Name, worker.Code, deadline.Due) : null;
        }).OfType<SstPcmsoPlanWorker>().ToArray();
        var eligible = candidates.Where(worker => !worker.NextOn.HasValue || worker.NextOn <= day).ToArray();
        var page = eligible.Take(BatchSize).ToArray();
        var contacts = await notices.AvailableContactsAsync(page.Select(worker => worker.Id).ToArray(), ct);
        return new(program.Id, RecordCode.Format(program.Number, Prefix), revision.Id, input.Protocol, day, rule, eligible.Length,
            existing.Count, candidates.Length - eligible.Length, page.Select(worker => worker with { HasContact = contacts.Contains(worker.Id) }).ToArray(),
            await AutomaticNoticeAsync(program.EstablishmentId, ct), remaining.Length - candidates.Length);
    }

    public async Task<SstPcmsoPlanResult> ScheduleAsync(Guid id, SstPcmsoPlanInput input, CancellationToken ct)
    {
        RequireManage();
        if (input.Worker.HasValue == (input.Workers is { Length: > 0 }) || input.Workers is { Length: > BatchSize })
            throw new InvalidData("Confirme o trabalhador ou o grupo exibido na prévia para agendar.");
        await LockAsync(ct);
        var plan = await PlanAsync(id, input, ct);
        if (plan.Workers.Count == 0) return new(0, []);
        if (input.Invitation is not null && input.SkipAutomaticNotice) throw new InvalidData("Escolha uma modalidade de convocação.");
        if (!input.SkipAutomaticNotice && (input.Invitation is null || plan.AutomaticNotice?.NotifyEmployer == true)
            && input.AutomaticVersion is int reviewed
            && reviewed != (plan.AutomaticNotice?.Version ?? 0)) throw new ConcurrentEdit("A configuração de convocação mudou. Confira uma nova prévia.");
        var logistics = input.Invitation;
        if (logistics is null && !input.SkipAutomaticNotice && plan.AutomaticNotice is { } automatic)
            logistics = new(automatic.Time, automatic.Place);
        var invitation = logistics is not null ? SstExamNotices.CheckSchedule(plan.Day, logistics) : null;
        var notifyWorkers = invitation is not null && (input.Invitation is not null || plan.AutomaticNotice?.Enabled == true);
        var revision = await Local(db.SstPcmsoRevisions).AsNoTracking().Where(row => row.Id == plan.Revision)
            .Select(row => new { row.DoctorId, row.Number }).SingleAsync(ct);
        var ids = new List<Guid>(plan.Workers.Count);
        var queued = 0;
        foreach (var worker in plan.Workers)
        {
            var exam = await exams.SaveAsync(null, new(worker.Id, null, revision.DoctorId, plan.Rule.Kind, plan.Day,
                $"PCMSO {plan.Code} · Revisão {revision.Number}", plan.Rule.Procedure), ct);
            db.SstPcmsoExams.Add(new() { CompanyId = Company, BranchId = Branch, ExamId = exam, RevisionId = plan.Revision,
                Protocol = plan.Protocol, ScheduledFor = plan.Day });
            if (notifyWorkers && await notices.QueuePlannedAsync(exam, invitation!, ct) is not null) queued++;
            ids.Add(exam);
        }
        var notifyEmployer = invitation is not null && plan.AutomaticNotice?.NotifyEmployer == true;
        if (notifyEmployer)
        {
            var site = await Local(db.SstPcmsoPrograms).Where(row => row.Id == id).Select(row => row.EstablishmentId).SingleAsync(ct);
            notices.QueueEmployer(site, plan.AutomaticNotice!, plan.Day, invitation!, ids);
        }
        await LogAsync(id, "sst.pcmso_programar", $"Protocolo {plan.Protocol} · Revisão {revision.Number} · {ids.Count} exame(s)", ct);
        return new(ids.Count, ids, queued, notifyWorkers ? ids.Count - queued : 0, notifyEmployer);
    }

    private async Task<(SstPcmsoProgram Program, SstPcmsoRevision Revision, SstPcmsoProtocol Rule, DateOnly Day)> PlanningSourceAsync(Guid id,
        SstPcmsoPlanInput input, CancellationToken ct)
    {
        var program = await FindAsync(id, false, ct);
        if (!program.Active) throw new InvalidData("Restaure o programa para agendar novos exames.");
        var revision = await Local(Latest(db)).AsNoTracking().SingleOrDefaultAsync(item => item.ProgramId == id, ct)
            ?? throw new InvalidData("Publique o programa antes de agendar exames.");
        if (input.Revision != revision.Id) throw new ConcurrentEdit("A revisão publicada mudou. Reabra o planejamento.");
        if (input.Day is not { } day || day < SstTrainings.Today || day < revision.StartsOn || day > revision.EndsOn)
            throw new InvalidData("Selecione uma data de hoje em diante dentro da vigência da revisão publicada.");
        var rules = Protocols(revision.Protocols);
        if (input.Protocol < 1 || input.Protocol > rules.Count) throw new InvalidData("Selecione um protocolo desta revisão.");
        var site = await structure.ActiveEstablishmentAsync(program.EstablishmentId, ct);
        await ScopeAsync(site.Id, program.GroupId, program.RoleId, true, ct);
        await DoctorAsync(revision.DoctorId, site.ClientUnitId, day, ct);
        return (program, revision, rules[input.Protocol - 1], day);
    }
}
