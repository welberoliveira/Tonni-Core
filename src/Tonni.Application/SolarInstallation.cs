using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record SolarTaskInput(Guid Operation, Guid Project, string? Title, string? Team, DateOnly Day, TimeOnly Time,
    int Minutes, string? Checklist, string? Report, int Version = 0);
public sealed record SolarTaskPhoto(Guid Id, string Name, string Media);
public sealed record SolarTaskPlan(Guid Id, string Code, string Title, string Team, DateTimeOffset Starts, DateTimeOffset Ends, bool Completed);
public sealed record SolarTaskView(SolarTaskPlan Plan, Guid Project, string ProjectCode, string ProjectTitle, Guid Order, string Responsible,
    int Version, string Checklist, string Report, DateTimeOffset? Completed, string? CompletedBy, Guid? Event,
    DateTimeOffset? Cancelled, string? Cancellation, bool CanEdit, bool CanComplete, IReadOnlyList<SolarTaskPhoto> Photos)
{
    public string Status => Cancelled.HasValue ? SolarEngineering.TaskCancelled : Completed.HasValue ? SolarEngineering.TaskCompleted : SolarEngineering.TaskScheduled;
}
public sealed record SolarInstallationProject(Guid Id, string Code, string Title, string Location, DateOnly Start, DateOnly Due,
    string Responsible, IReadOnlyList<string> PlannedTasks);

public sealed partial class SolarEngineering
{
    public const string Installation = "instalacao";
    public const string TaskScheduled = "Agendada";
    public const string TaskCompleted = "Concluída";
    public const string TaskCancelled = "Cancelada";
    internal const int MaxInstallationTasks = 100;
    public static readonly TimeSpan BrazilianOffset = TimeSpan.FromHours(-3);
    private IQueryable<SolarInstallationTask> InstallationTasks => Within(db.SolarInstallationTasks);
    private IQueryable<SolarInstallationPhoto> InstallationPhotos => Within(db.SolarInstallationPhotos);
    private sealed class TaskContext
    {
        public required SolarInstallationTask Record { get; init; }
        public required SolarProject Project { get; init; }
        public required WorkOrder Order { get; init; }
        public required string Responsible { get; init; }
        public string? CompletedBy { get; init; }
    }

    private IQueryable<TaskContext> TaskRows =>
        from row in InstallationTasks
        join project in Projects.AsNoTracking() on row.ProjectId equals project.Id
        join order in VisibleOrders on row.OrderId equals order.Id
        join responsible in db.Accounts.AsNoTracking() on row.AssignedId equals responsible.Id into responsibles
        from responsible in responsibles.DefaultIfEmpty()
        join executor in db.Accounts.AsNoTracking() on row.CompletedBy equals executor.Id into executors
        from executor in executors.DefaultIfEmpty()
        select new TaskContext { Record = row, Project = project, Order = order, Responsible = responsible == null ? "Responsável anterior" : responsible.Name,
            CompletedBy = executor == null ? null : executor.Name };

    public static (DateOnly Start, DateOnly End) InstallationWeek(DateOnly? start, DateOnly? end)
    {
        var defaultStart = Today.AddDays(-((int)Today.DayOfWeek + 6) % 7);
        var from = start ?? defaultStart;
        var to = end ?? (from.Year is >= 2000 and <= 2100 ? from.AddDays(6) : from);
        if (from.Year < 2000 || to.Year > 2100 || from > to || to.DayNumber - from.DayNumber > 91)
            throw new InvalidData("Informe um período de até 92 dias para a agenda.");
        return (from, to);
    }

