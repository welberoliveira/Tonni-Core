using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record EsocialEventInput(Guid Operation, string? Kind = null, Guid? Employer = null, Guid? Source = null,
    string? Environment = null, string? WorkerDocument = null, int Version = 0, string? ReviewToken = null,
    Guid? AbsenceStartId = null, DateOnly? AbsenceEndOn = null);
public sealed record EsocialEventFilter(string? Search = null, string? Kind = null, Guid? Employer = null,
    string? Environment = null, string? Status = null, string? Establishment = null, string? Worker = null, string? Professional = null,
    string? ExamKind = null, string? Group = null, DateOnly? From = null, DateOnly? Through = null, bool IncludeInactive = false,
    int? PageSize = null, string? EmployerGroup = null);
public sealed record EsocialEventRow(Guid Id, ushort Number, string Kind, string Environment, string Reference, string Employer,
    string Status, string Protocol, int Revision,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] EsocialEventOrigin? Origin = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DateOnly? AbsenceEndOn = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] EsocialDeadline? Deadline = null)
{
    public string Code => RecordCode.Format(Number, SstEsocialEvents.Prefix);
}
public sealed record EsocialEventRevisionView(Guid Id, int Number, string Reviewer, string Status, string XmlId, string Protocol,
    string Receipt, string Reason, string PreviousReceipt, DateTimeOffset Updated, EsocialSource Source, IReadOnlyList<EsocialJobView> Attempts);
public sealed record EsocialEventDetail(EsocialEventRow Row, Guid EmployerId, Guid SourceId, int Version, EsocialSource Source,
    IReadOnlyList<EsocialEventRevisionView> Revisions, bool CanEdit, bool CanSend, bool CanQuery, bool CanCorrect, bool CanValidate,
    bool CanSign, bool Signing, Guid? AbsenceEndId = null, bool MayPrepareAbsenceEnd = false);
public sealed record EsocialEventPreview(EsocialSource Source, string Employer, string Environment, string Reviewer, string WorkerDocument,
    string? XmlId = null, string PreviousReceipt = "", string? ReviewToken = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] EsocialDeadline? Deadline = null);
public sealed record EsocialEventAction(Guid Operation, int Version, bool Confirmed = false, string? Reason = null);

