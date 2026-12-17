using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record SstExamInput(Guid? Worker, Guid? Order, Guid? Professional, string? Kind, DateOnly? Day,
    string? Origin, string? Procedure, int Version = 0, Guid? Operation = null);
public sealed record SstExamFilter(Guid? Worker, Guid? Order, Guid? Site, Guid? Group, string? Search, string? Kind, string? Status,
    DateOnly? From, DateOnly? To);
public sealed record SstExamTransition(int Version, string? Status, DateOnly? PerformedOn, string? Reason,
    SstHearingReading[]? Readings = null, string? Note = null);
public sealed record SstHearingReading(int Frequency, decimal? Right, decimal? Left);
public sealed record SstHearingResult(IReadOnlyList<SstHearingReading> Readings, string Note, string Author, DateTimeOffset Created);
public sealed record SstExamReference(Guid Id, ushort Number, Guid Worker, string Kind, string Status, DateOnly? PerformedOn)
{
    public string Code => RecordCode.Format(Number, SstExams.Prefix);
}
public sealed record SstExamRow(Guid Id, ushort Number, string Worker, string Registration, string Establishment, string Professional,
    string Kind, DateOnly Day, DateOnly? PerformedOn, string Status)
{
    public string Code => RecordCode.Format(Number, SstExams.Prefix);
    public string Procedure { get; init; } = "";
}
public sealed record SstExamPage(IReadOnlyList<SstExamRow> Rows, bool HasNext);
public sealed record SstExamDetail(SstExam Record, IReadOnlyList<SstRelationshipHistory> History, SstPcmsoExamOrigin? Program = null)
{
    public string Code => RecordCode.Format(Record.Number, SstExams.Prefix);
}