    public async Task<SolarPage<SolarTaskView>> ListInstallationAsync(Guid? project, DateOnly? start, DateOnly? end, string? status,
        int page, CancellationToken ct)
    {
        Require();
        var range = InstallationWeek(start, end);
        var from = new DateTimeOffset(range.Start.ToDateTime(TimeOnly.MinValue), BrazilianOffset);
        var through = new DateTimeOffset(range.End.AddDays(1).ToDateTime(TimeOnly.MinValue), BrazilianOffset);
        var rows = TaskRows.AsNoTracking().Where(item => item.Record.Starts >= from && item.Record.Starts < through);
        if (project.HasValue)
        {
            _ = await ProjectDetailAsync(project.Value, ct);
            rows = rows.Where(item => item.Record.ProjectId == project);
        }
        rows = status switch
        {
            null or "" => rows,
            TaskScheduled => rows.Where(item => item.Record.Cancelled == null && item.Record.Completed == null),
            TaskCompleted => rows.Where(item => item.Record.Completed != null),
            TaskCancelled => rows.Where(item => item.Record.Cancelled != null),
            _ => throw new InvalidData("Selecione uma situação da agenda.")
        };
        var found = await rows.OrderBy(item => item.Record.Starts).ThenBy(item => item.Record.Number)
            .Skip((Math.Clamp(page, 1, 2000) - 1) * PageSize).Take(PageSize + 1).ToListAsync(ct);
        return new(found.Take(PageSize).Select(row => TaskView(row, false, false, [])).ToArray(), found.Count > PageSize);
    }

    private async Task<(SolarProject Project, WorkOrder Order)> ProjectDetailAsync(Guid id, CancellationToken ct)
    {
        var result = await (from project in Projects.AsNoTracking() join order in VisibleOrders on project.OrderId equals order.Id
                            where project.Id == id select new { project, order }).SingleOrDefaultAsync(ct) ?? throw new MissingRecord();
        return (result.project, result.order);
    }

    public async Task<(SolarInstallationProject Project, bool CanSchedule)> InstallationProjectAsync(Guid id, CancellationToken ct)
    {
        Require();
        var (project, order) = await ProjectDetailAsync(id, ct);
        var scope = JsonSerializer.Deserialize<SolarProjectScope>(project.Scope)!;
        var person = await db.Accounts.AsNoTracking().Where(row => row.Id == order.AssignedId).Select(row => row.Name).SingleOrDefaultAsync(ct);
        var result = new SolarInstallationProject(project.Id, RecordCode.Format(project.Number, "PF"), project.Title, scope.Unit,
            project.Start, project.Due, person ?? "Sem atribuição", JsonSerializer.Deserialize<string[]>(project.Tasks) ?? []);
        return (result, await CanScheduleAsync(project, order, ct));
    }

    public async Task<IReadOnlyList<SolarEngineeringOption>> InstallationProjectsAsync(CancellationToken ct)
    {
        Require();
        var candidates = await (from project in Projects.AsNoTracking() join order in VisibleOrders on project.OrderId equals order.Id
                                where project.RegisteredEventId != null && !order.Archived && order.Closed == null && order.AssignedId != null
                                orderby project.Due, project.Number select new { project, order }).ToListAsync(ct);
        var options = new List<SolarEngineeringOption>();
        foreach (var candidate in candidates)
            if (await CanScheduleAsync(candidate.project, candidate.order, ct))
                options.Add(new(candidate.project.Id, $"{RecordCode.Format(candidate.project.Number, "PF")} · {candidate.project.Title}"));
        return options;
    }

    private async Task<bool> CanScheduleAsync(SolarProject project, WorkOrder order, CancellationToken ct) =>
        project.RegisteredEventId.HasValue && order.AssignedId.HasValue && await work.MayScheduleStageAsync(order, Installation, ct)
        && !await work.HasPendingApprovalAsync(order.Id, ct);

    public async Task<SolarTaskView> ReadInstallationTaskAsync(Guid id, CancellationToken ct)
    {
        Require();
        var found = await TaskRows.AsNoTracking().SingleOrDefaultAsync(row => row.Record.Id == id, ct) ?? throw new MissingRecord();
        var photos = await InstallationPhotos.AsNoTracking().Where(photo => photo.TaskId == id).OrderBy(photo => photo.Position)
            .Select(photo => new SolarTaskPhoto(photo.Id, photo.Name, photo.Media)).ToListAsync(ct);
        var edit = found.Record.Completed is null && found.Record.Cancelled is null && await CanScheduleAsync(found.Project, found.Order, ct);
        var complete = edit && await work.CurrentStageIsAsync(found.Order, Installation, ct);
        return TaskView(found, edit, complete, photos);
    }