public sealed partial class SstEsocialEvents(TonniDb db, Access access, AccessService audit, Product product, SstEsocialSources sources,
    SstEsocialEventXml layouts, IDataProtectionProvider protection, string? batchSchema)
{
    public const string Title = "Eventos do eSocial";
    public const string Prefix = "EV";
    public const string Draft = "Rascunho";
    public const string Validated = "Validado localmente";
    public const string Queued = "Envio na fila";
    public const string Pending = "Em processamento";
    public const string Accepted = "Aceito";
    public const string Rejected = "Rejeitado";
    public const string Uncertain = "Envio em verificação";
    public const string Stopped = "Envio bloqueado";
    public const string SignatureJob = "esocial.assinatura";
    public static IReadOnlyList<string> Statuses { get; } = [Draft, Validated, Queued, Pending, Accepted, Rejected, Uncertain, Stopped];
    private const int Size = 25;

    private Guid Company => access.CompanyId;
    private Guid Branch => access.BranchId;
    private IQueryable<T> Local<T>(DbSet<T> rows) where T : class, IBranchRecord => SstEsocialProfiles.Scope(rows, Company, Branch);
    private IQueryable<SstEsocialEventRevision> Revisions => Local(db.SstEsocialEventRevisions);
    private IQueryable<SstEsocialEvent> Events => VisibleEvents(db, access);

    internal static IQueryable<SstEsocialEvent> VisibleEvents(TonniDb db, Access access)
    {
        var company = access.CompanyId;
        var branch = access.BranchId;
        IQueryable<T> InBranch<T>(DbSet<T> rows) where T : class, IBranchRecord => SstEsocialProfiles.Scope(rows, company, branch);
        var orders = InBranch(db.Orders);
        var accidents = InBranch(db.SstAccidents);
        var absences = SstEsocialSources.AccidentAbsences(db, access, false);
        var reports = InBranch(db.SstTechnicalReports);
        return InBranch(db.SstEsocialEvents)
            .Where(row => row.Kind != SstEsocialSources.Exposure || access.Unit.Can(Permission.Reports))
            .Where(row => access.Unit.Administrator || row.CreatorId == access.User.Id
                && (row.Kind == SstEsocialSources.Medical && orders.Any(order => order.Id == row.OrderId && order.AssignedId == access.User.Id)
                    || row.Kind == SstEsocialSources.Accident && accidents.Any(accident => accident.Id == row.SourceId && accident.InvestigatorId == access.User.Id)
                    || row.Kind == SstEsocialSources.Absence && absences.Any(certificate => certificate.Id == row.SourceId)
                    || row.Kind == SstEsocialSources.Exposure && reports.Any(report => report.Id == row.SourceId && report.CreatorId == access.User.Id)));
    }

    internal static IQueryable<CurrentEventRevision> CurrentVisibleRevisions(TonniDb db, Access access)
    {
        access.Require(Permission.Operations);
        access.Require(Permission.Clinical);
        var revisions = SstEsocialProfiles.Scope(db.SstEsocialEventRevisions.AsNoTracking(), access.CompanyId, access.BranchId);
        var jobs = SstEsocialProfiles.Scope(db.Jobs.AsNoTracking(), access.CompanyId, access.BranchId);
        return from record in VisibleEvents(db, access).AsNoTracking()
               join revision in revisions on new { record.Id, Number = record.CurrentRevision }
                   equals new { Id = revision.EventId, revision.Number }
               join pending in jobs on revision.SendJobId equals (Guid?)pending.Id into sends
               from send in sends.DefaultIfEmpty()
               select new CurrentEventRevision
               {
                   Record = record, Revision = revision,
                   Status = revision.Status == Queued && send.Failed.HasValue ? Uncertain : revision.Status
               };
    }

    internal sealed class CurrentEventRevision
    {
        public required SstEsocialEvent Record { get; init; }
        public required SstEsocialEventRevision Revision { get; init; }
        public required string Status { get; init; }
    }

    public void Require()
    {
        if (product.Slug != "sst") throw new MissingRecord();
        access.Require(Permission.Operations);
        access.Require(Permission.Clinical);
    }

    public async Task<IReadOnlyList<EsocialEmployer>> EmployersAsync(CancellationToken ct)
    {
        Require();
        return await SstEsocialProfiles.Employers(db, Company, Branch).Where(row => row.Active && row.Document != null)
            .OrderBy(row => row.Name).ThenBy(row => row.Id).ToArrayAsync(ct);
    }

    public async Task<(IReadOnlyList<EsocialEventRow> Rows, bool HasNext)> ListAsync(EsocialEventFilter input, int page, bool returns, CancellationToken ct)
    {
        Require();
        var specialized = !returns && input.Kind is SstEsocialSources.Medical or SstEsocialSources.Exposure;
        var size = specialized ? NormalizePageSize(input.PageSize) : Size;
        var skip = (Math.Clamp(page, 1, 3000) - 1) * size;
        var rows = FilterEvents(input, returns);
        var found = specialized
            ? await ReadSpecializedAsync(rows, input, skip, size + 1, ct)
            : (await rows.OrderByDescending(row => row.SequenceNumber).Skip(skip).Take(size + 1).ToArrayAsync(ct))
                .Select(row => new EsocialEventRow(row.Id, row.SequenceNumber, row.Kind, row.Environment,
                    row.Reference, row.Employer, row.Status, row.Protocol, row.Revision, null, row.AbsenceEndOn,
                    TryReadDeadline(row.Kind, row.RevisionId, row.Snapshot, row.AccidentXml))).ToArray();

        audit.Log(Branch, returns ? "sst.esocial_retornos_listar" : "sst.esocial_eventos_listar");
        await db.SaveChangesAsync(ct);
        return (found.Take(size).ToArray(), found.Length > size);
    }

    private IQueryable<EventCandidate> FilterEvents(EsocialEventFilter input, bool returns)
    {
        var employers = SstEsocialProfiles.Employers(db, Company, Branch);
        var activeReports = Local(db.SstTechnicalReports).AsNoTracking().Where(row => row.Active);
        var rows = from entry in CurrentVisibleRevisions(db, access)
                   let record = entry.Record
                   let revision = entry.Revision
                   join employer in employers on record.EmployerId equals employer.Id
                   where !returns || revision.SendJobId != null || record.CurrentRevision > 1
                   select new EventCandidate
                   {
                       Id = record.Id, SequenceNumber = record.SequenceNumber, Kind = record.Kind, Environment = record.Environment,
                       Reference = record.Reference, Employer = employer.Name, Protocol = revision.Protocol,
                       Status = entry.Status,
                       EmployerId = record.EmployerId, Revision = record.CurrentRevision, RevisionId = revision.Id, Snapshot = revision.SourceSnapshot,
                       AccidentXml = record.Kind == SstEsocialSources.Accident ? revision.Xml : "",
                       SourceId = record.SourceId, EmployerGroup = employer.Group, AbsenceEndOn = record.AbsenceEndOn,
                       OrderId = record.OrderId, Created = record.Created,
                       Active = employer.Active && activeReports.Any(report => report.Id == record.SourceId
                           && report.ClientUnitId == record.EmployerId)
                   };
        if (input.Kind is { Length: > 0 }) rows = rows.Where(row => row.Kind == input.Kind);
        if (input.Employer.HasValue) rows = rows.Where(row => row.EmployerId == input.Employer);
        if (input.Environment is { Length: > 0 }) rows = rows.Where(row => row.Environment == input.Environment);
        if (input.Status is { Length: > 0 }) rows = rows.Where(row => row.Status == input.Status);
        if (!returns && input.Kind == SstEsocialSources.Medical && !string.IsNullOrWhiteSpace(input.EmployerGroup))
        {
            var group = CompanyService.Text(input.EmployerGroup, "Grupo de empregadores", 150);
            rows = rows.Where(row => row.EmployerGroup == group);
        }
        var term = input.Search?.Trim();
        if (!string.IsNullOrWhiteSpace(term))
        {
            var sequence = RecordCode.Parse(term, Prefix);
            rows = rows.Where(row => row.Employer.Contains(term) || row.Reference.Contains(term) || row.Protocol.Contains(term)
                || sequence != null && row.SequenceNumber == sequence);
        }
        if (!returns && input.Kind == SstEsocialSources.Exposure && !input.IncludeInactive) rows = rows.Where(row => row.Active);
        return rows;
    }

    public async Task<EsocialEventDetail> DetailAsync(Guid id, CancellationToken ct)
    {
        Require();
        var record = await FindAsync(id, ct);
        var (profile, employer, check) = await SstEsocialProfiles.ForEmployerAsync(db, Company, Branch, record.EmployerId, ct, record.Environment);
        var revisions = await Revisions.AsNoTracking().Where(row => row.EventId == id).OrderByDescending(row => row.Number).ToArrayAsync(ct);
        var current = revisions.First();
        var linkedJobs = Local(db.SstEsocialEventJobs).AsNoTracking();
        var jobs = Local(db.Jobs).AsNoTracking();
        var attempts = await (from revision in Revisions.AsNoTracking().Where(row => row.EventId == id)
                              join job in jobs on revision.SendJobId equals (Guid?)job.Id
                              select new { Revision = revision.Id, Job = job }).Concat(
                             from revision in Revisions.AsNoTracking().Where(row => row.EventId == id)
                             join link in linkedJobs on revision.Id equals link.RevisionId
                             join job in jobs on link.Id equals job.Id
                             select new { Revision = revision.Id, Job = job }).ToArrayAsync(ct);
        var history = revisions.Select(revision => new EsocialEventRevisionView(revision.Id, revision.Number, revision.Reviewer,
            revision.Status == Queued && attempts.Any(item => item.Job.Id == revision.SendJobId && item.Job.Failed.HasValue) ? Uncertain : revision.Status,
            revision.XmlId, revision.Protocol, revision.Receipt, revision.Reason, revision.PreviousReceipt, revision.Updated, Snapshot(revision),
            attempts.Where(item => item.Revision == revision.Id).OrderByDescending(item => item.Job.Available)
                .Select(item => JobView(item.Job)).ToArray())).ToArray();
        var status = history[0].Status;
        var ready = SstEsocialProfiles.IsReady(profile, employer, check, DateTimeOffset.UtcNow);
        var pendingQuery = attempts.Any(item => item.Revision == current.Id && item.Job.Kind == "esocial.consulta" && item.Job.Done == null && item.Job.Failed == null);
        var signing = attempts.Any(item => item.Revision == current.Id && item.Job.Kind == SignatureJob && item.Job.Done == null && item.Job.Failed == null);
        var (ending, mayPrepare) = await AbsenceEndLinkAsync(record, revisions, ct);
        audit.Log(id, "sst.esocial_evento_consultar");
        await db.SaveChangesAsync(ct);
        var source = history[0].Source;
        var deadline = SstEsocialDeadlines.Calculate(record.Kind, source, AccidentXml(record.Kind, current));
        return new(new(id, record.SequenceNumber, record.Kind, record.Environment, record.Reference, employer.Name, status, current.Protocol, current.Number,
                AbsenceEndOn: record.AbsenceEndOn, Deadline: deadline),
            record.EmployerId, record.SourceId, record.Version, source, history, current.SendJobId is null,
            ready && status == Validated && !signing, ready && status == Pending && !pendingQuery && current.Protocol.Length > 0,
            status is Accepted or Rejected or Stopped, profile is { Active: true }, current.SendJobId is null && ready && !signing, signing, ending, mayPrepare);
    }

    public async Task<EsocialEventInput> EditAsync(Guid id, CancellationToken ct)
    {
        Require();
        var record = await FindAsync(id, ct);
        var revision = await CurrentAsync(record, ct);
        EnsureEditable(revision);
        audit.Log(id, "sst.esocial_evento_consultar");
        await db.SaveChangesAsync(ct);
        return new(Guid.NewGuid(), record.Kind, record.EmployerId, record.SourceId, record.Environment, null, record.Version,
            AbsenceStartId: record.AbsenceStartId, AbsenceEndOn: record.AbsenceEndOn);
    }

    public async Task<EsocialEventPreview> PreviewAsync(Guid? id, EsocialEventInput input, CancellationToken ct)
    {
        Require();
        var (_, _, preview) = await PrepareAsync(id, input.AbsenceStartId.HasValue ? input with { ReviewToken = null } : input, ct);
        audit.Log(id ?? preview.Source.Evidence, "sst.esocial_evento_prever");
        await db.SaveChangesAsync(ct);
        var reviewed = preview.Source.AbsenceEnding is { } ending ? JsonSerializer.Serialize(ending) : preview.WorkerDocument;
        var token = DraftProtector(id, input).Protect(reviewed, TimeSpan.FromMinutes(10));
        return preview with
        {
            WorkerDocument = Mask(preview.WorkerDocument), ReviewToken = token,
            Deadline = SstEsocialDeadlines.Calculate(input.Kind!, preview.Source)
        };
    }

    public async Task<Guid> SaveAsync(Guid? id, EsocialEventInput input, CancellationToken ct)
    {
        Require();
        await LockAsync(ct);
        if (id is null)
        {
            var saved = await Events.AsNoTracking().SingleOrDefaultAsync(row => row.CreatorId == access.User.Id && row.OperationId == input.Operation, ct);
            if (saved is not null)
            {
                if (saved.AbsenceStartId != input.AbsenceStartId)
                    throw new ConcurrentEdit("A operação já foi registrada com outro início de afastamento.");
                return saved.Id;
            }
        }
        if (input.Operation == Guid.Empty) throw new InvalidData("Atualize o formulário e reenvie a operação.");
        var (record, revision, preview) = await PrepareAsync(id, input, ct);
        if (id is null)
        {
            var ending = record.AbsenceStartId.HasValue;
            if (await Local(db.SstEsocialEvents).AnyAsync(row => row.Kind == record.Kind && row.SourceId == record.SourceId
                && row.Environment == record.Environment && row.AbsenceStartId.HasValue == ending, ct))
                throw new ConcurrentEdit(ending ? "Já existe um término para este afastamento e ambiente." : "Já existe um evento para essa origem e ambiente.");
        }
        StoreDraft(record, revision, preview, input.Operation, id is null);
        await db.SaveChangesAsync(ct);
        return record.Id;
    }

    private void StoreDraft(SstEsocialEvent record, SstEsocialEventRevision revision, EsocialEventPreview preview, Guid operation, bool created)
    {
        if (created)
        {
            record.OperationId = operation;
            db.SstEsocialEvents.Add(record);
            db.SstEsocialEventRevisions.Add(revision);
        }
        else record.Version++;
        record.Reference = preview.Source.Reference;
        record.AbsenceEndOn = preview.Source.AbsenceEnding?.Day;
        revision.SourceSnapshot = Protect(protection, revision, JsonSerializer.Serialize(preview.Source));
        revision.WorkerDocument = Protect(protection, revision, preview.WorkerDocument);
        revision.Reviewer = access.User.Name;
        revision.ReviewerId = access.User.Id;
        revision.Updated = DateTimeOffset.UtcNow;
        revision.Status = Draft;
        revision.Xml = "";
        revision.XmlId = "";
        audit.Log(record.Id, created ? "sst.esocial_evento_cadastrar" : "sst.esocial_evento_editar");
    }

    public async Task<EsocialEventPreview> ValidateXmlAsync(Guid id, int version, string xml, bool save, CancellationToken ct)
    {
        Require();
        if (save) await LockAsync(ct);
        var record = await FindAsync(id, ct);
        CheckVersion(record, version);
        var revision = await CurrentAsync(record, ct);
        EnsureEditable(revision);
        var source = await ConfirmSourceAsync(record, revision, ct);
        var (profile, employer, _) = await ProfileAsync(record, ct);
        var cpf = Unprotect(protection, revision, revision.WorkerDocument);
        var validated = layouts.Validate(xml, record, source, cpf, revision.PreviousReceipt, profile);
        await EnsureSeparateEndingAsync(db, record, validated.Packet, ct);
        if (save)
        {
            await EnsureUniqueXmlAsync(db, revision, validated.Id, ct);
            StoreValidated(protection, record, revision, validated.Id, xml, access.User.Id, access.User.Name);
        }
        audit.Log(id, save ? "sst.esocial_xml_validar" : "sst.esocial_xml_prever");
        await db.SaveChangesAsync(ct);
        return new(source, employer.Name, record.Environment, access.User.Name, Mask(cpf), validated.Id, revision.PreviousReceipt,
            Deadline: SstEsocialDeadlines.Calculate(record.Kind, source, xml));
    }

    public async Task<Guid> SendAsync(Guid id, EsocialEventAction input, CancellationToken ct)
    {
        Require();
        await LockAsync(ct);
        var record = await FindAsync(id, ct);
        var revision = await CurrentAsync(record, ct);
        if (input.Operation != Guid.Empty && revision.SendJobId == input.Operation) return input.Operation;
        CheckAction(record, input);
        var ready = await PrepareDispatchAsync(record, revision, true, ct);
        var job = EnqueueDispatch(record, revision, input.Operation, ready, true);
        await db.SaveChangesAsync(ct);
        return job.Id;
    }

    public async Task<Guid> QueueSignatureAsync(Guid id, EsocialEventAction input, string xml, CancellationToken ct)
    {
        Require();
        await LockAsync(ct);
        var record = await FindAsync(id, ct);
        var revision = await CurrentAsync(record, ct);
        var jobs = LinkedJobs(revision.Id, SignatureJob);
        if (input.Operation != Guid.Empty && await jobs.AnyAsync(row => row.Id == input.Operation, ct)) return input.Operation;
        CheckAction(record, input);
        EnsureEditable(revision);
        await EnsureNotSigningAsync(revision.Id, ct);
        var (profile, employer, check) = await ProfileAsync(record, ct);
        RequireReady(profile, employer, check);
        var source = await ConfirmSourceAsync(record, revision, ct);
        var xmlId = layouts.ValidateUnsigned(xml, record, source, Unprotect(protection, revision, revision.WorkerDocument), revision.PreviousReceipt, profile);
        await EnsureSeparateEndingAsync(db, record, Esocial.Read(xml), ct);
        await EnsureUniqueXmlAsync(db, revision, xmlId, ct);
        record.Version++;
        var job = CreateJob(record, revision, input.Operation, profile, check!, SignatureJob, Protect(protection, revision, xml));
        LinkJob(revision, job);
        audit.Log(id, "sst.esocial_assinatura_solicitar");
        await db.SaveChangesAsync(ct);
        return job.Id;
    }

    public async Task<(string Xml, string Name)> SignedXmlAsync(Guid id, int number, CancellationToken ct)
    {
        Require();
        var record = await FindAsync(id, ct);
        var revision = await Revisions.AsNoTracking().SingleOrDefaultAsync(row => row.EventId == id && row.Number == number, ct);
        if (revision is null || revision.Xml.Length == 0) throw new MissingRecord();
        var xml = Unprotect(protection, revision, revision.Xml);
        audit.Log(id, "sst.esocial_xml_baixar");
        await db.SaveChangesAsync(ct);
        return (xml, $"{RecordCode.Format(record.SequenceNumber, Prefix)}-revisao-{number}.xml");
    }

    public async Task<Guid> QueryAsync(Guid id, EsocialEventAction input, CancellationToken ct)
    {
        Require();
        await LockAsync(ct);
        var record = await FindAsync(id, ct);
        var revision = await CurrentAsync(record, ct);
        var queries = LinkedJobs(revision.Id, "esocial.consulta");
        if (input.Operation != Guid.Empty && await queries.AnyAsync(row => row.Id == input.Operation, ct)) return input.Operation;
        CheckAction(record, input);
        var ready = await PrepareDispatchAsync(record, revision, false, ct);
        var job = EnqueueDispatch(record, revision, input.Operation, ready, false);
        await db.SaveChangesAsync(ct);
        return job.Id;
    }

    private sealed record DispatchReady(SstEsocialProfile Profile, EsocialEmployer Employer, SstEsocialCheck Check);

    private async Task<DispatchReady> PrepareDispatchAsync(SstEsocialEvent record, SstEsocialEventRevision revision, bool send, CancellationToken ct)
    {
        if (send)
        {
            EnsureEditable(revision);
            await EnsureNotSigningAsync(revision.Id, ct);
            if (revision.Status != Validated || revision.Xml.Length == 0)
                throw new InvalidData("Valide e salve o XML assinado antes de confirmar o envio.");
        }
        else
        {
            if (revision.Status != Pending || revision.Protocol.Length == 0)
                throw new InvalidData("Aguarde o protocolo de envio desta revisão antes de consultar o processamento.");
            if (await LinkedJobs(revision.Id, "esocial.consulta").AnyAsync(row => row.Done == null && row.Failed == null, ct))
                throw new ConcurrentEdit("A consulta anterior ainda está em processamento.");
        }
        var (profile, employer, check) = await ProfileAsync(record, ct);
        RequireReady(profile, employer, check);
        if (send)
        {
            var source = await ConfirmSourceAsync(record, revision, ct);
            var xml = Unprotect(protection, revision, revision.Xml);
            var validated = layouts.Validate(xml, record, source, Unprotect(protection, revision, revision.WorkerDocument), revision.PreviousReceipt, profile);
            await EnsureSeparateEndingAsync(db, record, validated.Packet, ct);
            ValidateBatch(Esocial.CreateBatch(profile, validated.Id, validated.Packet), profile);
        }
        return new(profile, employer, check!);
    }

    private QueuedJob EnqueueDispatch(SstEsocialEvent record, SstEsocialEventRevision revision, Guid operation, DispatchReady ready, bool send)
    {
        var job = CreateJob(record, revision, operation, ready.Profile, ready.Check, send ? "esocial.envio" : "esocial.consulta", send ? "" : revision.Protocol);
        if (send)
        {
            revision.SendJobId = job.Id;
            revision.Status = Queued;
            revision.Updated = DateTimeOffset.UtcNow;
            record.Version++;
        }
        else LinkJob(revision, job);
        audit.Log(record.Id, send ? "sst.esocial_evento_enviar" : "sst.esocial_evento_consultar_protocolo");
        return job;
    }

    public async Task<EsocialEventPreview> CorrectAsync(Guid id, EsocialEventAction input, bool save, CancellationToken ct)
    {
        Require();
        if (save) await LockAsync(ct);
        var record = await FindAsync(id, ct);
        CheckAction(record, input, save);
        var previous = await CurrentAsync(record, ct);
        if (previous.Status is not (Accepted or Rejected or Stopped)) throw new InvalidData("A revisão ainda não tem um resultado conclusivo.");
        var reason = CompanyService.Text(input.Reason, "Motivo da nova revisão", 500);
        var origin = await sources.ReadAsync(record.Kind, record.SourceId, ct);
        var (source, startingDocument) = await ReadEventSourceAsync(db, access, protection, record, origin, record.AbsenceEndOn, ct);
        var (_, employer, _) = await ProfileAsync(record, ct);
        var cpf = startingDocument ?? Unprotect(protection, previous, previous.WorkerDocument);
        var receipt = previous.Status == Accepted ? previous.Receipt : previous.PreviousReceipt;
        if (previous.Status == Accepted && receipt.Length == 0) throw new InvalidData("Confirme o recibo do evento aceito antes de preparar a retificação.");
        if (save)
        {
            var revision = new SstEsocialEventRevision { CompanyId = Company, BranchId = Branch, EventId = record.Id, Number = ++record.CurrentRevision,
                Reviewer = access.User.Name, ReviewerId = access.User.Id, Reason = reason, PreviousReceipt = receipt, Updated = DateTimeOffset.UtcNow,
            };
            revision.SourceSnapshot = Protect(protection, revision, JsonSerializer.Serialize(source));
            revision.WorkerDocument = Protect(protection, revision, cpf);
            db.SstEsocialEventRevisions.Add(revision);
            record.Reference = source.Reference;
            record.Version++;
        }
        audit.Log(id, save ? "sst.esocial_revisao_criar" : "sst.esocial_revisao_prever");
        await db.SaveChangesAsync(ct);
        return new(source, employer.Name, record.Environment, access.User.Name, Mask(cpf), PreviousReceipt: receipt,
            Deadline: SstEsocialDeadlines.Calculate(record.Kind, source, AccidentXml(record.Kind, previous)));
    }

    private async Task<(SstEsocialEvent Record, SstEsocialEventRevision Revision, EsocialEventPreview Preview)> PrepareAsync(Guid? id,
        EsocialEventInput input, CancellationToken ct)
    {
        if (input.Kind is not { } kind || !SstEsocialSources.Kinds.ContainsKey(kind) || input.Employer is not Guid employerId || input.Source is not Guid sourceId
            || input.Environment is not { } environment || !SstEsocialProfiles.Environments.Contains(environment))
            throw new InvalidData("Selecione tipo, empregador, origem e ambiente do evento.");
        if (input.AbsenceStartId.HasValue != input.AbsenceEndOn.HasValue || input.AbsenceStartId.HasValue && kind != SstEsocialSources.Absence)
            throw new InvalidData("Informe o início aceito e o último dia para a comunicação de término do S-2230.");
        var origin = await sources.ReadAsync(kind, sourceId, ct);
        if (origin.Employer != employerId) throw new InvalidData("A origem escolhida precisa pertencer ao empregador selecionado.");
        if (!id.HasValue && !input.AbsenceStartId.HasValue && kind == SstEsocialSources.Absence && await HasDuplicateAbsenceAsync(employerId, sourceId, environment, ct))
            throw new ConcurrentEdit("Já existe um S-2230 com a mesma data de início para esse trabalhador e ambiente.");
        var employer = await SstEsocialProfiles.Employers(db, Company, Branch).SingleOrDefaultAsync(row => row.Id == employerId && row.Active && row.Document != null, ct)
            ?? throw new InvalidData("Selecione um empregador ativo da filial, com CPF ou CNPJ cadastrado.");
        var record = id is Guid eventId ? await FindAsync(eventId, ct) : new SstEsocialEvent
        {
            CompanyId = Company, BranchId = Branch, EmployerId = employerId, SourceId = sourceId, OrderId = origin.Order,
            Kind = kind, Environment = environment, Reference = origin.Reference, CreatorId = access.User.Id, Created = DateTimeOffset.UtcNow,
            AbsenceStartId = input.AbsenceStartId
        };
        var revision = id.HasValue ? await CurrentAsync(record, ct) : new SstEsocialEventRevision { CompanyId = Company, BranchId = Branch, EventId = record.Id };
        if (id.HasValue)
        {
            CheckVersion(record, input.Version);
            EnsureEditable(revision);
            if (record.Kind != kind || record.Environment != environment || record.EmployerId != employerId || record.SourceId != sourceId
                || record.AbsenceStartId != input.AbsenceStartId)
                throw new InvalidData("Preserve o tipo, o empregador, a origem, o ambiente e o vínculo definidos para este evento.");
        }
        var (source, startingDocument) = await ReadEventSourceAsync(db, access, protection, record, origin, input.AbsenceEndOn, ct);
        var document = startingDocument ?? Esocial.NormalizeDocument(input.WorkerDocument);
        if (source.AbsenceEnding is { } ending)
        {
            if (!string.IsNullOrWhiteSpace(input.ReviewToken) && ReadPreview(id, input) != JsonSerializer.Serialize(ending))
                throw new ConcurrentEdit("O início aceito mudou. Confira novamente a prévia do término.");
            if (!string.IsNullOrWhiteSpace(input.WorkerDocument) && Esocial.NormalizeDocument(input.WorkerDocument) != document)
                throw new InvalidData("Use o mesmo CPF informado na comunicação de início aceita.");
        }
        else if (string.IsNullOrWhiteSpace(input.WorkerDocument))
        {
            if (!string.IsNullOrWhiteSpace(input.ReviewToken)) document = ReadPreview(id, input);
            else if (id.HasValue) document = Unprotect(protection, revision, revision.WorkerDocument);
        }
        if (document is not { Length: 11 } || document.All(ch => ch == document[0]) || !ValidCpf(document))
            throw new InvalidData("Informe o CPF válido do trabalhador da origem selecionada.");
        return (record, revision, new(source, employer.Name, environment, access.User.Name, document, PreviousReceipt: revision.PreviousReceipt));
    }

    private Task<bool> HasDuplicateAbsenceAsync(Guid employer, Guid source, string environment, CancellationToken ct)
    {
        var certificates = Local(db.SstCertificates).AsNoTracking();
        return (from current in certificates.Where(row => row.Id == source)
                join prior in certificates on new { current.WorkerId, current.StartsOn } equals new { prior.WorkerId, prior.StartsOn }
                join existing in Local(db.SstEsocialEvents) on prior.Id equals existing.SourceId
                where prior.Id != source && existing.Kind == SstEsocialSources.Absence && existing.EmployerId == employer
                    && existing.Environment == environment && existing.AbsenceStartId == null
                select existing.Id).AnyAsync(ct);
    }

    private async Task<EsocialSource> ConfirmSourceAsync(SstEsocialEvent record, SstEsocialEventRevision revision, CancellationToken ct)
    {
        var source = await ReadSourceForDispatchAsync(db, access, protection, record, ct);
        if (!source.SameTransmissionSource(Snapshot(revision)) || source.Employer != record.EmployerId)
            throw new ConcurrentEdit("A origem mudou. Confira o rascunho e salve a revisão antes de validar ou enviar.");
        return source;
    }

    private async Task<(SstEsocialProfile Profile, EsocialEmployer Employer, SstEsocialCheck? Check)> ProfileAsync(SstEsocialEvent record, CancellationToken ct)
    {
        var (profile, employer, check) = await SstEsocialProfiles.ForEmployerAsync(db, Company, Branch, record.EmployerId, ct, record.Environment);
        if (profile is not { Active: true } || !employer.Active || !Esocial.MatchesEmployer(profile.Registration, employer.Document))
            throw new InvalidData("Configure um perfil ativo do empregador para o ambiente selecionado.");
        return (profile, employer, check);
    }

    private QueuedJob CreateJob(SstEsocialEvent record, SstEsocialEventRevision revision, Guid id, SstEsocialProfile profile, SstEsocialCheck check,
        string kind, string input)
    {
        var payload = new EsocialDispatch(record.OrderId, input, new(profile.Id, profile.Version, check.Id), access.User.Id, record.Id, revision.Id,
            kind == SignatureJob ? record.Version : null);
        var job = new QueuedJob { Id = id, CompanyId = Company, BranchId = Branch, Kind = kind,
            Payload = JsonSerializer.Serialize(payload, JsonSerializerOptions.Web), Available = DateTimeOffset.UtcNow };
        db.Jobs.Add(job);
        return job;
    }

    private IQueryable<QueuedJob> LinkedJobs(Guid revision, string kind) =>
        from link in Local(db.SstEsocialEventJobs)
        join job in Local(db.Jobs) on link.Id equals job.Id
        where link.RevisionId == revision && job.Kind == kind
        select job;

    private void LinkJob(SstEsocialEventRevision revision, QueuedJob job) =>
        db.SstEsocialEventJobs.Add(new() { Id = job.Id, CompanyId = Company, BranchId = Branch, RevisionId = revision.Id });

    private async Task EnsureNotSigningAsync(Guid revision, CancellationToken ct)
    {
        if (await LinkedJobs(revision, SignatureJob).AnyAsync(row => row.Done == null && row.Failed == null, ct))
            throw new ConcurrentEdit("A assinatura ainda está em processamento.");
    }

    internal static async Task EnsureUniqueXmlAsync(TonniDb db, SstEsocialEventRevision revision, string xmlId, CancellationToken ct)
    {
        if (await SstEsocialProfiles.Scope(db.SstEsocialEventRevisions, revision.CompanyId, revision.BranchId)
                .AnyAsync(row => row.XmlId == xmlId && row.Id != revision.Id, ct))
            throw new ConcurrentEdit("Esse identificador XML já foi registrado. Use um identificador próprio para a nova revisão.");
    }

    internal static void StoreValidated(IDataProtectionProvider provider, SstEsocialEvent record, SstEsocialEventRevision revision,
        string xmlId, string xml, Guid reviewer, string reviewerName)
    {
        revision.XmlId = xmlId;
        revision.Xml = Protect(provider, revision, xml);
        revision.Status = Validated;
        revision.ReviewerId = reviewer;
        revision.Reviewer = reviewerName;
        revision.Updated = DateTimeOffset.UtcNow;
        record.Version++;
    }

    private async Task LockAsync(CancellationToken ct)
    {
        if (!await DbScope.LockActiveBranchAsync(db, Company, Branch, ct)) throw new MissingRecord();
    }

    private async Task<SstEsocialEvent> FindAsync(Guid id, CancellationToken ct) =>
        await Events.SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();

    private Task<SstEsocialEventRevision> CurrentAsync(SstEsocialEvent record, CancellationToken ct) =>
        Revisions.SingleAsync(row => row.EventId == record.Id && row.Number == record.CurrentRevision, ct);

    private static void EnsureEditable(SstEsocialEventRevision revision)
    {
        if (revision.SendJobId.HasValue) throw new InvalidData("A revisão encaminhada foi preservada. Abra os protocolos para acompanhar o resultado.");
    }

    private static void CheckVersion(SstEsocialEvent record, int version)
    {
        if (record.Version != version) throw new ConcurrentEdit();
    }

    private static void CheckAction(SstEsocialEvent record, EsocialEventAction input, bool requiresConfirmation = true)
    {
        CheckVersion(record, input.Version);
        if (input.Operation == Guid.Empty || requiresConfirmation && !input.Confirmed)
            throw new InvalidData("Confira a revisão e confirme a operação.");
    }

    private static void RequireReady(SstEsocialProfile profile, EsocialEmployer employer, SstEsocialCheck? check)
    {
        if (!SstEsocialProfiles.IsReady(profile, employer, check, DateTimeOffset.UtcNow))
            throw new InvalidData("Conclua a conferência vigente do certificado de homologação antes de enfileirar.");
    }

    private void ValidateBatch(string batch, SstEsocialProfile profile)
    {
        if (batchSchema is null || !File.Exists(batchSchema)) throw new ExternalUnavailable("Configure o XSD oficial de envio de lotes.");
        try { Esocial.ReadBatch(batch, profile, batchSchema); }
        catch (EsaFormatException error) { throw new InvalidData(error.Message); }
        catch (Exception error) when (error is System.Xml.XmlException or System.Xml.Schema.XmlSchemaException or IOException or UnauthorizedAccessException)
        { throw new ExternalUnavailable("O XSD de envio não pôde ser carregado."); }
    }

    internal static string Protect(IDataProtectionProvider provider, SstEsocialEventRevision revision, string value) =>
        Protector(provider, revision).Protect(value);
    internal static string Unprotect(IDataProtectionProvider provider, SstEsocialEventRevision revision, string value) =>
        Protector(provider, revision).Unprotect(value);
    private static IDataProtector Protector(IDataProtectionProvider provider, SstEsocialEventRevision revision) =>
        provider.CreateProtector("Tonni.Sst.EventosEsocial.v1", revision.CompanyId.ToString("D"), revision.BranchId.ToString("D"), revision.Id.ToString("D"));

    private string ReadPreview(Guid? id, EsocialEventInput input)
    {
        try { return DraftProtector(id, input).Unprotect(input.ReviewToken!); }
        catch (System.Security.Cryptography.CryptographicException) { throw new InvalidData("A prévia expirou ou os dados mudaram. Gere a prévia novamente."); }
    }

    private ITimeLimitedDataProtector DraftProtector(Guid? id, EsocialEventInput input) => protection.CreateProtector("Tonni.Sst.PreviaEventoEsocial.v1",
        Company.ToString("D"), Branch.ToString("D"), access.User.Id.ToString("D"), (id ?? Guid.Empty).ToString("D"),
        input.AbsenceStartId.HasValue
            ? JsonSerializer.Serialize(new { input.Operation, input.Kind, input.Employer, input.Source, input.Environment, input.Version, input.AbsenceStartId, input.AbsenceEndOn })
            : JsonSerializer.Serialize(new { input.Operation, input.Kind, input.Employer, input.Source, input.Environment, input.Version })).ToTimeLimitedDataProtector();

    private EsocialSource Snapshot(SstEsocialEventRevision row) => Snapshot(protection, row);
    internal static EsocialSource Snapshot(IDataProtectionProvider provider, SstEsocialEventRevision row) =>
        JsonSerializer.Deserialize<EsocialSource>(Unprotect(provider, row, row.SourceSnapshot)) ?? throw new MissingRecord();
    private static string Mask(string document) => "***.***.***-" + document[^2..];
    internal static bool ValidCpf(string cpf) => BrazilianTaxDocument.IsValidCpf(cpf);

    private static EsocialJobView JobView(QueuedJob job)
    {
        using var data = JsonDocument.Parse(job.Payload);
        var result = data.RootElement.TryGetProperty("result", out var raw) ? raw.Deserialize<EsocialResult>() : null;
        return new(job.Id, job.Kind, job.Done, job.Failed, result?.Protocol, result?.Event?.Code ?? result?.Code,
            job.Kind == SignatureJob && data.RootElement.TryGetProperty("note", out var note) ? note.GetString()
                : job.Failed.HasValue ? "A tarefa requer revisão." : result?.Message, result?.Event?.Occurrences ?? result?.Occurrences);
    }
}
