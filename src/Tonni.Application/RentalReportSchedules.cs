using System.Data;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record RentalReportScheduleInput(string? Name, string? View, string? Frequency, int? Day, TimeOnly Time, string? Format,
    Guid Recipient, Guid? Equipment = null, string? BookingStatus = null, int Version = 0, Guid? Operation = null, RentalReportSelection? Selection = null);
public sealed record RentalReportRecipient(Guid Id, string Name, string Address, bool Financial, bool Operational);
public sealed record RentalReportScheduleOptions(IReadOnlyList<RentalReportTab> Reports, IReadOnlyList<RentalReportRecipient> Recipients,
    IReadOnlyList<RentalOption> Equipment, RentalReportFilterOptions Filters);
public sealed record RentalReportSchedulePreview(DateTimeOffset Next, DateOnly From, DateOnly To, string Recipient, bool IncludesAmounts);
public sealed record RentalReportScheduleRow(Guid Id, string Name, string View, string Frequency, string Format, string Recipient,
    bool Active, DateTimeOffset? NextAt);
public sealed record RentalReportRunRow(Guid Id, DateTimeOffset Due, DateOnly From, DateOnly To, string Status, int Attempts, DateTimeOffset? Sent);
public sealed record RentalReportScheduleDetail(RentalReportScheduleRow Row, RentalReportScheduleInput Input, IReadOnlyList<RentalReportRunRow> Runs,
    bool HasMore);
public sealed record RentalReportSchedulesPage(IReadOnlyList<RentalReportScheduleRow> Items, bool HasMore);
public sealed record RentalReportOutgoing(Guid Id, string Recipient, string Subject, string Body, string Name, string MediaType, byte[] Content);