    private static SolarTaskView TaskView(TaskContext found, bool edit, bool complete, IReadOnlyList<SolarTaskPhoto> photos)
    {
        var row = found.Record;
        return new(ToTaskPlan(row), row.ProjectId, RecordCode.Format(found.Project.Number, "PF"), found.Project.Title, row.OrderId,
            found.Responsible, row.Version, row.Checklist, row.Report, row.Completed, found.CompletedBy, row.CompletionEventId,
            row.Cancelled, row.Cancellation, edit, complete, photos);
    }

    internal static SolarTaskPlan ToTaskPlan(SolarInstallationTask row) => new(row.Id, RecordCode.Format(row.Number, "IT"), row.Title,
        row.Team, row.Starts, row.Ends, row.Completed.HasValue);

    public async Task<Guid> SaveInstallationTaskAsync(Guid? id, SolarTaskInput input, IReadOnlyList<SolarFileInput> photos, CancellationToken ct)
    {
        Require();
        var key = id ?? input.Operation;
        if (key == Guid.Empty || input.Project == Guid.Empty) throw new InvalidData("Identifique o projeto e o envio da tarefa.");
        if (input.Day.Year is < 2000 or > 2100 || input.Minutes is < 15 or > 480 || input.Time.Ticks % TimeSpan.TicksPerMinute != 0
            || input.Time.Ticks + TimeSpan.FromMinutes(input.Minutes).Ticks >= TimeSpan.TicksPerDay)
            throw new InvalidData("Informe data, horário e duração de 15 a 480 minutos no mesmo dia.");
        var title = CompanyService.Text(input.Title, "Tarefa", 150);
        var team = CompanyService.Text(input.Team, "Equipe", 150);
        var checklist = CompanyService.Text(input.Checklist, "Checklist técnico", 1000, false);
        var report = CompanyService.Text(input.Report, "Relato técnico", 1500, false);
        if (photos.Count > 5 || photos.Sum(photo => (long)photo.Content.Length) > SolarSales.FileLimit)
            throw new InvalidData("Envie até cinco fotos, com no máximo 3 MB no total.");
        var attachments = new List<SolarFile>();
        foreach (var photo in photos)
        {
            var reviewed = (await VerifySolarAttachmentAsync(photo, "A evidência", ct))!;
            if (reviewed.Media == "application/pdf") throw new InvalidData("Envie fotos em PNG, JPEG ou WebP.");
            attachments.Add(reviewed);
        }
        var starts = new DateTimeOffset(input.Day.ToDateTime(input.Time), BrazilianOffset).ToUniversalTime();
        var ends = starts.AddMinutes(input.Minutes);
        var hash = Fingerprint(new { input.Project, title, team, starts, ends, checklist, report,
            Photos = attachments.Select(photo => new { photo.Name, Hash = Convert.ToHexString(SHA256.HashData(photo.Content)) }).ToArray() });
        await LockAsync(ct);
        var (project, order) = await ProjectDetailAsync(input.Project, ct);
        var row = await InstallationTasks.SingleOrDefaultAsync(item => item.Id == key && item.ProjectId == project.Id, ct);
        if (id.HasValue && row is null) throw new MissingRecord();
        if (!id.HasValue && row is not null) return Replay(row.Id, hash, row.CreateHash);
        if (!await CanScheduleAsync(project, order, ct)) throw new InvalidData("A tarefa exige um projeto registrado e uma instalação disponível.");
        if (row is not null) VerifyTaskVersion(row, input.Version);
        if (input.Day < project.Start) throw new InvalidData("A tarefa deve ser programada a partir do início do projeto.");
        var assignee = order.AssignedId!.Value;
        await work.ValidateAssignmentAsync(assignee, ct);
        if (await InstallationTasks.AnyAsync(task => task.Id != key && task.AssignedId == assignee && task.Cancelled == null
            && task.Starts < ends && task.Ends > starts, ct))
            throw new ConcurrentEdit("O responsável já tem uma tarefa neste horário.");
        var previousCount = attachments.Count == 0 ? 0 : await InstallationPhotos.CountAsync(photo => photo.TaskId == key, ct);
        if (previousCount + attachments.Count > 5) throw new InvalidData("A tarefa comporta até cinco fotos.");
        if (row is null)
        {
            if (await InstallationTasks.CountAsync(task => task.ProjectId == project.Id && task.Cancelled == null, ct) >= MaxInstallationTasks)
                throw new InvalidData("O projeto atingiu o limite de 100 tarefas ativas.");
            row = new() { Id = key, CompanyId = Company, BranchId = Branch, OrderId = order.Id, ProjectId = project.Id, CreateHash = hash };
            db.SolarInstallationTasks.Add(row);
        }
        else row.Version++;
        row.AssignedId = assignee;
        row.Title = title;
        row.Team = team;
        row.Starts = starts;
        row.Ends = ends;
        row.Checklist = checklist;
        row.Report = report;
        foreach (var attachment in attachments)
            db.SolarInstallationPhotos.Add(new() { CompanyId = Company, BranchId = Branch, TaskId = row.Id, Position = ++previousCount,
                Name = attachment.Name, Media = attachment.Media, Content = attachment.Content });
        await SaveInstallationChangeAsync(order.Id, row.Id, id.HasValue ? "solar.instalacao_editar" : "solar.instalacao_agendar", ct);
        return row.Id;
    }

