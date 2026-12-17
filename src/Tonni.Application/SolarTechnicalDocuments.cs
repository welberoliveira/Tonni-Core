using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record SolarTechnicalInput(Guid Operation, Guid Project, Guid? BasedOn, string? Title, string? Kind, string? Responsible,
    string? ExternalRevision, string? Notes, int Version = 0);
public sealed record SolarTechnicalReference(Guid Id, string Code, int Revision, string Title, string Kind, string ExternalRevision);
public sealed record SolarTechnicalSummary(SolarTechnicalReference Document, Guid Project, string ProjectCode, string ProjectTitle,
    string Responsible, string Status, DateTimeOffset Date);
public sealed record SolarTechnicalDetail(SolarTechnicalSummary Summary, Guid? BasedOn, int Version, string Notes, string Author,
    DateTimeOffset Created, DateTimeOffset? Published, string? Publisher, string? FileName, string? FileMedia, bool CanEdit, bool CanPublish,
    bool CanArchive, bool CanRestore, bool CanRevise, Guid? ActiveDraft, IReadOnlyList<SolarTechnicalSummary> History, SolarMandateStatus? Mandate = null);
public sealed record SolarTechnicalPreview(string Title, string Kind, string Responsible, string ExternalRevision, string Notes, string? FileName);
public sealed record SolarTechnicalProject(Guid Id, string Code, string Title, string Unit, string Responsible, bool CanWrite);

public sealed partial class SolarEngineering
{
    public const string TechnicalDraft = "Rascunho";
    public const string TechnicalPublished = "Publicado";
    public const string TechnicalSuperseded = "Substituído";
    public const string TechnicalArchived = "Arquivado";
    public static IReadOnlyList<string> TechnicalKinds { get; } = ["Memorial", "Projeto elétrico", "Comprovante", "Termo", TechnicalMandate];
    private const string TechnicalPrefix = "DT";
    private IQueryable<SolarTechnicalDocument> TechnicalDocuments => Within(db.SolarTechnicalDocuments);
    private IQueryable<SolarTechnicalRevision> TechnicalRevisions => Within(db.SolarTechnicalRevisions);

    private sealed class TechnicalRow
    {
        public Guid Id { get; init; }
        public Guid Root { get; init; }
        public Guid? BasedOn { get; init; }
        public int Revision { get; init; }
        public int Version { get; init; }
        public ushort Number { get; init; }
        public Guid Project { get; init; }
        public Guid ProjectResponsible { get; init; }
        public Guid? MandateSignerId { get; init; }
        public string? MandateSignature { get; init; }
        public ushort ProjectNumber { get; init; }
        public required string ProjectTitle { get; init; }
        public required string Title { get; init; }
        public required string Kind { get; init; }
        public required string Responsible { get; init; }
        public required string ExternalRevision { get; init; }
        public required string Notes { get; init; }
        public required string Author { get; init; }
        public DateTimeOffset Created { get; init; }
        public DateTimeOffset? Published { get; init; }
        public string? Publisher { get; init; }
        public string? FileName { get; init; }
        public string? FileMedia { get; init; }
        public bool Archived { get; init; }
        public bool Current { get; init; }
        public bool Writable { get; init; }
        public Guid? ActiveDraft { get; init; }
    }

    private IQueryable<TechnicalRow> TechnicalRows(bool includeActiveDraft = false) =>
        from revision in TechnicalRevisions.AsNoTracking()
        join document in TechnicalDocuments.AsNoTracking() on revision.DocumentId equals document.Id
        join project in Projects.AsNoTracking() on document.ProjectId equals project.Id
        join order in VisibleOrders on document.OrderId equals order.Id
        select new TechnicalRow
        {
            Id = revision.Id, Root = document.Id, BasedOn = revision.BasedOnId, Number = document.Number,
            Revision = revision.Number, Version = revision.Version, Project = project.Id, ProjectNumber = project.Number,
            ProjectResponsible = project.ResponsibleId, MandateSignerId = revision.MandateSignerId, MandateSignature = revision.MandateSignature,
            ProjectTitle = project.Title, Title = revision.Title, Kind = revision.Kind, Responsible = revision.Responsible,
            ExternalRevision = revision.ExternalRevision, Notes = revision.Notes, Author = revision.Author, Created = revision.Created,
            Published = revision.Published, Publisher = revision.Publisher, FileName = revision.FileName, FileMedia = revision.FileMedia,
            Archived = revision.Archived, Writable = project.RegisteredEventId != null && !order.Archived && order.Closed == null,
            Current = !TechnicalRevisions.Any(row => row.DocumentId == document.Id && row.Published != null && row.Number > revision.Number),
            ActiveDraft = includeActiveDraft ? TechnicalRevisions.Where(row => row.DocumentId == document.Id && row.Published == null && !row.Archived)
                .Select(row => (Guid?)row.Id).FirstOrDefault() : null
        };