public sealed partial class SstExams(TonniDb db, Access access, AccessService audit, SstStructure structure, SstRelationships relationships, WorkService work)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    public const string Prefix = "EX";
    public const string Scheduled = "Agendado";
    public const string Invited = "Convocado";
    public const string Performed = "Realizado";
    public const string Absent = "Faltou";
    public const string Canceled = "Cancelado";
    public const string Pending = "pendentes";
    public const string Periodic = "Periódico";
    public const string Audiometry = "Audiometria";
    public const int PageSize = 25;
    public static IReadOnlyList<string> Kinds { get; } = ["Admissional", Periodic, "Retorno ao trabalho", "Mudança de risco", "Demissional", Audiometry];
    public static IReadOnlyList<string> Statuses { get; } = [Scheduled, Invited, Performed, Absent, Canceled];
    private Guid Company => access.CompanyId;
    private Guid Branch => access.BranchId;
    private Guid Actor => access.User.Id;
    private IQueryable<SstExam> Records => db.SstExams.Where(row => row.CompanyId == Company && row.BranchId == Branch);
    private IQueryable<SstExam> Visible => VisibleRows(db, access);
    public bool MayRecord => access.Unit.Can(Permission.Clinical);
    public bool MayPrint => access.Unit.Can(Permission.Reports);
    public void Require() => structure.Require();
    public static bool Editable(string status) => status is Scheduled or Invited or Absent;

    internal static IQueryable<SstExam> PendingRows(IQueryable<SstExam> rows) =>
        rows.Where(row => row.Status == Scheduled || row.Status == Invited || row.Status == Absent);

    internal static IQueryable<SstExam> VisibleRows(TonniDb db, Access access)
    {
        var company = access.CompanyId;
        var branch = access.BranchId;
        var actor = access.User.Id;
        var administrator = access.Unit.Administrator;
        return db.SstExams.Where(row => row.CompanyId == company && row.BranchId == branch && (administrator
            || (!row.OrderId.HasValue ? row.RecorderId == actor : db.Orders.Any(order => order.CompanyId == company
                && order.BranchId == branch && order.Id == row.OrderId && order.AssignedId == actor))));
    }

    public async Task<SstExamPage> ListAsync(SstExamFilter filter, int page, CancellationToken ct)
    {
        Require();
        var rows = Filtered(filter);
        var result = await ReadPageAsync(rows, page, ct);
        audit.Log(Branch, "sst.exame_listar");
        await db.SaveChangesAsync(ct);
        return result;
    }

    private IQueryable<SstExam> Filtered(SstExamFilter filter)
    {
        if (filter.From > filter.To || filter.From is { Year: < 1000 } || filter.To is { Year: < 1000 })
            throw new InvalidData("Informe um período válido.");
        var rows = Visible.AsNoTracking();
        if (filter.Worker.HasValue) rows = rows.Where(row => row.WorkerId == filter.Worker);
        if (filter.Order.HasValue) rows = rows.Where(row => row.OrderId == filter.Order);
        if (filter.Site.HasValue) rows = rows.Where(row => row.EstablishmentId == filter.Site);
        if (filter.Group.HasValue) rows = rows.Where(row => db.SstGroupWorkers.Any(member => member.CompanyId == row.CompanyId
            && member.BranchId == row.BranchId && member.GroupId == filter.Group && member.WorkerId == row.WorkerId));
        if (filter.From.HasValue) rows = rows.Where(row => (row.PerformedOn ?? row.Day) >= filter.From);
        if (filter.To.HasValue) rows = rows.Where(row => (row.PerformedOn ?? row.Day) <= filter.To);
        if (!string.IsNullOrEmpty(filter.Kind))
        {
            if (!Kinds.Contains(filter.Kind)) throw new InvalidData("Selecione um tipo de exame válido.");
            rows = rows.Where(row => row.Kind == filter.Kind);
        }
        if (filter.Status == Pending) rows = PendingRows(rows);
        else if (!string.IsNullOrEmpty(filter.Status))
        {
            if (!Statuses.Contains(filter.Status)) throw new InvalidData("Selecione uma situação válida.");
            rows = rows.Where(row => row.Status == filter.Status);
        }
        var term = CompanyService.Text(filter.Search, "Busca", 150, false);
        if (term.Length > 0)
        {
            var code = RecordCode.Parse(term, Prefix);
            rows = code.HasValue ? rows.Where(row => row.Number == code) : rows.Where(row => row.Worker.Contains(term)
                || row.Registration.Contains(term) || row.Role.Contains(term) || row.Kind.Contains(term) || row.Procedure.Contains(term));
        }
        return rows;
    }

    private static async Task<SstExamPage> ReadPageAsync(IQueryable<SstExam> rows, int page, CancellationToken ct)
    {
        var result = await rows.OrderByDescending(row => row.PerformedOn ?? row.Day).ThenByDescending(row => row.Number)
            .Skip((Math.Clamp(page, 1, 10000) - 1) * PageSize).Take(PageSize + 1)
            .Select(row => new SstExamRow(row.Id, row.Number, row.Worker, row.Registration, row.Establishment,
                row.Professional, row.Kind, row.Day, row.PerformedOn, row.Status) { Procedure = row.Procedure }).ToArrayAsync(ct);
        return new(result.Take(PageSize).ToArray(), result.Length > PageSize);
    }

    public async Task<SstExamDetail> ReadAsync(Guid id, CancellationToken ct)
    {
        Require();
        var row = await Visible.AsNoTracking().SingleOrDefaultAsync(item => item.Id == id, ct) ?? throw new MissingRecord();
        var history = await (from entry in db.Audit.AsNoTracking()
            join author in db.Accounts.AsNoTracking() on entry.ActorId equals author.Id
            where entry.CompanyId == Company && entry.BranchId == Branch && entry.EntityId == id
                && (entry.Action == "sst.exame_agendar" || entry.Action == "sst.exame_editar" || entry.Action == "sst.exame_situacao")
            orderby entry.Created descending, entry.Id descending
            select new SstRelationshipHistory(entry.Action, author.Name, entry.Created, entry.Detail)).Take(100).ToArrayAsync(ct);
        audit.Log(id, "sst.exame_consultar");
        await db.SaveChangesAsync(ct);
        var program = await (from source in db.SstPcmsoExams.AsNoTracking()
                             join revision in db.SstPcmsoRevisions on source.RevisionId equals revision.Id
                             join register in db.SstPcmsoPrograms on revision.ProgramId equals register.Id
                             where source.CompanyId == Company && source.BranchId == Branch && source.ExamId == id
                                && revision.CompanyId == Company && revision.BranchId == Branch && register.CompanyId == Company && register.BranchId == Branch
                             select new SstPcmsoExamOrigin(register.Id, revision.Id, register.Number, revision.Title, revision.Number, source.Protocol))
                            .SingleOrDefaultAsync(ct);
        return new(row, history, program);
    }

    public async Task<WorkView> OrderAsync(Guid order, CancellationToken ct)
    {
        Require();
        return await work.GetAsync(order, false, ct);
    }

    public async Task<Guid> SaveAsync(Guid? id, SstExamInput input, CancellationToken ct)
    {
        Require();
        await LockAsync(ct);
        var request = input.Operation is Guid operation && operation != Guid.Empty ? operation : Guid.NewGuid();
        if (!id.HasValue && await Visible.AsNoTracking().Where(row => row.RecorderId == Actor && row.OperationId == request)
            .Select(row => (Guid?)row.Id).SingleOrDefaultAsync(ct) is Guid prior) return prior;
        var day = input.Day ?? throw new InvalidData("Informe a data do exame.");
        if (day.Year < 1000) throw new InvalidData("Informe uma data de exame válida.");
        if (input.Kind is not { } kind || !Kinds.Contains(kind)) throw new InvalidData("Selecione um tipo de exame válido.");
        var row = id.HasValue ? await FindAsync(id.Value, ct) : new SstExam
            { CompanyId = Company, BranchId = Branch, RecorderId = Actor, OperationId = request, Status = Scheduled };
        if (id.HasValue)
        {
            if (input.Version != row.Version) throw new ConcurrentEdit();
            if (!Editable(row.Status)) throw new InvalidData("O exame encerrado está disponível para consulta.");
            if (input.Worker != row.WorkerId || input.Order != row.OrderId) throw new InvalidData("Trabalhador e ordem são definidos no agendamento.");
        }
        else
        {
            if (input.Worker is not Guid worker || worker == Guid.Empty) throw new InvalidData("Selecione o trabalhador.");
            var person = await structure.GetAsync(SstStructure.Workers, worker, ct);
            if (!person.Active) throw new InvalidData("Selecione um trabalhador ativo da filial.");
            var site = await structure.ActiveEstablishmentAsync(person.Form.Parent, ct);
            row.WorkerId = worker;
            row.Worker = person.Title;
            row.Registration = person.Form.Code ?? "";
            if (person.Form.Role is Guid role) row.Role = (await structure.GetAsync(SstStructure.Roles, role, ct)).Title;
            row.EstablishmentId = site.Id;
            row.Establishment = site.Name;
            row.Employer = await (from unit in db.ClientUnits.AsNoTracking() join client in db.Clients.AsNoTracking() on unit.ClientId equals client.Id
                where unit.Id == site.ClientUnitId && unit.CompanyId == Company && unit.BranchId == Branch select client.Name).SingleAsync(ct);
            if (input.Order is Guid orderId)
            {
                var order = await OrderAsync(orderId, ct);
                if (order.Order.Archived || order.Order.Closed.HasValue || order.History.Any(evento => evento.Stage == "exames" && !evento.Held)
                    || (order.Approvals?.Any(item => item.Stage == "exames" && item.Pending) ?? false))
                    throw new InvalidData("Vincule o exame antes de registrar ou enviar a etapa da ordem para aprovação.");
                if (order.Order.ClientUnitId != site.ClientUnitId || order.SstExposure is { } exposure
                    && (exposure.WorkerId != worker || exposure.EstablishmentId != site.Id))
                    throw new InvalidData("Selecione o trabalhador da ordem no mesmo estabelecimento.");
                if (order.SstExam is not null) throw new InvalidData("Esta ordem já tem um exame vinculado.");
                row.OrderId = orderId;
            }
        }
        if (input.Professional is not Guid professional || professional == Guid.Empty) throw new InvalidData("Selecione o profissional responsável.");
        var employer = await db.SstEstablishments.AsNoTracking().Where(site => site.Id == row.EstablishmentId && site.CompanyId == Company
            && site.BranchId == Branch).Select(site => site.ClientUnitId).SingleAsync(ct);
        var previousDay = row.Day;
        var procedure = CompanyService.Text(input.Procedure, "Procedimento previsto", 300, false);
        if (Editable(row.Status) && id.HasValue && (row.Day != day || row.Kind != kind || row.ProfessionalId != professional || row.Procedure != procedure))
        {
            row.Status = Scheduled;
            row.ConvokedAt = null;
        }
        row.Professional = await relationships.ResolveAsync(professional, employer, day, ct);
        row.ProfessionalId = professional;
        row.Kind = kind;
        row.Day = day;
        row.Origin = CompanyService.Text(input.Origin, "Origem da convocação", 150, false);
        row.Procedure = procedure;
        if (id.HasValue) row.Version++;
        else
        {
            var next = (await Records.Select(item => (int?)item.Number).MaxAsync(ct) ?? 0) + 1;
            if (next > ushort.MaxValue) throw new InvalidData("A sequência de exames chegou ao limite.");
            row.Number = (ushort)next;
            db.SstExams.Add(row);
        }
        var change = id.HasValue && previousDay != day ? $"Reagendado de {previousDay:dd/MM/yyyy} para {day:dd/MM/yyyy}" : null;
        audit.Log(row.Id, id.HasValue ? "sst.exame_editar" : "sst.exame_agendar", detail: change);
        await db.SaveChangesAsync(ct);
        return row.Id;
    }

    public async Task ChangeAsync(Guid id, SstExamTransition input, CancellationToken ct)
    {
        Require();
        if (input.Status == Performed) await SstEncounters.LockClinicalWriteAsync(db, access, ct);
        else await LockAsync(ct);
        var row = await FindAsync(id, ct);
        if (input.Version != row.Version) throw new ConcurrentEdit();
        if (input.Status != Performed && (input.PerformedOn.HasValue || input.Readings is { Length: > 0 } || !string.IsNullOrWhiteSpace(input.Note)))
            throw new InvalidData("Registre medições somente ao concluir a audiometria.");
        var previous = row.Status;
        string? reason = null;
        switch (input.Status)
        {
            case Invited when previous == Scheduled:
                row.ConvokedAt = DateTimeOffset.UtcNow;
                break;
            case Absent when previous is Scheduled or Invited && row.Day <= SstTrainings.Today:
            case Canceled when Editable(previous):
                reason = CompanyService.Text(input.Reason, "Motivo", 300);
                break;
            case Performed when previous is Scheduled or Invited:
                if (input.PerformedOn is not { Year: >= 1000 } day || day > SstTrainings.Today)
                    throw new InvalidData("Informe uma data de realização válida até hoje.");
                var employer = await db.SstEstablishments.AsNoTracking().Where(site => site.Id == row.EstablishmentId && site.CompanyId == Company
                    && site.BranchId == Branch).Select(site => site.ClientUnitId).SingleAsync(ct);
                await relationships.ResolveAsync(row.ProfessionalId, employer, day, ct);
                row.PerformedOn = day;
                if (row.Kind == Audiometry) SaveReadings(row.Id, input);
                else if (input.Readings is { Length: > 0 } || !string.IsNullOrWhiteSpace(input.Note))
                    throw new InvalidData("Os campos de medição são exclusivos da audiometria.");
                break;
            default:
                throw new InvalidData("Esta mudança de situação não está disponível para o exame.");
        }
        row.Status = input.Status;
        row.Version++;
        audit.Log(row.Id, "sst.exame_situacao", detail: reason is null ? $"{previous} → {row.Status}" : $"{previous} → {row.Status} · {reason}");
        await db.SaveChangesAsync(ct);
    }

    private void SaveReadings(Guid exam, SstExamTransition input)
    {
        var readings = input.Readings;
        if (readings is not { Length: >= 1 and <= 30 } || readings.Any(row => row is null || row.Frequency is < 1 or > 100000
            || row.Left is null && row.Right is null || row.Left is < -999 or > 999 || row.Right is < -999 or > 999)
            || readings.Select(row => row.Frequency).Distinct().Count() != readings.Length)
            throw new InvalidData("Informe até 30 frequências distintas em Hz, com pelo menos uma medição em dB por frequência.");
        db.SstAudiometries.Add(new() { CompanyId = Company, BranchId = Branch, ExamId = exam, AuthorId = Actor,
            Readings = JsonSerializer.Serialize(readings.OrderBy(row => row.Frequency), Json), Created = DateTimeOffset.UtcNow,
            Note = CompanyService.Text(input.Note, "Anotações da audiometria", 4000, false) });
        audit.Log(exam, "sst.audiometria_registrar");
    }

    public async Task<SstHearingResult> HearingAsync(Guid exam, CancellationToken ct)
    {
        Require();
        access.Require(Permission.Clinical);
        if (!await Visible.AsNoTracking().AnyAsync(row => row.Id == exam && row.Kind == Audiometry, ct)) throw new MissingRecord();
        var result = await (from row in db.SstAudiometries.AsNoTracking() join author in db.Accounts.AsNoTracking() on row.AuthorId equals author.Id
            where row.CompanyId == Company && row.BranchId == Branch && row.ExamId == exam select new { Row = row, author.Name }).SingleOrDefaultAsync(ct)
            ?? throw new MissingRecord();
        audit.Log(exam, "sst.audiometria_consultar");
        await db.SaveChangesAsync(ct);
        return new(JsonSerializer.Deserialize<SstHearingReading[]>(result.Row.Readings, Json) ?? [], result.Row.Note, result.Name, result.Row.Created);
    }

    public async Task<SstPreventionFile> InvitationAsync(Guid id, CancellationToken ct)
    {
        Require();
        access.Require(Permission.Reports);
        var detail = await ReadAsync(id, ct);
        var row = detail.Record;
        if (row.Status is not (Scheduled or Invited)) throw new InvalidData("A convocação está disponível para exames agendados ou convocados.");
        var lines = new[] { $"{detail.Code} · {row.Kind}", $"Trabalhador: {row.Worker} · {row.Registration}",
            $"Empregador: {row.Employer} · {row.Establishment}", $"Data agendada: {row.Day:dd/MM/yyyy}", $"Profissional: {row.Professional}",
            $"Procedimento previsto: {row.Procedure}", $"Origem da convocação: {row.Origin}", $"Situação: {row.Status}" };
        audit.Log(id, "sst.exame_convocacao_exportar");
        await db.SaveChangesAsync(ct);
        return new(PdfReport.Create(row.Status == Invited ? "Convocação para exame" : "Prévia de convocação para exame", lines), $"{detail.Code}.pdf");
    }

    internal static Task<SstExamReference?> ForOrderAsync(TonniDb db, Guid company, Guid branch, Guid order, CancellationToken ct) =>
        db.SstExams.AsNoTracking().Where(row => row.CompanyId == company && row.BranchId == branch && row.OrderId == order && row.Status != Canceled)
            .Select(row => new SstExamReference(row.Id, row.Number, row.WorkerId, row.Kind, row.Status, row.PerformedOn)).SingleOrDefaultAsync(ct);

    public static (string Key, string Value)[] StageFields(SstExamReference? reference) =>
        reference is { Status: Performed, PerformedOn: { } day } exam
        ? [("tipo", exam.Kind), ("data", day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture))] : [];

    private async Task LockAsync(CancellationToken ct)
    {
        if (!await DbScope.LockActiveBranchAsync(db, Company, Branch, ct)) throw new MissingRecord();
    }

    private async Task<SstExam> FindAsync(Guid id, CancellationToken ct) =>
        await Visible.SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
}