    public async Task ChangeInstallationTaskAsync(Guid id, int version, bool complete, string? why, CancellationToken ct)
    {
        await LockAsync(ct);
        var found = await TaskRows.AsNoTracking().SingleOrDefaultAsync(row => row.Record.Id == id, ct) ?? throw new MissingRecord();
        var row = await InstallationTasks.SingleAsync(item => item.Id == id, ct);
        VerifyTaskVersion(row, version);
        if (!await CanScheduleAsync(found.Project, found.Order, ct)) throw new InvalidData("A instalação está indisponível para alterações.");
        if (complete)
        {
            if (!await work.CurrentStageIsAsync(found.Order, Installation, ct)) throw new InvalidData("A etapa de instalação precisa estar em andamento.");
            await work.ValidateAssignmentAsync(row.AssignedId, ct);
            if (row.Checklist.Length == 0 || row.Report.Length == 0) throw new InvalidData("Registre o checklist e o relato técnico antes de concluir.");
            row.Completed = DateTimeOffset.UtcNow;
            row.CompletedBy = Actor;
        }
        else
        {
            row.Cancellation = CompanyService.Text(why, "Motivo do cancelamento", 300);
            row.Cancelled = DateTimeOffset.UtcNow;
        }
        row.Version++;
        await SaveInstallationChangeAsync(row.OrderId, row.Id, complete ? "solar.instalacao_concluir" : "solar.instalacao_cancelar", ct);
    }

    private static void VerifyTaskVersion(SolarInstallationTask row, int version)
    {
        if (row.Version != version || row.Completed.HasValue || row.Cancelled.HasValue)
            throw new ConcurrentEdit("A tarefa foi alterada, concluída ou cancelada. Consulte a versão atual.");
    }

    private async Task SaveInstallationChangeAsync(Guid orderId, Guid id, string action, CancellationToken ct)
    {
        var order = await Within(db.Orders).SingleAsync(row => row.Id == orderId, ct);
        order.Version++;
        audit.Log(id, action);
        await db.SaveChangesAsync(ct);
    }

    public async Task<SolarFile> DownloadInstallationPhotoAsync(Guid id, Guid photoId, CancellationToken ct)
    {
        Require();
        if (!await TaskRows.AnyAsync(row => row.Record.Id == id, ct)) throw new MissingRecord();
        var photo = await InstallationPhotos.AsNoTracking().Where(row => row.Id == photoId && row.TaskId == id)
            .Select(row => new SolarFile(row.Name, row.Media, row.Content)).SingleOrDefaultAsync(ct) ?? throw new MissingRecord();
        audit.Log(id, "solar.instalacao_baixar_foto");
        await db.SaveChangesAsync(ct);
        return photo;
    }
}
