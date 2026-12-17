using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record SstTrainingInput(Guid? Site, Guid? Course, string? Title, string? Acronym, string? ClassName, string? Instructor,
    DateOnly? Day, decimal? Hours, DateOnly? Expires, string? Curriculum, Guid[]? Workers, string? RequestNote, int Version = 0, Guid? Operation = null, Guid? InstructorId = null);
public sealed record SstTrainingFilter(Guid? Site, Guid? Worker, string? Search, string? Status, DateOnly? From, DateOnly? To, bool Requests = false);
public sealed record SstTrainingAttendance(int Version, Guid[]? Present);
public sealed record SstTrainingCancel(int Version, string? Reason);
public sealed record SstTrainingDetail(SstTraining Record, IReadOnlyList<SstTrainingParticipant> Participants, IReadOnlyList<SstTrainingFile> Files,
    Guid? InstructorId, bool FromPortal = false)
{
    public SstTrainingInput ToInput() => new(Record.EstablishmentId, Record.CourseId, Record.Title, Record.Acronym, Record.ClassName,
        Record.Instructor, Record.Status == SstTrainings.Requested ? Record.RequestedFor : Record.Day, Record.Hours == 0 ? null : Record.Hours,
        Record.ExpiresOn, Record.Curriculum, Participants.Select(person => person.WorkerId).ToArray(), Record.RequestNote, Record.Version, InstructorId: InstructorId);
}
public sealed record SstTrainingPerson(SstTraining Training, SstTrainingParticipant Participant);
public sealed record SstTrainingTotals(int Requested, int Planned, int Held, int Canceled);
public enum SstTrainingMode { New, Request, Edit, Schedule }

