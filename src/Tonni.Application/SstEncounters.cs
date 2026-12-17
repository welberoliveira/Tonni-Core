using System.Globalization;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record SstEncounterInput(Guid? Worker, Guid? Order, Guid? Professional, string? Title, DateOnly? Day, string? Note,
    int Version = 0, Guid? Operation = null, string? Labels = null);
public sealed record SstEncounterTransition(int Version, string? Status, string? Reason);
public sealed record SstEncounterFilter(Guid? Worker, Guid? Order, Guid? Site, string? Search, string? Status, DateOnly? From, DateOnly? To,
    string? WorkerName = null, string? Label = null, string? CpfFilter = null, bool EntireHistory = false);
public sealed record SstEncounterSummary(Guid Id, ushort Number, string Worker, string Registration, string Establishment, string Professional,
    string Title, DateOnly Day, string Status, string Employer, string Labels, int Version, Guid? Order)
{
    public string Code => RecordCode.Format(Number, SstEncounters.Prefix);
    public string Stage => SstEncounters.StageLabel(Status);
    public SstEncounterEsocial? Esocial { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public SstEncounterBilling? Billing { get; init; }
}
public sealed record SstEncounterPage(IReadOnlyList<SstEncounterSummary> Rows, IReadOnlyDictionary<string, int> Counts, bool HasNext);
public sealed record SstEncounterOrigin(Guid Id, string Code, string Employer, Guid? Worker, Guid? Exam, string ExamType, DateOnly? ExamDay,
    SstExamReference? ScheduledExam = null);
public sealed record SstEncounterDetail(SstEncounter Record, IReadOnlyList<SstEncounterFile> Files, IReadOnlyList<SstRelationshipHistory> History, SstEncounterOrigin? Origin)
{
    public string Code => RecordCode.Format(Record.Number, SstEncounters.Prefix);
    public SstEncounterEsocial? Esocial { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public SstEncounterBilling? Billing { get; init; }
}
public sealed record SstEncounterReference(Guid Id, ushort Number, string Professional, string Status)
{
    public string Code => RecordCode.Format(Number, SstEncounters.Prefix);
}

public sealed partial class SstEncounters(TonniDb db, Access access, AccessService audit, SstStructure structure, WorkService work,
    IObjectStore storage, FileVerification verifier, IDataProtectionProvider? protection = null)
{
    public const string Prefix = "CL";
    public const string Triage = "Triagem";
    public const string Outpatient = "Ambulatório";
    public const string InQueue = "Aguardando atendimento";
    public const string Active = "Em atendimento";
    public const string Waiting = "Aguardando exames";
    public const string Final = "Finalizado";
    public const string Canceled = "Cancelado";
    public const int PageSize = 25;
    public static IReadOnlyList<string> Statuses { get; } = [Triage, Outpatient, InQueue, Active, Waiting, Final, Canceled];
    private Guid Company => access.CompanyId;
    private Guid Branch => access.BranchId;
    private Guid Actor => access.User.Id;
    public bool Reports => access.Unit.Can(Permission.Reports);
    private IQueryable<SstEncounter> Records => db.SstEncounters.Where(row => row.CompanyId == Company && row.BranchId == Branch);
    private IQueryable<SstEncounter> Visible => VisibleRows(db, access);
    private IQueryable<SstEncounterFile> Files => db.SstEncounterFiles.Where(row => row.CompanyId == Company && row.BranchId == Branch);
    private IQueryable<SstProfessional> Professionals => db.SstProfessionals.Where(row => row.CompanyId == Company && row.BranchId == Branch);

    public void Require()
    {
        structure.Require();
        access.Require(Permission.Clinical);
    }

    internal static IQueryable<SstEncounter> VisibleRows(TonniDb db, Access access)
    {
        var company = access.CompanyId;
        var branch = access.BranchId;
        var actor = access.User.Id;
        var admin = access.Unit.Administrator;
        return db.SstEncounters.Where(row => row.CompanyId == company && row.BranchId == branch && (admin || (!row.OrderId.HasValue
            ? row.RecorderId == actor : db.Orders.Any(order => order.Id == row.OrderId && order.CompanyId == company
                && order.BranchId == branch && order.AssignedId == actor))));
    }

    public static bool Editable(SstEncounter row) => row.Status is Triage or Outpatient or InQueue or Active or Waiting;
    public static IReadOnlyList<string> NextStatuses(string status) => status switch
    {
        Triage => [Outpatient, InQueue, Active, Canceled],
        Outpatient => [InQueue, Active, Canceled],
        InQueue => [Outpatient, Active, Canceled],
        Active => [Waiting, Final, Canceled],
        Waiting => [Active, Canceled],
        _ => []
    };
    public static string StageLabel(string status) => status switch
    {
        Triage or Outpatient or InQueue => "Preparação",
        Active or Waiting => "Atendimento",
        _ => "Encerramento"
    };

    public async Task<SstEncounterPage> ListAsync(SstEncounterFilter filter, int page, CancellationToken ct)
    {
        Require();
        var term = CompanyService.Text(filter.Search, "Busca", 150, false);
        var name = CompanyService.Text(filter.WorkerName, "Nome do trabalhador", 150, false);
        var label = CompanyService.Text(filter.Label, "Etiqueta", 40, false);
        var cpfHash = filter.CpfFilter is { Length: > 0 } ? ReadCpfFilter(filter.CpfFilter) : null;
        if (filter.EntireHistory && !filter.Worker.HasValue && name.Length == 0 && cpfHash is null)
            throw new InvalidData("Informe o trabalhador, seu nome ou o CPF para consultar todo o período.");
        if (!filter.EntireHistory && (filter.From > filter.To || filter.From is { Year: < 1000 } || filter.To is { Year: < 1000 }))
            throw new InvalidData("Informe um período válido com o início anterior ou igual ao fim.");
        var rows = Visible.AsNoTracking();
        if (filter.Worker.HasValue) rows = rows.Where(row => row.WorkerId == filter.Worker);
        if (filter.Order.HasValue) rows = rows.Where(row => row.OrderId == filter.Order);
        if (filter.Site.HasValue) rows = rows.Where(row => row.EstablishmentId == filter.Site);
        if (!filter.EntireHistory && filter.From.HasValue) rows = rows.Where(row => row.Day >= filter.From);
        if (!filter.EntireHistory && filter.To.HasValue) rows = rows.Where(row => row.Day <= filter.To);
        if (name.Length > 0) rows = rows.Where(row => row.Worker.Contains(name));
        if (label.Length > 0) rows = rows.Where(row => row.Labels.Contains(label));
        if (cpfHash is not null) rows = rows.Where(row => db.SstWorkers.Any(worker => worker.CompanyId == Company && worker.BranchId == Branch
            && worker.Id == row.WorkerId && worker.CpfHash == cpfHash));
        if (term.Length > 0)
        {
            var code = RecordCode.Parse(term, Prefix);
            rows = code.HasValue ? rows.Where(row => row.Number == code) : rows.Where(row => row.Worker.Contains(term)
                || row.Registration.Contains(term) || row.Professional.Contains(term) || row.Title.Contains(term));
        }
        if (!string.IsNullOrEmpty(filter.Status) && !Statuses.Contains(filter.Status)) throw new InvalidData("Selecione uma situação válida.");
        var counts = await rows.GroupBy(row => row.Status).Select(group => new { Status = group.Key, Count = group.Count() })
            .ToDictionaryAsync(row => row.Status, row => row.Count, ct);
        if (!string.IsNullOrEmpty(filter.Status)) rows = rows.Where(row => row.Status == filter.Status);
        var result = await rows.OrderByDescending(row => row.Day).ThenByDescending(row => row.Number).Skip((Math.Clamp(page, 1, 10000) - 1) * PageSize)
            .Take(PageSize + 1).Select(row => new SstEncounterSummary(row.Id, row.Number, row.Worker, row.Registration, row.Establishment, row.Professional,
                row.Title, row.Day, row.Status, row.Employer, row.Labels, row.Version, row.OrderId)).ToArrayAsync(ct);
        var pageRows = result.Take(PageSize).ToArray();
        var esocial = await EsocialAsync(pageRows.Select(row => row.Order).OfType<Guid>().Distinct().ToArray(), ct);
        var billing = await BillsAsync(pageRows.Select(row => row.Id).ToArray(), ct);
        await AuditAsync(Branch, "sst.prontuario_listar", ct);
        return new(pageRows.Select(row => row with { Esocial = row.Order is Guid order ? esocial.GetValueOrDefault(order) : null,
            Billing = billing.GetValueOrDefault(row.Id) }).ToArray(), counts, result.Length > PageSize);
    }

    public async Task<SstEncounterDetail> ReadAsync(Guid id, CancellationToken ct)
    {
        Require();
        var row = await Visible.AsNoTracking().SingleOrDefaultAsync(item => item.Id == id, ct) ?? throw new MissingRecord();
        var origin = row.OrderId is Guid order ? await OriginAsync(order, ct) : null;
        var files = await Files.AsNoTracking().Where(item => item.EncounterId == id).OrderBy(item => item.Created).ThenBy(item => item.Id).ToArrayAsync(ct);
        var history = await (from entry in db.Audit.AsNoTracking()
                             join author in db.Accounts.AsNoTracking() on entry.ActorId equals author.Id
                             where entry.CompanyId == Company && entry.BranchId == Branch && entry.EntityId == id
                                && (entry.Action == "sst.prontuario_cadastrar" || entry.Action == "sst.prontuario_editar"
                                    || entry.Action == "sst.prontuario_situacao" || entry.Action == "sst.prontuario_anexar"
                                    || entry.Action == "sst.prontuario_cobrar" && MayReadBilling)
                             orderby entry.Created descending, entry.Id descending
                             select new SstRelationshipHistory(entry.Action, author.Name, entry.Created, entry.Detail)).Take(100).ToArrayAsync(ct);
        await AuditAsync(id, "sst.prontuario_consultar", ct);
        var esocial = row.OrderId is Guid sourceOrder ? (await EsocialAsync([sourceOrder], ct)).GetValueOrDefault(sourceOrder) : null;
        var bill = (await BillsAsync([id], ct)).GetValueOrDefault(id);
        return new(row, files, history, origin) { Esocial = esocial, Billing = bill };
    }

    public async Task<SstEncounterOrigin> OriginAsync(Guid id, CancellationToken ct)
    {
        Require();
        var order = await work.GetAsync(id, false, ct);
        var exam = order.History.LastOrDefault(item => item.Stage == "exames" && !item.Held);
        var values = WorkService.Parse(exam?.Values ?? "{}");
        var date = DateOnly.TryParseExact(values.GetValueOrDefault("data"), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day)
            ? day : (DateOnly?)null;
        return new(order.Order.Id, order.Order.Number, order.Client, order.SstExposure?.WorkerId ?? order.SstExam?.Worker,
            exam?.Id, values.GetValueOrDefault("tipo") ?? "", date, order.SstExam);
    }

    public Task<Guid?> ManagedProfessionalAsync(CancellationToken ct)
    {
        Require();
        return db.SstClinicalGrants.AsNoTracking().Where(row => row.CompanyId == Company && row.BranchId == Branch && row.AccountId == Actor)
            .Select(row => (Guid?)row.ProfessionalId).SingleOrDefaultAsync(ct);
    }

    public async Task<IReadOnlyList<SstClinicalPerson>> ProfessionalsAsync(Guid? current, CancellationToken ct)
    {
        var own = await ManagedProfessionalAsync(ct);
        return await Professionals.AsNoTracking().Where(row => row.Id == current || row.Active && row.Credential != ""
            && row.Category == SstClinicalGrant.ClinicalCategory && (!own.HasValue || row.Id == own)).OrderBy(row => row.Name)
            .Select(row => new SstClinicalPerson(row.Id, row.Name, row.Credential, row.ExpiresOn)).ToArrayAsync(ct);
    }

    public async Task<Guid> SaveAsync(Guid? id, SstEncounterInput input, Upload? upload, CancellationToken ct)
    {
        Require();
        await LockClinicalWriteAsync(db, access, ct);
        var operation = input.Operation is Guid request && request != Guid.Empty ? request : Guid.NewGuid();
        if (!id.HasValue && await Visible.AsNoTracking().Where(row => row.OperationId == operation && row.RecorderId == Actor)
                .Select(row => (Guid?)row.Id).SingleOrDefaultAsync(ct) is Guid prior) return prior;
        var day = input.Day ?? throw new InvalidData("Informe a data do atendimento.");
        if (day.Year < 1000 || day > SstTrainings.Today) throw new InvalidData("Informe uma data de atendimento válida até hoje.");
        var row = id.HasValue ? await FindAsync(id.Value, ct) : new SstEncounter
        { CompanyId = Company, BranchId = Branch, RecorderId = Actor, OperationId = operation, Status = Triage };
        if (id.HasValue)
        {
            if (row.Version != input.Version) throw new ConcurrentEdit();
            if (!Editable(row)) throw new InvalidData("O atendimento encerrado está disponível para consulta.");
            if (input.Worker != row.WorkerId || input.Order != row.OrderId) throw new InvalidData("Trabalhador e ordem são definidos na abertura.");
        }
        else await CaptureOriginAsync(row, input, ct);
        var professional = await ResponsibleAsync(input.Professional, row.EstablishmentId, day, ct);
        row.ProfessionalId = professional.Id;
        row.Professional = professional.Name;
        row.Credential = professional.Credential;
        row.Title = CompanyService.Text(input.Title, "Atendimento", 150);
        row.Note = CompanyService.Text(input.Note, "Anotações clínicas", 8000, false);
        if (input.Labels is not null) row.Labels = NormalizeLabels(input.Labels);
        row.Day = day;
        var data = upload is null ? null : await SstPrevention.ReadEvidenceAsync(upload, verifier, false, ct);
        if (data is not null && data.Media != "application/pdf" && !data.Media.StartsWith("image/", StringComparison.Ordinal))
            throw new InvalidData("Selecione um PDF ou uma imagem para o prontuário.");
        if (id.HasValue) row.Version++;
        else
        {
            var next = (await Records.Select(item => (int?)item.Number).MaxAsync(ct) ?? 0) + 1;
            if (next > ushort.MaxValue) throw new InvalidData("A sequência de atendimentos chegou ao limite.");
            row.Number = (ushort)next;
            db.SstEncounters.Add(row);
        }
        string? objectKey = null;
        try
        {
            if (data is not null && !await Files.AnyAsync(item => item.EncounterId == row.Id && item.OperationId == operation, ct))
            {
                objectKey = $"{Company:N}/{Branch:N}/sst-prontuario/{Guid.NewGuid():N}";
                await storage.PutAsync(objectKey, data.Bytes, data.Media, ct);
                db.SstEncounterFiles.Add(new() { CompanyId = Company, BranchId = Branch, EncounterId = row.Id, OperationId = operation,
                    Name = data.Name, MediaType = data.Media, ObjectKey = objectKey, Author = Author(), Created = DateTimeOffset.UtcNow });
                audit.Log(row.Id, "sst.prontuario_anexar");
            }
            await AuditAsync(row.Id, id.HasValue ? "sst.prontuario_editar" : "sst.prontuario_cadastrar", ct);
        }
        catch
        {
            if (objectKey is not null)
            {
                try { await storage.DeleteAsync(objectKey, CancellationToken.None); }
                catch (Amazon.Runtime.AmazonServiceException) { /* A reference is required to retrieve the private object. */ }
            }
            throw;
        }
        return row.Id;
    }

    public async Task ChangeAsync(Guid id, SstEncounterTransition input, CancellationToken ct)
    {
        Require();
        await LockClinicalWriteAsync(db, access, ct);
        var row = await FindAsync(id, ct);
        if (row.Version != input.Version) throw new ConcurrentEdit();
        if (input.Status is not string status || !NextStatuses(row.Status).Contains(status)) throw new InvalidData("Selecione uma transição disponível.");
        if (status == Final)
        {
            if (string.IsNullOrWhiteSpace(row.Note)) throw new InvalidData("Registre a anotação clínica antes de finalizar.");
            await ResponsibleAsync(row.ProfessionalId, row.EstablishmentId, row.Day, ct);
            if (row.OrderId is Guid order)
            {
                var origin = await OriginAsync(order, ct);
                if (!origin.Exam.HasValue || origin.ExamDay > SstTrainings.Today)
                    throw new InvalidData("Registre o exame ocupacional realizado antes de finalizar.");
                row.ExamEventId = origin.Exam;
                row.ExamType = origin.ExamType;
                row.ExamDay = origin.ExamDay;
            }
        }
        if (status == Canceled)
            row.CancellationReason = CompanyService.Text(input.Reason, "Motivo", 400);
        if (status is Final or Canceled) row.ClosedAt = DateTimeOffset.UtcNow;
        SetStatus(row, status);
        await db.SaveChangesAsync(ct);
    }

    public async Task<SstPreventionFile> DownloadAsync(Guid id, Guid file, CancellationToken ct)
    {
        Require();
        if (!await Visible.AnyAsync(row => row.Id == id, ct)) throw new MissingRecord();
        var item = await Files.AsNoTracking().SingleOrDefaultAsync(row => row.Id == file && row.EncounterId == id, ct) ?? throw new MissingRecord();
        var content = await storage.GetAsync(item.ObjectKey, ct) ?? throw new MissingRecord();
        await AuditAsync(id, "sst.prontuario_baixar", ct);
        return new(content, item.Name, item.MediaType);
    }

    public async Task<SstPreventionFile> ReportAsync(Guid id, CancellationToken ct)
    {
        Require();
        access.Require(Permission.Reports);
        var detail = await ReadAsync(id, ct);
        var row = detail.Record;
        if (row.Status != Final) throw new InvalidData("Finalize o atendimento antes de gerar o PDF do prontuário.");
        var lines = new List<string> { $"{detail.Code} · {row.Title}", $"Trabalhador: {row.Worker} · {row.Registration}",
            $"Empregador: {row.Employer} · {row.Establishment}", $"Atendimento em {row.Day:dd/MM/yyyy}",
            $"Profissional: {row.Professional} · {row.Credential}" };
        if (detail.Origin is { } origin) lines.Add($"Ordem: {origin.Code} · Exame: {row.ExamType} · {row.ExamDay:dd/MM/yyyy}");
        lines.AddRange(["", "Anotações clínicas", row.Note]);
        lines.AddRange(detail.Files.Select(file => $"Anexo: {file.Name}"));
        await AuditAsync(id, "sst.prontuario_exportar", ct);
        return new(PdfReport.Create("Prontuário de SST", lines), $"{detail.Code}.pdf");
    }

    internal static async Task LockClinicalWriteAsync(TonniDb db, Access access, CancellationToken ct, bool requireReports = false, bool requireFinance = false)
    {
        access.Require(Permission.Operations);
        access.Require(Permission.Clinical);
        if (!await DbScope.LockActiveBranchAsync(db, access.CompanyId, access.BranchId, ct)) throw new MissingRecord();
        var membership = await db.Memberships.AsNoTracking().Where(row => row.CompanyId == access.CompanyId && row.BranchId == access.BranchId
            && row.AccountId == access.User.Id && row.Active).Select(row => new { row.Permissions, row.Role }).SingleOrDefaultAsync(ct);
        var permissions = membership?.Permissions;
        if (permissions?.Contains(Permission.Operations) != true || !permissions.Contains(Permission.Clinical)
            || requireReports && !permissions.Contains(Permission.Reports)
            || requireFinance && (!permissions.Contains(Permission.Finance) || membership?.Role != Roles.Administrator)
            || (await SstClinicalAccess.RestrictedBranchesAsync(db, access.User.Id, ct)).Contains(access.BranchId)) throw new AccessDenied();
    }

    internal static Task<SstEncounterReference?> ForOrderAsync(TonniDb db, Guid company, Guid branch, Guid order, CancellationToken ct) =>
        db.SstEncounters.AsNoTracking().Where(row => row.CompanyId == company && row.BranchId == branch && row.OrderId == order && row.Status != Canceled)
            .Select(row => new SstEncounterReference(row.Id, row.Number, row.Professional, row.Status)).SingleOrDefaultAsync(ct);

    public static (string Key, string Value)[] StageFields(SstEncounterReference? encounter) => encounter is { Status: Final }
        ? [("registro", "Prontuário " + encounter.Code), ("profissional", encounter.Professional)] : [];

    private async Task CaptureOriginAsync(SstEncounter row, SstEncounterInput input, CancellationToken ct)
    {
        if (input.Worker is not Guid worker || worker == Guid.Empty) throw new InvalidData("Selecione o trabalhador.");
        var person = await structure.GetAsync(SstStructure.Workers, worker, ct);
        if (!person.Active) throw new InvalidData("Selecione um trabalhador ativo da filial.");
        var site = await structure.ActiveEstablishmentAsync(person.Form.Parent, ct);
        var employer = await (from local in db.ClientUnits.AsNoTracking() join client in db.Clients.AsNoTracking() on local.ClientId equals client.Id
                              where local.Id == site.ClientUnitId && local.CompanyId == Company && local.BranchId == Branch
                              select client.Name).SingleAsync(ct);
        if (input.Order is Guid orderId)
        {
            var order = await work.GetAsync(orderId, false, ct);
            if (order.Order.Archived) throw new InvalidData("Restaure a ordem antes de vincular um atendimento.");
            if (order.Order.ClientUnitId != site.ClientUnitId || (order.SstExposure?.WorkerId ?? order.SstExam?.Worker) is Guid linked && linked != person.Id)
                throw new InvalidData("Selecione o trabalhador vinculado à ordem do mesmo empregador.");
            if (await Records.AnyAsync(item => item.OrderId == orderId && item.Status != Canceled, ct))
                throw new InvalidData("Esta ordem já tem um atendimento vinculado.");
            if (order.SstExposure is { } saved)
            {
                employer = saved.Employer;
                row.Worker = saved.Worker;
                row.Registration = saved.Registration;
                row.Establishment = saved.Establishment;
                row.EstablishmentId = saved.EstablishmentId;
            }
            row.OrderId = orderId;
        }
        row.WorkerId = person.Id;
        row.Employer = employer;
        if (row.EstablishmentId != Guid.Empty) return;
        row.Worker = person.Title;
        row.Registration = person.Form.Code ?? "";
        row.Establishment = site.Name;
        row.EstablishmentId = site.Id;
    }

    private async Task<SstProfessional> ResponsibleAsync(Guid? id, Guid site, DateOnly day, CancellationToken ct)
    {
        if (id is not Guid responsible || responsible == Guid.Empty) throw new InvalidData("Selecione o profissional responsável.");
        var own = await ManagedProfessionalAsync(ct);
        if (own.HasValue && responsible != own) throw new InvalidData("Selecione o profissional vinculado à sua autorização clínica.");
        var person = await Professionals.AsNoTracking().SingleOrDefaultAsync(row => row.Id == responsible, ct) ?? throw new MissingRecord();
        var employer = await db.SstEstablishments.AsNoTracking().Where(row => row.Id == site && row.CompanyId == Company && row.BranchId == Branch)
            .Select(row => row.ClientUnitId).SingleAsync(ct);
        if (!person.Active || person.Category != SstClinicalGrant.ClinicalCategory || person.Credential.Length == 0 || person.ExpiresOn < day
            || person.ClientUnitId.HasValue && person.ClientUnitId != employer)
            throw new InvalidData("Selecione um profissional de Medicina ativo, com credencial válida na data e autorizado para este empregador.");
        return person;
    }

    private async Task<SstEncounter> FindAsync(Guid id, CancellationToken ct) =>
        await Visible.SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
    private string Author() => access.User.Name[..Math.Min(150, access.User.Name.Length)];
    private async Task AuditAsync(Guid id, string action, CancellationToken ct)
    {
        audit.Log(id, action);
        await db.SaveChangesAsync(ct);
    }
}