    private static SolarTechnicalSummary TechnicalSummary(TechnicalRow row) => new(
        new(row.Id, RecordCode.Format(row.Number, TechnicalPrefix), row.Revision, row.Title, row.Kind, row.ExternalRevision),
        row.Project, RecordCode.Format(row.ProjectNumber, "PF"), row.ProjectTitle, row.Responsible,
        row.Archived ? TechnicalArchived : row.Published is null ? TechnicalDraft : row.Current ? TechnicalPublished : TechnicalSuperseded,
        row.Published ?? row.Created);

    public async Task<SolarTechnicalProject> TechnicalProjectAsync(Guid id, CancellationToken ct)
    {
        Require();
        var (project, order) = await ProjectDetailAsync(id, ct);
        return new(id, RecordCode.Format(project.Number, "PF"), project.Title, ReadProjectScope(project.Scope).Unit, project.Responsible,
            project.RegisteredEventId.HasValue && !order.Archived && order.Closed is null);
    }

    public async Task<IReadOnlyList<SolarEngineeringOption>> TechnicalProjectChoicesAsync(CancellationToken ct)
    {
        Require();
        var projects = await (from project in Projects.AsNoTracking() join order in VisibleOrders on project.OrderId equals order.Id
                              where project.RegisteredEventId != null && !order.Archived && order.Closed == null
                              orderby project.Number descending select new { project.Id, project.Number, project.Title }).ToListAsync(ct);
        return projects.Select(row => new SolarEngineeringOption(row.Id, $"{RecordCode.Format(row.Number, "PF")} · {row.Title}")).ToArray();
    }

    public async Task<SolarPage<SolarTechnicalSummary>> ListTechnicalDocumentsAsync(Guid? project, string? search, string? kind, string? state, int page,
        CancellationToken ct)
    {
        Require();
        var query = TechnicalRows();
        if (project.HasValue)
        {
            _ = await TechnicalProjectAsync(project.Value, ct);
            query = query.Where(row => row.Project == project);
        }
        if (!string.IsNullOrEmpty(kind))
        {
            if (!TechnicalKinds.Contains(kind)) throw new InvalidData("Selecione um tipo de documento válido.");
            query = query.Where(row => row.Kind == kind);
        }
        query = state switch
        {
            null or "" => query.Where(row => !row.Archived && row.Current),
            TechnicalPublished => query.Where(row => row.Published != null && row.Current),
            TechnicalDraft => query.Where(row => row.Published == null && !row.Archived),
            TechnicalSuperseded => query.Where(row => row.Published != null && !row.Current),
            TechnicalArchived => query.Where(row => row.Archived),
            _ => throw new InvalidData("Selecione uma situação válida.")
        };
        var term = CompanyService.Text(search, "Busca", 150, false);
        if (term.Length > 0)
        {
            var code = RecordCode.Parse(term, TechnicalPrefix);
            var projectCode = RecordCode.Parse(term, "PF");
            query = query.Where(row => row.Number == code || row.ProjectNumber == projectCode || row.Title.Contains(term)
                || row.Responsible.Contains(term) || row.ProjectTitle.Contains(term));
        }
        var result = await PageAsync(query.OrderByDescending(row => row.Created).ThenByDescending(row => row.Number).ThenByDescending(row => row.Revision), page, ct);
        return new(result.Rows.Select(TechnicalSummary).ToArray(), result.More);
    }

    public async Task<SolarTechnicalDetail> ReadTechnicalDocumentAsync(Guid id, CancellationToken ct)
    {
        Require();
        var row = await TechnicalRows(true).SingleOrDefaultAsync(item => item.Id == id, ct) ?? throw new MissingRecord();
        var history = await TechnicalRows().Where(item => item.Root == row.Root).OrderByDescending(item => item.Revision).ToListAsync(ct);
        var draft = row.Published is null && !row.Archived && row.Current && row.Writable;
        return new(TechnicalSummary(row), row.BasedOn, row.Version, row.Notes, row.Author, row.Created, row.Published, row.Publisher,
            row.FileName, row.FileMedia, draft && row.MandateSignature is null,
            draft && Manage && row.FileName is not null && (row.Kind != TechnicalMandate || row.MandateSignature is not null), draft,
            row.Archived && row.Writable && row.Current && row.ActiveDraft is null,
            row.Published.HasValue && row.Writable && row.Current && row.ActiveDraft is null,
            row.ActiveDraft, history.Select(TechnicalSummary).ToArray(), await MandateStatusAsync(row, draft, ct));
    }