public sealed class RentalReportSchedules(TonniDb db, Access access, AccessService audit, Product product, RentalManagementReports reports,
    TimeProvider? clock = null)
{
    public const string Path = "/ajustes/relatorios-agendados";
    public const string Title = "Relatórios agendados";
    public const string PlanJob = "locacao.relatorio.programar";
    public const string SendJob = "locacao.relatorio.enviar";
    public const string Daily = "diario";
    public const string Weekly = "semanal";
    public const string Monthly = "mensal";
    private const int PageSize = 25;
    private const string ScheduleTable = "relatorio_agendado";
    private static readonly TimeSpan Offset = TimeSpan.FromHours(-3);
    private DateTimeOffset Now => (clock ?? TimeProvider.System).GetUtcNow();
    private Guid Company => access.CompanyId;
    private Guid Branch => access.BranchId;
    private IQueryable<RentalReportSchedule> Schedules => db.RentalReportSchedules.AsNoTracking().Where(row => row.CompanyId == Company && row.BranchId == Branch);

    private sealed record Recipient(Guid Id, string Name, string Address, string[] Permissions)
    {
        public bool Financial => Has(Permission.Finance);
        public bool Operational => Has(Permission.Operations);
        private bool Has(string permission) => Permissions.Contains(permission, StringComparer.Ordinal);
        public bool CanRead(string view) => Has(Permission.Reports)
            && (RentalManagementReports.RequiredPermission(view) is not { } permission || Has(permission));
    }
    private sealed record Candidate(RentalReportScheduleInput Input, Recipient Recipient, DateTimeOffset Next, bool IncludesAmounts);
    private sealed record OccurrenceRequest(Guid Schedule, int Version, DateTimeOffset Due);
    private sealed record DeliveryRequest(Guid Occurrence);

    public static bool MayManage(AllowedUnit unit) => unit.Administrator && RentalManagementReports.CanRead(unit);
    public static bool FinancialView(string view) => RentalManagementReports.RequiredPermission(view) == Permission.Finance;
    public static string FrequencyName(string frequency) => frequency switch { Daily => "Diário", Weekly => "Semanal", Monthly => "Mensal", _ => "—" };
    public static DateTimeOffset LocalTime(DateTimeOffset time) => time.ToOffset(Offset);

    public void Require()
    {
        if (product.Slug != "locacao") throw new MissingRecord();
        if (!MayManage(access.Unit)) throw new AccessDenied();
    }

    public async Task<RentalReportScheduleOptions> OptionsAsync(CancellationToken ct)
    {
        Require();
        var recipients = (await Recipients(Company, Branch).ToArrayAsync(ct))
            .Where(row => row.CanRead(RentalManagementReports.Indicators))
            .Select(row => new RentalReportRecipient(row.Id, row.Name, Mask(row.Address), row.Financial, row.Operational)).ToArray();
        var catalog = access.Unit.Can(Permission.Operations) ? await reports.EquipmentAsync(ct) : [];
        return new(reports.Tabs().Where(tab => RentalManagementReports.UsesPeriod(tab.Key)).ToArray(), recipients, catalog,
            await reports.FilterOptionsAsync(ct));
    }

    public async Task<RentalReportSchedulePreview> PreviewAsync(RentalReportScheduleInput input, CancellationToken ct)
    {
        var candidate = await ValidateAsync(input, Now, ct);
        var (from, to) = Period(input.Frequency!, candidate.Next);
        return new(candidate.Next, from, to, candidate.Recipient.Name + " · " + Mask(candidate.Recipient.Address), candidate.IncludesAmounts);
    }

    public async Task<Guid> SaveAsync(Guid? id, RentalReportScheduleInput input, CancellationToken ct)
    {
        Require();
        await using var own = db.Database.CurrentTransaction is null
            ? await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct) : null;
        var operation = id is null ? input.Operation : null;
        if (operation == Guid.Empty) throw new InvalidData("Identifique a criação do agendamento.");
        if (operation.HasValue && !await DbScope.LockActiveBranchAsync(db, Company, Branch, ct)) throw new MissingRecord();
        var row = id is Guid key ? await LockedAsync(Company, Branch, key, ct) ?? throw new MissingRecord() : new RentalReportSchedule
            { CompanyId = Company, BranchId = Branch };
        if (id.HasValue)
        {
            RequireView(row.View, row.IncludeAmounts);
            if (row.Version != input.Version) throw new ConcurrentEdit();
        }
        else if (input.Version != 0) throw new ConcurrentEdit();
        var candidate = await ValidateAsync(input, Now, ct);
        if (operation is Guid identity)
        {
            var previous = await LockedAsync(Company, Branch, identity, ct);
            if (previous is not null)
            {
                if (previous.OwnerId != access.User.Id || previous.Version != 1 || (Input(previous) with { Version = 0 }) != (candidate.Input with { Operation = null }))
                    throw new ConcurrentEdit("Esse identificador pertence a outro agendamento ou revisão.");
                return identity;
            }
            row.Id = identity;
        }
        if (id.HasValue) row.Version++;
        Apply(row, candidate);
        if (!id.HasValue) db.RentalReportSchedules.Add(row);
        if (row.Active) QueueNext(row, candidate.Next);
        audit.Log(row.Id, id.HasValue ? "locacao.relatorio_agenda_editar" : "locacao.relatorio_agenda_criar");
        await db.SaveChangesAsync(ct);
        if (own is not null) await own.CommitAsync(ct);
        return row.Id;
    }

    public async Task ChangeStatusAsync(Guid id, int version, bool active, CancellationToken ct)
    {
        Require();
        await using var own = db.Database.CurrentTransaction is null
            ? await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct) : null;
        var row = await LockedAsync(Company, Branch, id, ct) ?? throw new MissingRecord();
        RequireView(row.View, row.IncludeAmounts);
        if (row.Version != version) throw new ConcurrentEdit();
        if (row.Active == active) return;
        DateTimeOffset? next = null;
        if (active)
        {
            var candidate = await ValidateAsync(Input(row), Now, ct);
            if (Fingerprint(candidate.Recipient.Address) != row.RecipientFingerprint)
                throw new InvalidData("O e-mail verificado do destinatário mudou. Revise o agendamento antes de retomar.");
            if (row.IncludeAmounts && !candidate.Recipient.Financial) throw new AccessDenied();
            row.OwnerId = access.User.Id;
            next = candidate.Next;
        }
        row.Active = active;
        row.Version++;
        row.NextAt = null;
        if (next.HasValue) QueueNext(row, next.Value);
        audit.Log(id, active ? "locacao.relatorio_agenda_retomar" : "locacao.relatorio_agenda_pausar");
        await db.SaveChangesAsync(ct);
        if (own is not null) await own.CommitAsync(ct);
    }

    public async Task<RentalReportSchedulesPage> ListAsync(string? search, bool paused, int page, CancellationToken ct)
    {
        Require();
        var name = CompanyService.Text(search, "Busca", 120, false);
        var views = reports.Tabs().Select(row => row.Key).ToArray();
        var finance = access.Unit.Can(Permission.Finance);
        var rows = await Schedules.Where(row => row.Active != paused && views.Contains(row.View) && (finance || !row.IncludeAmounts)
                && (name.Length == 0 || row.Name.Contains(name)))
            .OrderBy(row => row.Name).ThenBy(row => row.Id).Skip((Math.Clamp(page, 1, 10000) - 1) * PageSize).Take(PageSize + 1).ToArrayAsync(ct);
        return new(rows.Take(PageSize).Select(View).ToArray(), rows.Length > PageSize);
    }

    public async Task<RentalReportScheduleDetail> ReadAsync(Guid id, int page, CancellationToken ct)
    {
        Require();
        var row = await Schedules.SingleOrDefaultAsync(item => item.Id == id, ct) ?? throw new MissingRecord();
        RequireView(row.View, row.IncludeAmounts);
        var runs = await (from run in db.RentalReportOccurrences.AsNoTracking()
                          join job in db.Jobs.AsNoTracking() on run.JobId equals job.Id
                          where run.CompanyId == Company && run.BranchId == Branch && run.ScheduleId == id
                          orderby run.Due descending, run.Id
                          select new { Run = run, job.Done, job.Failed, job.Attempts, job.LastError }).Skip((Math.Clamp(page, 1, 10000) - 1) * PageSize)
            .Take(PageSize + 1).ToArrayAsync(ct);
        return new(View(row), Input(row), runs.Take(PageSize).Select(item => new RentalReportRunRow(item.Run.Id, item.Run.Due,
            item.Run.From, item.Run.To, item.Run.Sent.HasValue ? "Enviado"
                : item.Failed.HasValue ? item.LastError?.EndsWith(".permissao", StringComparison.Ordinal) == true ? "Permissão ou e-mail alterado" : "Falhou"
                : item.Done.HasValue || row.Version != item.Run.ScheduleVersion ? "Substituído"
                : item.Attempts > 0 ? "Nova tentativa programada" : "Aguardando envio", item.Attempts, item.Run.Sent)).ToArray(), runs.Length > PageSize);
    }

    // O worker confirma a versão antes de registrar a execução e a próxima ocorrência na mesma transação da fila.
    public async Task<Guid?> PlanAsync(QueuedJob job, CancellationToken ct)
    {
        CheckJob(job, PlanJob);
        if (!await RentalModules.EnabledAsync(db, job.CompanyId, job.BranchId, RentalModules.ReportSchedules, ct)) return null;
        var request = JsonSerializer.Deserialize<OccurrenceRequest>(job.Payload) ?? throw new InvalidData("Ocorrência sem agendamento.");
        var schedule = await LockedAsync(job.CompanyId, job.BranchId, request.Schedule, ct);
        if (schedule is null || !schedule.Active || schedule.Version != request.Version || schedule.NextAt != request.Due) return null;
        var now = Now;
        var (from, to) = Period(schedule.Frequency, request.Due);
        var run = new RentalReportOccurrence { CompanyId = job.CompanyId, BranchId = job.BranchId, ScheduleId = schedule.Id,
            ScheduleVersion = schedule.Version, Due = request.Due, From = from, To = to };
        var dispatch = new QueuedJob { CompanyId = job.CompanyId, BranchId = job.BranchId, Kind = SendJob, Available = now,
            Payload = JsonSerializer.Serialize(new DeliveryRequest(run.Id)) };
        run.JobId = dispatch.Id;
        db.Jobs.Add(dispatch);
        db.RentalReportOccurrences.Add(run);
        QueueNext(schedule, Next(schedule.Frequency, schedule.Day, schedule.MinuteOfDay, request.Due > now ? request.Due : now));
        await db.SaveChangesAsync(ct);
        return run.Id;
    }

    public async Task<Guid?> DeliverAsync(QueuedJob job, Func<RentalReportOutgoing, CancellationToken, Task> send, CancellationToken ct)
    {
        CheckJob(job, SendJob);
        if (!await RentalModules.EnabledAsync(db, job.CompanyId, job.BranchId, RentalModules.ReportSchedules, ct)) return null;
        var request = JsonSerializer.Deserialize<DeliveryRequest>(job.Payload) ?? throw new InvalidData("Relatório sem execução.");
        var run = await db.RentalReportOccurrences.IgnoreQueryFilters().SingleOrDefaultAsync(item => item.Id == request.Occurrence
            && item.CompanyId == job.CompanyId && item.BranchId == job.BranchId && item.JobId == job.Id, ct) ?? throw new MissingRecord();
        if (run.Sent.HasValue) return run.Id;
        var schedule = await LockedAsync(job.CompanyId, job.BranchId, run.ScheduleId, ct);
        if (schedule is null || !schedule.Active || schedule.Version != run.ScheduleVersion) return null;
        await audit.ResolveBranchAutomationAsync(schedule.OwnerId, job.CompanyId, job.BranchId, ct,
            requireOperations: RentalManagementReports.RequiredPermission(schedule.View) == Permission.Operations);
        RequireView(schedule.View, schedule.IncludeAmounts);
        var recipient = await RecipientAsync(job.CompanyId, job.BranchId, schedule.RecipientId, schedule.View, ct);
        if (Fingerprint(recipient.Address) != schedule.RecipientFingerprint || schedule.IncludeAmounts && !recipient.Financial) throw new AccessDenied();
        var report = await reports.ReadAsync(schedule.View, run.From, run.To, schedule.EquipmentId, schedule.BookingStatus, null, true, ct,
            includeAmounts: schedule.IncludeAmounts, selection: Selection(schedule));
        var pdf = schedule.Format == "pdf";
        var content = pdf ? RentalManagementReportOutput.Pdf(report) : RentalManagementReportOutput.Csv(report);
        if (content.Length > 4 * 1024 * 1024) throw new InvalidData("Relatório maior que 4 MB. Use um período menor ou o formato CSV.");
        var subject = $"Tonni Locação · {report.Title}";
        var body = $"Relatório agendado de {report.Branch}, referente ao período de {run.From:dd/MM/yyyy} a {run.To:dd/MM/yyyy}.";
        await send(new(job.Id, recipient.Address, subject, body, $"locacao-{report.Filter.View}-{run.To:yyyyMMdd}.{schedule.Format}",
            pdf ? "application/pdf" : "text/csv", content), ct);
        run.Sent = Now;
        audit.Log(schedule.Id, "locacao.relatorio_agenda_enviar", detail: $"{run.From:dd/MM/yyyy} a {run.To:dd/MM/yyyy}");
        await db.SaveChangesAsync(ct);
        return run.Id;
    }

    private void CheckJob(QueuedJob job, string kind)
    {
        if (product.Slug != "locacao" || job.Kind != kind || db.Database.CurrentTransaction is null) throw new InvalidData("Fila de relatórios inválida.");
    }

    private async Task<Candidate> ValidateAsync(RentalReportScheduleInput input, DateTimeOffset now, CancellationToken ct)
    {
        Require();
        var name = CompanyService.Text(input.Name, "Nome do agendamento", 120);
        var view = RequireView(input.View);
        if (input.Frequency is not (Daily or Weekly or Monthly) || input.Format is not ("pdf" or "csv"))
            throw new InvalidData("Selecione a frequência e o formato do relatório.");
        if (input.Frequency == Weekly && input.Day is not (>= 0 and <= 6) || input.Frequency == Monthly && input.Day is not (>= 1 and <= 31))
            throw new InvalidData("Selecione um dia válido para a frequência.");
        if (input.Time.Ticks % TimeSpan.TicksPerMinute != 0) throw new InvalidData("Informe o horário em horas e minutos.");
        if (view == RentalManagementReports.Equipment && (input.Equipment is not Guid asset || !await db.Catalog.AnyAsync(row => row.Id == asset
            && row.CompanyId == Company && row.BranchId == Branch, ct))) throw new InvalidData("Selecione um equipamento da filial.");
        var status = view == RentalManagementReports.Booked && !string.IsNullOrWhiteSpace(input.BookingStatus) ? input.BookingStatus : null;
        if (status is not null && !RentalBookings.States.Contains(status)) throw new InvalidData("Selecione uma situação de locação válida.");
        var selection = await reports.PrepareSelectionAsync(view, input.Selection, ct);
        var recipient = await RecipientAsync(Company, Branch, input.Recipient, view, ct);
        var normalized = input with { Name = name, View = view, Day = input.Frequency == Daily ? null : input.Day,
            Equipment = view == RentalManagementReports.Equipment ? input.Equipment : null, BookingStatus = status, Selection = selection };
        var next = Next(input.Frequency, normalized.Day, input.Time.Hour * 60 + input.Time.Minute, now);
        return new(normalized, recipient, next, FinancialView(view)
            || RentalManagementReports.HasOptionalAmounts(view) && access.Unit.Can(Permission.Finance) && recipient.Financial);
    }

    private string RequireView(string? view, bool amounts = false)
    {
        if (!reports.Tabs().Any(item => item.Key == view && RentalManagementReports.UsesPeriod(item.Key))
            || amounts && !access.Unit.Can(Permission.Finance)) throw new AccessDenied();
        return view!;
    }

    private IQueryable<Recipient> Recipients(Guid company, Guid branch, Guid? recipient = null) =>
        from member in db.Memberships.AsNoTracking()
        join account in db.Accounts.AsNoTracking() on member.AccountId equals account.Id
        join credential in db.Credentials.AsNoTracking() on account.Id equals credential.AccountId
        where member.CompanyId == company && member.BranchId == branch && member.Active && account.Active
            && member.Role == Roles.Administrator && credential.EmailVerified && credential.Email != null && credential.Email != ""
            && (!recipient.HasValue || member.AccountId == recipient)
        orderby account.Name, account.Id
        select new Recipient(account.Id, account.Name, credential.Email!, member.Permissions);

    private async Task<Recipient> RecipientAsync(Guid company, Guid branch, Guid id, string view, CancellationToken ct)
    {
        if (id == Guid.Empty) throw new InvalidData("Selecione um destinatário autorizado da filial.");
        var recipient = await Recipients(company, branch, id).SingleOrDefaultAsync(ct);
        return recipient is not null && recipient.CanRead(view) ? recipient : throw new AccessDenied();
    }

    private async Task<RentalReportSchedule?> LockedAsync(Guid company, Guid branch, Guid id, CancellationToken ct)
    {
        var sql = $"SELECT * FROM `{db.Table(ScheduleTable)}` WHERE company_id = {{0}} AND branch_id = {{1}} AND id = {{2}} FOR UPDATE";
        return (await db.RentalReportSchedules.FromSqlRaw(sql, company.ToString(), branch.ToString(), id.ToString())
            .IgnoreQueryFilters().ToListAsync(ct)).SingleOrDefault();
    }

    private void Apply(RentalReportSchedule row, Candidate candidate)
    {
        var input = candidate.Input;
        row.Name = input.Name!;
        row.View = input.View!;
        row.Frequency = input.Frequency!;
        row.Day = input.Day;
        row.MinuteOfDay = input.Time.Hour * 60 + input.Time.Minute;
        row.Format = input.Format!;
        row.OwnerId = access.User.Id;
        row.RecipientId = candidate.Recipient.Id;
        row.RecipientName = candidate.Recipient.Name[..Math.Min(candidate.Recipient.Name.Length, 150)];
        row.RecipientFingerprint = Fingerprint(candidate.Recipient.Address);
        row.EquipmentId = input.Equipment;
        row.BookingStatus = input.BookingStatus;
        row.SelectionJson = input.Selection is null ? null : JsonSerializer.Serialize(input.Selection);
        row.IncludeAmounts = candidate.IncludesAmounts;
    }

    private void QueueNext(RentalReportSchedule row, DateTimeOffset next)
    {
        row.NextAt = next;
        db.Jobs.Add(new QueuedJob { CompanyId = row.CompanyId, BranchId = row.BranchId, Kind = PlanJob, Available = next,
            Payload = JsonSerializer.Serialize(new OccurrenceRequest(row.Id, row.Version, next)) });
    }

    private static DateTimeOffset Next(string frequency, int? dayOfCycle, int minute, DateTimeOffset after)
    {
        var local = LocalTime(after);
        for (var day = DateOnly.FromDateTime(local.Date); ; day = day.AddDays(1))
        {
            if (frequency == Weekly && (int)day.DayOfWeek != dayOfCycle || frequency == Monthly
                && day.Day != Math.Min(dayOfCycle!.Value, DateTime.DaysInMonth(day.Year, day.Month))) continue;
            var candidate = new DateTimeOffset(day.ToDateTime(TimeOnly.FromTimeSpan(TimeSpan.FromMinutes(minute))), Offset);
            if (candidate > after) return candidate.ToUniversalTime();
        }
    }

    private static (DateOnly From, DateOnly To) Period(string frequency, DateTimeOffset due)
    {
        var day = DateOnly.FromDateTime(LocalTime(due).Date);
        if (frequency == Monthly)
        {
            var month = new DateOnly(day.Year, day.Month, 1);
            return (month.AddMonths(-1), month.AddDays(-1));
        }
        return (day.AddDays(frequency == Weekly ? -7 : -1), day.AddDays(-1));
    }

    private static string Mask(string email)
    {
        var at = email.LastIndexOf('@');
        return at > 0 ? email[0] + "***" + email[at..] : "***";
    }
    private static string Fingerprint(string email) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(email.Trim().ToLowerInvariant())));
    private static RentalReportScheduleRow View(RentalReportSchedule row) => new(row.Id, row.Name, row.View,
        row.Frequency, row.Format, row.RecipientName, row.Active, row.NextAt);
    private static RentalReportScheduleInput Input(RentalReportSchedule row) => new(row.Name, row.View, row.Frequency, row.Day,
        TimeOnly.FromTimeSpan(TimeSpan.FromMinutes(row.MinuteOfDay)), row.Format, row.RecipientId, row.EquipmentId, row.BookingStatus, row.Version,
        Selection: Selection(row));

    private static RentalReportSelection? Selection(RentalReportSchedule row) =>
        row.SelectionJson is not null ? JsonSerializer.Deserialize<RentalReportSelection>(row.SelectionJson) : null;
}