public sealed partial class SstTrainings(TonniDb db, SstStructure structure, Access access, AccessService audit,
    IObjectStore storage, FileVerification verifier, SstRelationships relationships)
{
    public const string Requested = "Solicitada";
    public const string Planned = "Programada";
    public const string Held = "Realizada";
    public const string Canceled = "Cancelada";
    public const int PageSize = 25;
    public const string Prefix = "TR";
    public static IReadOnlyList<string> Statuses { get; } = [Requested, Planned, Held, Canceled];
    private static readonly CultureInfo Portuguese = CultureInfo.GetCultureInfo("pt-BR");
    private static readonly TimeZoneInfo SaoPaulo = TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo");
    public static DateOnly Today => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, SaoPaulo).DateTime);
    private Guid Company => access.CompanyId;
    private Guid Branch => access.BranchId;
    public bool Administrator => access.Unit.Administrator;
    public bool CanReport => access.Unit.Can(Permission.Reports);
    public void Require() => structure.Require();
    public void RequireAdmin() { Require(); access.RequireAdmin(); }
    public void RequireReport() { Require(); access.Require(Permission.Reports); }
    public bool CanManage(SstTraining row) => Administrator || row.ResponsibleId == access.User.Id;
    public bool MayEdit(SstTraining row) => (row.Status == Requested || row.Status == Planned) && CanManage(row);
    public static string Code(SstTraining row) => RecordCode.Format(row.Number, Prefix);
    public async Task<IReadOnlyList<SstInstructorChoice>> AvailableInstructorsAsync(Guid establishment, Guid? model, DateOnly? day, CancellationToken ct)
    {
        Require();
        var site = await structure.ActiveEstablishmentAsync(establishment, ct);
        if (model is Guid id)
        {
            var course = await CourseAsync(id, ct);
            if (course.EstablishmentId != site.Id || !course.Active) throw new InvalidData("Selecione um modelo ativo do estabelecimento.");
        }
        if (day is { Year: < 1000 }) throw new InvalidData("Informe uma data válida para a turma.");
        return (await relationships.InstructorChoicesAsync(null, ct)).Where(row => row.Covers(site.ClientUnitId, site.StateCode, model, day ?? Today)).ToArray();
    }

    public async Task<IReadOnlyList<SstTraining>> ListAsync(SstTrainingFilter filter, int page, CancellationToken ct)
    {
        Require();
        return await Filtered(filter).OrderByDescending(row => row.Day).ThenByDescending(row => row.Number)
            .Skip(Offset(page)).Take(PageSize).ToArrayAsync(ct);
    }

    public async Task<IReadOnlyList<SstTraining>> CalendarAsync(SstTrainingFilter filter, DateOnly month, CancellationToken ct)
    {
        Require();
        var end = new DateOnly(month.Year, month.Month, DateTime.DaysInMonth(month.Year, month.Month));
        var rows = await Filtered(filter with { From = month, To = end })
            .Where(row => row.Status == Planned || row.Status == Held).OrderBy(row => row.Day).ThenBy(row => row.Title).Take(501).ToArrayAsync(ct);
        if (rows.Length > 500) throw new InvalidData("Selecione um estabelecimento para reduzir o número de turmas no calendário.");
        return rows;
    }

    public async Task<IReadOnlyList<SstTrainingPerson>> PeopleAsync(SstTrainingFilter filter, int page, CancellationToken ct)
    {
        Require();
        var rows = from training in Filtered(filter)
                   join member in Local(db.SstTrainingParticipants).AsNoTracking() on training.Id equals member.TrainingId
                   where member.Active && (!filter.Worker.HasValue || member.WorkerId == filter.Worker)
                   orderby training.Day descending, training.Number descending, member.Worker, member.Id
                   select new SstTrainingPerson(training, member);
        var result = await rows.Skip(Offset(page)).Take(PageSize).ToArrayAsync(ct);
        await AuditAsync(Branch, "sst.treinamento_listar_pessoas", ct);
        return result;
    }

    public async Task<SstTrainingTotals> TotalsAsync(SstTrainingFilter filter, CancellationToken ct)
    {
        RequireReport();
        var summary = await Filtered(filter).GroupBy(_ => 1).Select(rows => new SstTrainingTotals(
            rows.Count(row => row.Status == Requested), rows.Count(row => row.Status == Planned),
            rows.Count(row => row.Status == Held), rows.Count(row => row.Status == Canceled))).SingleOrDefaultAsync(ct);
        await AuditAsync(Branch, "sst.treinamento_painel", ct);
        return summary ?? new(0, 0, 0, 0);
    }

    public async Task<SstTrainingDetail> ReadAsync(Guid id, CancellationToken ct)
    {
        Require();
        var row = await Local(db.SstTrainings).AsNoTracking().SingleOrDefaultAsync(item => item.Id == id, ct) ?? throw new MissingRecord();
        var workers = await Local(db.SstTrainingParticipants).AsNoTracking().Where(item => item.TrainingId == id && item.Active)
            .OrderBy(item => item.Worker).ThenBy(item => item.Registration).ToArrayAsync(ct);
        var files = await Local(db.SstTrainingFiles).AsNoTracking().Where(item => item.TrainingId == id)
            .OrderBy(item => item.Created).ThenBy(item => item.Id).ToArrayAsync(ct);
        var instructor = await Local(db.SstTrainingInstructors).AsNoTracking().Where(item => item.TrainingId == id)
            .Select(item => item.ProfessionalId).SingleOrDefaultAsync(ct);
        var portal = row.RequestedAt.HasValue && await Local(db.SstTrainingRequestPasses).AnyAsync(item => item.TrainingId == id, ct);
        await AuditAsync(id, "sst.treinamento_consultar", ct);
        return new(row, workers, files, instructor, portal);
    }

    public async Task<Guid> SaveAsync(Guid? id, SstTrainingMode mode, SstTrainingInput input, Upload? upload, CancellationToken ct)
    {
        Require();
        if (mode == SstTrainingMode.Schedule) access.RequireAdmin();
        await LockAsync(ct);
        var operation = input.Operation.GetValueOrDefault();
        if (operation == Guid.Empty) operation = Guid.NewGuid();
        if (!id.HasValue && await Local(db.SstTrainings).SingleOrDefaultAsync(row => row.OperationId == operation, ct) is { } previous)
        {
            if (!CanManage(previous)) throw new MissingRecord();
            return previous.Id;
        }
        var row = id.HasValue ? await FindAsync(id.Value, ct) : new SstTraining
        {
            CompanyId = Company, BranchId = Branch, ResponsibleId = access.User.Id, Responsible = Author(), OperationId = operation
        };
        if (!CanManage(row)) throw new AccessDenied();
        if (id.HasValue && row.Version != input.Version) throw new ConcurrentEdit();
        if (id.HasValue && !MayEdit(row)) throw new InvalidData("A turma encerrada está disponível para consulta.");
        if (mode == SstTrainingMode.Schedule && row.Status != Requested) throw new InvalidData("Selecione uma solicitação aberta.");
        var request = mode == SstTrainingMode.Request || mode == SstTrainingMode.Edit && row.Status == Requested;
        var site = await structure.ActiveEstablishmentAsync(input.Site, ct);
        if (id.HasValue && row.EstablishmentId != site.Id) throw new InvalidData("O estabelecimento é definido na abertura.");
        var course = input.Course is Guid model ? await CourseAsync(model, ct) : null;
        if (course is not null && (course.EstablishmentId != site.Id || !course.Active && row.CourseId != course.Id))
            throw new InvalidData("Selecione um modelo ativo do estabelecimento.");
        if (input.Day is { Year: < 1000 } || !request && !input.Day.HasValue) throw new InvalidData("Informe uma data válida para a turma.");
        var title = CompanyService.Text(string.IsNullOrWhiteSpace(input.Title) ? course?.Title : input.Title, "Título", 150);
        var day = input.Day ?? Today;
        var previousDay = row.Day;
        var previousCourse = row.CourseId;
        var group = course is not null ? await GroupAsync(course.GroupId, ct) : null;
        var instructor = request || !id.HasValue ? null : await Local(db.SstTrainingInstructors).SingleOrDefaultAsync(item => item.TrainingId == row.Id, ct);
        var instructorName = request ? null : input.InstructorId is Guid person
            ? instructor?.ProfessionalId == person && previousDay == day && previousCourse == course?.Id ? row.Instructor
                : await relationships.ResolveInstructorAsync(person, site, course?.Id, day, ct)
            : CompanyService.Text(input.Instructor, "Instrutor", 150);
        if (!request) await SetParticipantsAsync(row, site.Id, input.Workers, group?.RoleId, ct);
        if (request && input.InstructorId.HasValue) throw new InvalidData("Vincule o instrutor na programação da turma.");
        var notes = request ? CompanyService.Text(input.RequestNote, "Motivo ou observação", 1000, false) : row.RequestNote;
        if (request && upload is not null) throw new InvalidData("Anexe o certificado na ficha da turma programada.");
        var data = upload is null ? null : await SstPrevention.ReadEvidenceAsync(upload, verifier, false, ct);
        if (data is not null && data.Media != "application/pdf") throw new InvalidData("Envie um certificado ou comprovante em PDF.");
        row.EstablishmentId = site.Id;
        row.Establishment = site.Name;
        row.CourseId = course?.Id;
        row.Title = title;
        row.Day = day;
        row.Status = request ? Requested : Planned;
        if (request)
        {
            RecordRequest(row, title, input.Day, notes, Author(), DateTimeOffset.UtcNow);
        }
        else
        {
            row.Acronym = CompanyService.Text(string.IsNullOrWhiteSpace(input.Acronym) ? course?.Acronym : input.Acronym, "Sigla", 25, false);
            row.ClassName = CompanyService.Text(input.ClassName, "Turma", 100, false);
            row.Instructor = instructorName!;
            if (instructor is not null) instructor.ProfessionalId = input.InstructorId;
            else if (input.InstructorId.HasValue)
                db.SstTrainingInstructors.Add(new() { CompanyId = Company, BranchId = Branch, TrainingId = row.Id, ProfessionalId = input.InstructorId });
            row.Hours = CheckHours(input.Hours ?? course?.Hours);
            row.Curriculum = CompanyService.Text(string.IsNullOrWhiteSpace(input.Curriculum) ? course?.Curriculum : input.Curriculum, "Conteúdo", 2200, false);
            row.ExpiresOn = input.Expires ?? Renewal(day, course?.RenewalMonths);
            if (row.ExpiresOn < day) throw new InvalidData("O vencimento deve ser igual ou posterior à data da turma.");
        }
        if (id.HasValue) row.Version++;
        else
        {
            var next = (await Local(db.SstTrainings).Select(item => (int?)item.Number).MaxAsync(ct) ?? 0) + 1;
            if (next > ushort.MaxValue) throw new InvalidData("A sequência de turmas chegou ao limite.");
            row.Number = (ushort)next;
            db.SstTrainings.Add(row);
        }
        string? objectKey = null;
        try
        {
            if (data is not null && !await Local(db.SstTrainingFiles).AnyAsync(file => file.TrainingId == row.Id && file.OperationId == operation, ct))
            {
                objectKey = $"{Company:N}/{Branch:N}/sst-treinamentos/{Guid.NewGuid():N}";
                await storage.PutAsync(objectKey, data.Bytes, data.Media, ct);
                db.SstTrainingFiles.Add(new() { CompanyId = Company, BranchId = Branch, TrainingId = row.Id, OperationId = operation,
                    Name = data.Name, ObjectKey = objectKey, Author = Author(), Created = DateTimeOffset.UtcNow });
                audit.Log(row.Id, "sst.treinamento_anexar");
            }
            var action = mode == SstTrainingMode.Schedule ? "sst.treinamento_programar"
                : request ? "sst.treinamento_solicitar" : id.HasValue ? "sst.treinamento_editar" : "sst.treinamento_registrar";
            await AuditAsync(row.Id, action, ct);
        }
        catch
        {
            if (objectKey is not null)
            {
                try { await storage.DeleteAsync(objectKey, CancellationToken.None); }
                catch (Amazon.Runtime.AmazonServiceException) { /* Objects without a database link remain private. */ }
            }
            throw;
        }
        return row.Id;
    }

    public async Task CompleteAsync(Guid id, SstTrainingAttendance input, CancellationToken ct)
    {
        Require();
        await LockAsync(ct);
        var row = await FindAsync(id, ct);
        if (!CanManage(row)) throw new AccessDenied();
        if (row.Version != input.Version) throw new ConcurrentEdit();
        if (row.Status != Planned || row.Day > Today) throw new InvalidData("Conclua uma turma programada cuja data já chegou.");
        var members = await Local(db.SstTrainingParticipants).Where(item => item.TrainingId == id && item.Active).ToArrayAsync(ct);
        var present = (input.Present ?? []).ToHashSet();
        if (present.Count == 0 || present.Any(key => !members.Any(member => member.WorkerId == key)))
            throw new InvalidData("Selecione ao menos um participante presente da turma.");
        foreach (var member in members) member.Present = present.Contains(member.WorkerId);
        Close(row, Held, "");
        await AuditAsync(id, "sst.treinamento_realizar", ct);
    }

    public async Task CancelAsync(Guid id, SstTrainingCancel input, CancellationToken ct)
    {
        Require();
        await LockAsync(ct);
        var row = await FindAsync(id, ct);
        if (!CanManage(row)) throw new AccessDenied();
        if (row.Version != input.Version) throw new ConcurrentEdit();
        if (!MayEdit(row)) throw new InvalidData("A turma já foi encerrada.");
        Close(row, Canceled, CompanyService.Text(input.Reason, "Motivo do cancelamento", 400));
        await AuditAsync(id, "sst.treinamento_cancelar", ct);
    }

    public async Task<SstPreventionFile> FileAsync(Guid id, Guid file, CancellationToken ct)
    {
        RequireReport();
        var item = await Local(db.SstTrainingFiles).AsNoTracking().SingleOrDefaultAsync(row => row.TrainingId == id && row.Id == file, ct)
            ?? throw new MissingRecord();
        var bytes = await storage.GetAsync(item.ObjectKey, ct) ?? throw new MissingRecord();
        await AuditAsync(file, "sst.treinamento_baixar", ct);
        return new(bytes, item.Name);
    }

    public async Task<SstPreventionFile> CertificateAsync(Guid id, Guid worker, CancellationToken ct)
    {
        RequireReport();
        var row = await Local(db.SstTrainings).AsNoTracking().SingleOrDefaultAsync(item => item.Id == id, ct) ?? throw new MissingRecord();
        var person = await Local(db.SstTrainingParticipants).AsNoTracking().SingleOrDefaultAsync(
            member => member.TrainingId == id && member.WorkerId == worker && member.Active, ct) ?? throw new MissingRecord();
        if (row.Status != Held || person.Present != true) throw new InvalidData("O certificado exige presença confirmada em uma turma realizada.");
        var lines = new[] { $"{Code(row)} · {row.Title}", $"Turma: {row.ClassName}", $"Trabalhador: {person.Worker} · {person.Registration}",
            $"Estabelecimento: {row.Establishment}", $"Instrutor: {row.Instructor}", $"Data: {row.Day:dd/MM/yyyy}",
            $"Carga horária: {row.Hours.ToString("0.##", Portuguese)} h", $"Vencimento: {row.ExpiresOn:dd/MM/yyyy}",
            $"Participação registrada por {row.ClosedBy}", "", "Conteúdo", row.Curriculum };
        await AuditAsync(id, "sst.treinamento_certificado", ct);
        return new(PdfReport.Create("Certificado de participação", lines), $"{Code(row)}-certificado.pdf");
    }

    private async Task SetParticipantsAsync(SstTraining row, Guid site, Guid[]? selected, Guid? role, CancellationToken ct)
    {
        var keys = (selected ?? []).ToHashSet();
        if (keys.Count is < 1 or > 250) throw new InvalidData("Selecione entre 1 e 250 participantes.");
        var existing = await Local(db.SstTrainingParticipants).Where(item => item.TrainingId == row.Id).ToDictionaryAsync(item => item.WorkerId, ct);
        var linked = await (from worker in Local(db.SstWorkers)
                           join item in Local(db.Catalog) on worker.Id equals item.Id
                           where worker.EstablishmentId == site && keys.Contains(worker.Id) && (!role.HasValue || worker.RoleId == role)
                           select new { worker.Id, item.Active, item.Name, item.Code }).ToArrayAsync(ct);
        if (linked.Length != keys.Count || linked.Any(item => !item.Active && (!existing.TryGetValue(item.Id, out var member) || !member.Active)))
            throw new InvalidData("Selecione trabalhadores ativos do estabelecimento e da função do modelo, quando definida.");
        foreach (var entry in existing.Values) entry.Active = keys.Contains(entry.WorkerId);
        foreach (var worker in linked.Where(item => !existing.ContainsKey(item.Id)))
            db.SstTrainingParticipants.Add(new() { CompanyId = Company, BranchId = Branch, EstablishmentId = site, TrainingId = row.Id,
                WorkerId = worker.Id, Worker = worker.Name, Registration = worker.Code });
    }

    private IQueryable<SstTraining> Filtered(SstTrainingFilter filter)
    {
        if (filter.From is { Year: < 1000 } || filter.To is { Year: < 1000 } || filter.From > filter.To) throw new InvalidData("Confira o período.");
        var rows = Local(db.SstTrainings).AsNoTracking();
        if (filter.Requests) rows = rows.Where(row => row.RequestedAt != null);
        if (filter.Site.HasValue) rows = rows.Where(row => row.EstablishmentId == filter.Site);
        if (filter.Worker.HasValue) rows = rows.Where(row => Local(db.SstTrainingParticipants).Any(member => member.TrainingId == row.Id && member.WorkerId == filter.Worker && member.Active));
        if (filter.From.HasValue) rows = rows.Where(row => row.Day >= filter.From);
        if (filter.To.HasValue) rows = rows.Where(row => row.Day <= filter.To);
        if (!string.IsNullOrWhiteSpace(filter.Status)) rows = rows.Where(row => row.Status == filter.Status);
        var term = CompanyService.Text(filter.Search, "Busca", 150, false);
        if (term.Length == 0) return rows;
        var code = RecordCode.Parse(term, Prefix);
        return code.HasValue ? rows.Where(row => row.Number == code) : rows.Where(row =>
            row.Title.Contains(term) || row.Acronym.Contains(term) || row.ClassName.Contains(term) || row.RequestTitle.Contains(term));
    }

    private static decimal CheckHours(decimal? value) => value is > 0 and <= 999.99m && decimal.Round(value.Value, 2) == value
        ? value.Value : throw new InvalidData("Informe carga horária entre 0,01 e 999,99 horas.");
    private static DateOnly? Renewal(DateOnly day, int? months)
    {
        if (months is not int value) return null;
        try { return day.AddMonths(value); }
        catch (ArgumentOutOfRangeException) { throw new InvalidData("As datas da turma e de renovação ultrapassam o calendário."); }
    }
    private void Close(SstTraining row, string status, string note)
    {
        row.Status = status;
        row.ClosedBy = Author();
        row.ClosedAt = DateTimeOffset.UtcNow;
        row.CloseNote = note;
        row.Version++;
    }
    private static int Offset(int page) => (Math.Clamp(page, 1, 10000) - 1) * PageSize;
    private IQueryable<T> Local<T>(DbSet<T> set) where T : class, IBranchRecord => set.Where(row => row.CompanyId == Company && row.BranchId == Branch);
    private async Task<SstTraining> FindAsync(Guid id, CancellationToken ct) =>
        await Local(db.SstTrainings).SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
    private string Author() => access.User.Name[..Math.Min(150, access.User.Name.Length)];

    internal static void RecordRequest(SstTraining row, string title, DateOnly? date, string notes, string author, DateTimeOffset now)
    {
        row.RequestTitle = title;
        row.RequestedFor = date;
        row.RequestNote = notes;
        if (row.RequestedAt.HasValue) return;
        row.RequestedBy = author;
        row.RequestedAt = now;
    }
    private async Task LockAsync(CancellationToken ct)
    {
        if (!await DbScope.LockActiveBranchAsync(db, Company, Branch, ct)) throw new MissingRecord();
    }
    private async Task AuditAsync(Guid id, string action, CancellationToken ct)
    {
        audit.Log(id, action);
        await db.SaveChangesAsync(ct);
    }
}