    private static SolarTechnicalInput TechnicalInput(Guid? id, SolarTechnicalInput input)
    {
        if (!TechnicalKinds.Contains(input.Kind) || input.Project == Guid.Empty)
            throw new InvalidData("Selecione o projeto e o tipo de documento.");
        return input with { Operation = Key(id ?? input.Operation), Title = CompanyService.Text(input.Title, "Título do documento", 150),
            Responsible = input.Kind == TechnicalMandate ? "" : CompanyService.Text(input.Responsible, "Responsável técnico", 150),
            ExternalRevision = CompanyService.Text(input.ExternalRevision, "Revisão de origem", 60, false),
            Notes = CompanyService.Text(input.Notes, "Observações do documento", 1500, false) };
    }

    public async Task<SolarTechnicalPreview> PreviewTechnicalDocumentAsync(Guid? id, SolarTechnicalInput input, SolarFileInput? file, CancellationToken ct)
    {
        Require();
        var clean = TechnicalInput(id, input);
        var (project, order) = await ProjectDetailAsync(clean.Project, ct);
        if (project.RegisteredEventId is null || order.Archived || order.Closed.HasValue)
            throw new InvalidData("O documento exige um projeto técnico registrado em uma operação ativa.");
        var source = await DraftOrBaseAsync(id, clean, ct);
        if (source is null && (id.HasValue || clean.BasedOn.HasValue)) throw new MissingRecord();
        if (id.HasValue && source is { } draft && (draft.BasedOn != clean.BasedOn || draft.Version != clean.Version
            || draft.Published.HasValue || draft.Archived || draft.MandateSignature is not null))
            throw new ConcurrentEdit("Abra um rascunho sem assinatura para editar o documento.");
        if (id is null && source is { } basis && (!basis.Published.HasValue || !basis.Current || basis.ActiveDraft.HasValue))
            throw new ConcurrentEdit("Use a revisão publicada vigente e conclua o rascunho em aberto antes de criar outra revisão.");
        var attachment = await VerifySolarAttachmentAsync(file, "O documento", ct);
        if (source?.Kind == TechnicalMandate && clean.Kind != TechnicalMandate)
            throw new InvalidData("Mantenha o tipo Procuração nas revisões deste documento.");
        var signer = clean.Kind == TechnicalMandate ? await PrepareMandateAsync(project.ResponsibleId, attachment?.Media ?? source?.FileMedia, ct) : null;
        return new(clean.Title!, clean.Kind!, signer?.Name ?? clean.Responsible!, clean.ExternalRevision!, clean.Notes!, attachment?.Name ?? source?.FileName);
    }

    private Task<TechnicalRow?> DraftOrBaseAsync(Guid? id, SolarTechnicalInput input, CancellationToken ct) => id is null && input.BasedOn is null
        ? Task.FromResult<TechnicalRow?>(null)
        : TechnicalRows(true).SingleOrDefaultAsync(row => row.Id == (id ?? input.BasedOn) && row.Project == input.Project, ct);

    public async Task<Guid> SaveTechnicalDocumentAsync(Guid? id, SolarTechnicalInput input, SolarFileInput? file, CancellationToken ct)
    {
        var clean = TechnicalInput(id, input);
        await LockAsync(ct);
        // Resolve access before reading an attachment or returning the result of a retry.
        var (project, order) = await ProjectDetailAsync(clean.Project, ct);
        var existing = await (from revision in TechnicalRevisions join document in TechnicalDocuments on revision.DocumentId equals document.Id
                              where revision.Id == clean.Operation && document.ProjectId == project.Id select revision).SingleOrDefaultAsync(ct);
        if (id.HasValue && existing is null) throw new MissingRecord();
        var attachment = await VerifySolarAttachmentAsync(file, "O documento", ct);
        var hash = Fingerprint(new { clean.Project, clean.BasedOn, clean.Title, clean.Kind, clean.Responsible, clean.ExternalRevision, clean.Notes,
            attachment?.Name, ContentHash = attachment is null ? null : Convert.ToHexString(SHA256.HashData(attachment.Content)) });
        if (!id.HasValue && existing is not null) return Replay(existing.Id, hash, existing.CreateHash);
        if (project.RegisteredEventId is null || order.Archived || order.Closed.HasValue)
            throw new InvalidData("O documento exige um projeto técnico registrado em uma operação ativa.");
        if (existing is not null && (existing.Version != clean.Version || existing.Published.HasValue || existing.Archived || existing.MandateSignature is not null))
            throw new ConcurrentEdit("Abra um rascunho sem assinatura para editar o documento.");
        if (existing is not null && existing.BasedOnId != clean.BasedOn) throw new InvalidData("A origem da revisão faz parte do documento.");
        var source = id is null && clean.BasedOn.HasValue ? await DraftOrBaseAsync(id, clean, ct) ?? throw new MissingRecord() : null;
        if (source is not null && (!source.Published.HasValue || !source.Current || source.ActiveDraft.HasValue))
            throw new ConcurrentEdit("Use a revisão publicada vigente e conclua o rascunho em aberto antes de criar outra revisão.");
        if ((existing?.Kind ?? source?.Kind) == TechnicalMandate && clean.Kind != TechnicalMandate)
            throw new InvalidData("Mantenha o tipo Procuração nas revisões deste documento.");
        var signer = clean.Kind == TechnicalMandate
            ? await PrepareMandateAsync(project.ResponsibleId, attachment?.Media ?? existing?.FileMedia ?? source?.FileMedia, ct) : null;
        if (existing is null)
        {
            var root = source?.Root ?? clean.Operation;
            if (source is null)
                db.SolarTechnicalDocuments.Add(new() { Id = root, CompanyId = Company, BranchId = Branch, OrderId = order.Id, ProjectId = project.Id });
            var next = source is null ? 1 : 1 + await TechnicalRevisions.Where(row => row.DocumentId == root).MaxAsync(row => row.Number, ct);
            existing = new() { Id = clean.Operation, CompanyId = Company, BranchId = Branch, OrderId = order.Id, DocumentId = root,
                BasedOnId = source?.Id, Number = next, Created = DateTimeOffset.UtcNow, Author = access.User.Name, CreateHash = hash };
            if (source?.FileName is not null && attachment is null)
            {
                var prior = await TechnicalRevisions.AsNoTracking().SingleAsync(row => row.Id == source.Id, ct);
                (existing.FileName, existing.FileMedia, existing.FileContent) = (prior.FileName, prior.FileMedia, prior.FileContent);
            }
            db.SolarTechnicalRevisions.Add(existing);
        }
        else existing.Version++;
        (existing.Title, existing.Kind, existing.Responsible, existing.ExternalRevision, existing.Notes) =
            (clean.Title!, clean.Kind!, signer?.Name ?? clean.Responsible!, clean.ExternalRevision!, clean.Notes!);
        if (signer is not null) existing.MandateSignerId = project.ResponsibleId;
        if (attachment is not null) (existing.FileName, existing.FileMedia, existing.FileContent) = (attachment.Name, attachment.Media, attachment.Content);
        audit.Log(existing.Id, id.HasValue ? "solar.documento_editar" : "solar.documento_cadastrar");
        await db.SaveChangesAsync(ct);
        return existing.Id;
    }

    public async Task ChangeTechnicalDocumentAsync(Guid id, int version, string? action, CancellationToken ct)
    {
        if (action is not ("publicar" or "arquivar" or "restaurar")) throw new InvalidData("Selecione uma ação válida para o documento.");
        await LockAsync(ct, manage: action == "publicar");
        var visible = await TechnicalRows(true).SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
        var revision = await TechnicalRevisions.SingleAsync(row => row.Id == id, ct);
        if (action == "publicar" && revision.Published.HasValue && revision.Version == version + 1) return;
        if (!visible.Writable) throw new InvalidData("O documento exige um projeto técnico registrado em uma operação ativa.");
        if (revision.Version != version || revision.Published.HasValue || !visible.Current) throw new ConcurrentEdit("Abra a versão atual do documento.");
        if (action == "restaurar" && (!revision.Archived || visible.ActiveDraft.HasValue) || action != "restaurar" && revision.Archived)
            throw new ConcurrentEdit("Confira a situação e o rascunho vigente antes de alterar esta revisão.");
        if (action == "publicar")
        {
            if (revision.FileContent is not { Length: > 0 } content) throw new InvalidData("Anexe o documento conferido antes de publicar.");
            if (revision.Kind == TechnicalMandate) CheckSignedMandate(revision.MandateSignature, content);
            revision.Published = DateTimeOffset.UtcNow;
            revision.Publisher = access.User.Name;
        }
        else revision.Archived = action == "arquivar";
        revision.Version++;
        audit.Log(id, "solar.documento_" + action);
        await db.SaveChangesAsync(ct);
    }

    public async Task<SolarFile> TechnicalDocumentFileAsync(Guid id, bool preview, CancellationToken ct)
    {
        Require();
        if (!await TechnicalRows().AnyAsync(row => row.Id == id, ct)) throw new MissingRecord();
        var found = await TechnicalRevisions.AsNoTracking().Where(row => row.Id == id && row.FileContent != null && row.FileName != null && row.FileMedia != null)
            .Select(row => new { row.FileName, row.FileMedia, row.FileContent, row.MandateSignature }).SingleOrDefaultAsync(ct) ?? throw new MissingRecord();
        if (found.MandateSignature is not null) CheckSignedMandate(found.MandateSignature, found.FileContent!);
        audit.Log(id, preview ? "solar.documento_visualizar" : "solar.documento_baixar");
        await db.SaveChangesAsync(ct);
        return new(found.FileName!, found.FileMedia!, found.FileContent!);
    }
}
