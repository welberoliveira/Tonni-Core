using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record SolarConnectionInput(Guid Operation, Guid Project, string? Distributor, string? Protocol, DateOnly? Day, string? Notes, int Version = 0);
public sealed record SolarConnectionSummary(Guid Id, string Code, Guid Project, string ProjectCode, string ProjectTitle, Guid Order,
    string Distributor, string Protocol, DateOnly? Day, string Status, bool Registered);
public sealed record SolarConnectionMovement(Guid Id, int Attempt, string Action, string Protocol, DateOnly Day, string Notes,
    string Author, DateTimeOffset Recorded, string? FileName, IReadOnlyList<SolarTechnicalReference> Documents);
public sealed record SolarConnectionView(SolarConnectionSummary Summary, int Version, string Notes, string? DraftFileName, bool CanChange,
    IReadOnlyList<SolarConnectionMovement> History);
public sealed record SolarConnectionProject(Guid Id, string Code, string Title, string Unit, string? Distributor, bool Available, Guid? Connection);
public sealed record SolarConnectionPreview(string Distributor, string Protocol, DateOnly? Day, string Notes, string Status,
    string? FileName, IReadOnlyList<SolarTechnicalReference> Documents);

public sealed partial class SolarEngineering
{
    public const string ConnectionStage = "homologacao";
    public const string ConnectionDraft = "Rascunho";
    public const string ConnectionSubmitted = "Protocolado";
    public const string ConnectionPending = "Pendência";
    public const string ConnectionApproved = "Aprovado";
    private const string ConnectionPrefix = "HC";
    public static IReadOnlyList<string> ConnectionStatuses { get; } = [ConnectionDraft, ConnectionSubmitted, ConnectionPending, ConnectionApproved];
    private IQueryable<SolarConnection> Connections => Within(db.SolarConnections);
    private IQueryable<SolarConnectionEntry> ConnectionEntries => Within(db.SolarConnectionEntries);

    private sealed class ConnectionRow
    {
        public Guid Id { get; init; }
        public ushort Number { get; init; }
        public Guid Project { get; init; }
        public ushort ProjectNumber { get; init; }
        public required string ProjectTitle { get; init; }
        public Guid Order { get; init; }
        public required string Distributor { get; init; }
        public required string Protocol { get; init; }
        public DateOnly? Day { get; init; }
        public required string Status { get; init; }
        public required string Notes { get; init; }
        public string? DraftFileName { get; init; }
        public int Version { get; init; }
        public bool Registered { get; init; }
    }

    private IQueryable<ConnectionRow> ConnectionRows() =>
        from record in Connections.AsNoTracking()
        join project in Projects.AsNoTracking() on record.ProjectId equals project.Id
        join order in VisibleOrders on record.OrderId equals order.Id
        select new ConnectionRow { Id = record.Id, Number = record.Number, Project = project.Id, ProjectNumber = project.Number,
            ProjectTitle = project.Title, Order = order.Id, Distributor = record.Distributor, Protocol = record.Protocol, Day = record.Day,
            Status = record.Status, Notes = record.Notes, DraftFileName = record.FileName, Version = record.Version, Registered = record.RegisteredEventId != null };

    private static SolarConnectionSummary ConnectionSummary(ConnectionRow row) => new(row.Id, RecordCode.Format(row.Number, ConnectionPrefix),
        row.Project, RecordCode.Format(row.ProjectNumber, "PF"), row.ProjectTitle, row.Order, row.Distributor, row.Protocol, row.Day, row.Status, row.Registered);

    public async Task<SolarPage<SolarConnectionSummary>> ListConnectionsAsync(Guid? project, string? search, string? status, int page, CancellationToken ct)
    {
        Require();
        var query = ConnectionRows();
        if (project is Guid projectId)
        {
            _ = await ProjectDetailAsync(projectId, ct);
            query = query.Where(row => row.Project == projectId);
        }
        if (!string.IsNullOrEmpty(status))
        {
            if (!ConnectionStatuses.Contains(status)) throw new InvalidData("Selecione uma situação de homologação válida.");
            query = query.Where(row => row.Status == status);
        }
        var term = CompanyService.Text(search, "Busca", 150, false);
        if (term.Length > 0)
        {
            var connectionCode = RecordCode.Parse(term, ConnectionPrefix);
            var projectCode = RecordCode.Parse(term, "PF");
            query = query.Where(row => row.Number == connectionCode || row.ProjectNumber == projectCode || row.ProjectTitle.Contains(term)
                || row.Distributor.Contains(term) || row.Protocol.Contains(term)
                || ConnectionEntries.Any(entry => entry.ConnectionId == row.Id && entry.Protocol.Contains(term)));
        }
        var rows = await PageAsync(query.OrderByDescending(row => row.Number), page, ct);
        return new(rows.Rows.Select(ConnectionSummary).ToArray(), rows.More);
    }

    public async Task<SolarConnectionView> ReadConnectionAsync(Guid id, CancellationToken ct)
    {
        Require();
        var current = await ConnectionRows().SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
        var (project, order) = await ProjectDetailAsync(current.Project, ct);
        var entries = await ConnectionEntries.AsNoTracking().Where(entry => entry.ConnectionId == id).OrderByDescending(entry => entry.Version)
            .Select(entry => new { entry.Id, entry.Attempt, entry.Action, entry.Protocol, entry.Day, entry.Notes, entry.Author, entry.Recorded, entry.FileName,
                entry.Documents }).ToListAsync(ct);
        return new(ConnectionSummary(current), current.Version, current.Notes, current.DraftFileName,
            !current.Registered && current.Status != ConnectionApproved && await ConnectionAvailableAsync(project, order, ct),
            entries.Select(entry => new SolarConnectionMovement(entry.Id, entry.Attempt, entry.Action, entry.Protocol, entry.Day, entry.Notes,
                entry.Author, entry.Recorded, entry.FileName, ReadConnectionDocuments(entry.Documents))).ToArray());
    }

    internal static IReadOnlyList<SolarTechnicalReference> ReadConnectionDocuments(string data) => JsonSerializer.Deserialize<SolarTechnicalReference[]>(data) ?? [];

    internal static string ConnectionCode(ushort number) => RecordCode.Format(number, ConnectionPrefix);

    public async Task<SolarConnectionProject> ConnectionProjectAsync(Guid id, CancellationToken ct)
    {
        Require();
        var (project, order) = await ProjectDetailAsync(id, ct);
        var intake = await Within(db.SolarOrderIntakes).AsNoTracking().Where(row => row.OrderId == order.Id).Select(row => row.Snapshot).SingleOrDefaultAsync(ct);
        var existing = await Connections.Where(row => row.ProjectId == id).Select(row => (Guid?)row.Id).SingleOrDefaultAsync(ct);
        return new(project.Id, RecordCode.Format(project.Number, "PF"), project.Title, ReadProjectScope(project.Scope).Unit,
            intake is null ? null : JsonSerializer.Deserialize<SolarIntakeSnapshot>(intake)?.Distributor,
            await ConnectionAvailableAsync(project, order, ct), existing);
    }

    public async Task<IReadOnlyList<SolarEngineeringOption>> ConnectionProjectsAsync(CancellationToken ct)
    {
        Require();
        var candidates = await (from project in Projects.AsNoTracking() join order in VisibleOrders on project.OrderId equals order.Id
                                where project.RegisteredEventId != null && !order.Archived && order.Closed == null
                                    && !Connections.Any(row => row.ProjectId == project.Id)
                                orderby project.Number descending select new { project, order }).ToListAsync(ct);
        var choices = new List<SolarEngineeringOption>();
        foreach (var item in candidates)
            if (await ConnectionAvailableAsync(item.project, item.order, ct))
                choices.Add(new(item.project.Id, $"{RecordCode.Format(item.project.Number, "PF")} · {item.project.Title}"));
        return choices;
    }

    private async Task<bool> ConnectionAvailableAsync(SolarProject project, WorkOrder order, CancellationToken ct) =>
        project.RegisteredEventId.HasValue && !order.Archived && order.Closed is null && await work.CurrentStageIsAsync(order, ConnectionStage, ct)
        && await Within(db.WorkEvents).AnyAsync(evt => evt.OrderId == order.Id && evt.Stage == Installation && !evt.Held, ct);

    private static SolarConnectionInput CleanConnection(Guid? id, SolarConnectionInput input, bool movement)
    {
        if (input.Day is { } day && (day.Year < 2000 || day > Today) || movement && input.Day is null)
            throw new InvalidData("Informe uma data válida até hoje.");
        return input with { Operation = Key(id ?? input.Operation), Project = Key(input.Project),
            Distributor = CompanyService.Text(input.Distributor, "Distribuidora", 150), Protocol = CompanyService.Text(input.Protocol, "Protocolo externo", 100, movement),
            Notes = CompanyService.Text(input.Notes, "Pendência ou retorno", 1500, false) };
    }

    private static string ConnectionHash(SolarConnectionInput input, string? action, SolarFile? file) => Fingerprint(new { input, action, file?.Name,
        Bytes = file is null ? null : Convert.ToHexString(SHA256.HashData(file.Content)) });

    public async Task<Guid> SaveConnectionAsync(Guid? id, SolarConnectionInput input, SolarFileInput? file, CancellationToken ct)
    {
        Require();
        var clean = CleanConnection(id, input, false);
        _ = await ProjectDetailAsync(clean.Project, ct);
        var verified = await VerifySolarAttachmentAsync(file, "O comprovante", ct);
        await LockAsync(ct);
        var (project, order) = await ProjectDetailAsync(clean.Project, ct);
        var row = await Connections.SingleOrDefaultAsync(item => item.ProjectId == project.Id, ct);
        var hash = ConnectionHash(clean, null, verified);
        if (id is null && row is not null)
        {
            if (row.Id == clean.Operation) return Replay(row.Id, hash, row.CreateHash);
            throw new ConcurrentEdit("Este projeto já tem uma homologação.");
        }
        if (id.HasValue && row?.Id != id) throw new MissingRecord();
        if (!await ConnectionAvailableAsync(project, order, ct)) throw new InvalidData("O projeto precisa ter instalação registrada e estar na etapa de homologação.");
        if (row is null)
        {
            row = new() { Id = clean.Operation, CompanyId = Company, BranchId = Branch, OrderId = order.Id, ProjectId = project.Id,
                Status = ConnectionDraft, CreateHash = hash };
            db.SolarConnections.Add(row);
        }
        else
        {
            if (row.Status != ConnectionDraft || row.Version != clean.Version) throw new ConcurrentEdit("Consulte a situação atual da homologação.");
            row.Version++;
        }
        (row.Distributor, row.Protocol, row.Day, row.Notes) = (clean.Distributor!, clean.Protocol!, clean.Day, clean.Notes!);
        if (verified is not null) (row.FileName, row.FileMedia, row.FileContent) = (verified.Name, verified.Media, verified.Content);
        audit.Log(row.Id, id.HasValue ? "solar.homologacao_editar" : "solar.homologacao_cadastrar");
        await db.SaveChangesAsync(ct);
        return row.Id;
    }

    public static string? ConnectionActionStatus(string? current, string? action) => (current, action) switch
    {
        (ConnectionDraft, "protocolar") or (ConnectionPending, "reapresentar") => ConnectionSubmitted,
        (ConnectionSubmitted, "pendencia") => ConnectionPending,
        (ConnectionSubmitted, "aprovar") => ConnectionApproved,
        _ => null
    };

    public static string ConnectionActionLabel(string action) => action switch
    {
        "protocolar" => "Protocolo registrado",
        "pendencia" => "Retorno com pendência",
        "reapresentar" => "Documentação reapresentada",
        "aprovar" => "Aprovação da distribuidora",
        _ => "Registro de homologação"
    };

    private async Task<(string Status, SolarConnectionEntry? Previous, IReadOnlyList<SolarTechnicalReference> Documents)> PlanConnectionMovementAsync(
        SolarConnection row, WorkOrder order, SolarProject project, SolarConnectionInput input, string action, CancellationToken ct)
    {
        if (row.Version != input.Version || !await ConnectionAvailableAsync(project, order, ct)
            || ConnectionActionStatus(row.Status, action) is not { } status)
            throw new ConcurrentEdit("A situação mudou. Abra a homologação e confira a ação disponível.");
        if (input.Distributor != row.Distributor || (action is "pendencia" or "aprovar") && input.Protocol != row.Protocol)
            throw new InvalidData("Confirme a distribuidora e o protocolo vigente da homologação.");
        if (action == "pendencia" && string.IsNullOrEmpty(input.Notes) || action == "reapresentar" && string.IsNullOrEmpty(input.Notes))
            throw new InvalidData("Descreva a pendência recebida ou a correção enviada.");
        var last = await ConnectionEntries.AsNoTracking().Where(entry => entry.ConnectionId == row.Id)
            .OrderByDescending(entry => entry.Version).Select(entry => new SolarConnectionEntry
            { Attempt = entry.Attempt, Day = entry.Day, Documents = entry.Documents }).FirstOrDefaultAsync(ct);
        if (last is not null && input.Day < last.Day) throw new InvalidData("A data precisa ser igual ou posterior à do registro anterior.");
        IReadOnlyList<SolarTechnicalReference> documents = last is null ? [] : ReadConnectionDocuments(last.Documents);
        if (status == ConnectionSubmitted)
        {
            if (await (from entry in ConnectionEntries join other in Connections on entry.ConnectionId equals other.Id
                       where other.Id != row.Id && other.Distributor == row.Distributor && entry.Protocol == input.Protocol select entry.Id).AnyAsync(ct))
                throw new ConcurrentEdit("Este protocolo já está vinculado a outro projeto da filial para a mesma distribuidora.");
            documents = (await work.SolarTechnicalStageAsync(order.Id, ct))?.Documents ?? [];
            if (documents.Count == 0) throw new InvalidData("Publique a documentação técnica do projeto antes de registrar o protocolo.");
        }
        return (status, last, documents);
    }

    public async Task<SolarConnectionPreview> PreviewConnectionAsync(Guid? id, SolarConnectionInput input, string? action, SolarFileInput? file, CancellationToken ct)
    {
        Require();
        var clean = CleanConnection(action is null ? id : null, input, action is not null);
        var (project, order) = await ProjectDetailAsync(clean.Project, ct);
        if (!await ConnectionAvailableAsync(project, order, ct)) throw new InvalidData("O projeto precisa ter instalação registrada e estar na etapa de homologação.");
        var row = id is null ? null : await Connections.AsNoTracking().SingleOrDefaultAsync(item => item.Id == id && item.ProjectId == project.Id, ct) ?? throw new MissingRecord();
        var verified = await VerifySolarAttachmentAsync(file, "O comprovante", ct);
        if (action is null)
        {
            if (row is not null && (row.Status != ConnectionDraft || row.Version != clean.Version)) throw new ConcurrentEdit();
            return new(clean.Distributor!, clean.Protocol!, clean.Day, clean.Notes!, ConnectionDraft, verified?.Name ?? row?.FileName, []);
        }
        if (row is null) throw new MissingRecord();
        var plan = await PlanConnectionMovementAsync(row, order, project, clean, action, ct);
        return new(row.Distributor, clean.Protocol!, clean.Day, clean.Notes!, plan.Status, verified?.Name ?? (action == "protocolar" ? row.FileName : null), plan.Documents);
    }

    public async Task<Guid> MoveConnectionAsync(Guid id, SolarConnectionInput input, string action, SolarFileInput? file, CancellationToken ct)
    {
        Require();
        var clean = CleanConnection(null, input, true);
        _ = await ProjectDetailAsync(clean.Project, ct);
        var verified = await VerifySolarAttachmentAsync(file, "O comprovante", ct);
        await LockAsync(ct);
        var (project, order) = await ProjectDetailAsync(clean.Project, ct);
        var row = await Connections.SingleOrDefaultAsync(item => item.Id == id && item.ProjectId == project.Id, ct) ?? throw new MissingRecord();
        var hash = ConnectionHash(clean, action, verified);
        var repeat = await ConnectionEntries.AsNoTracking().Where(entry => entry.Id == clean.Operation && entry.ConnectionId == id)
            .Select(entry => entry.RequestHash).SingleOrDefaultAsync(ct);
        if (repeat is not null) return Replay(clean.Operation, hash, repeat);
        var plan = await PlanConnectionMovementAsync(row, order, project, clean, action, ct);
        var storedProof = action == "protocolar" && row.FileContent is { Length: > 0 } && verified is null
            ? new SolarFile(row.FileName!, row.FileMedia!, row.FileContent) : verified;
        if (action != "pendencia" && storedProof is null) throw new InvalidData("Anexe o comprovante da distribuidora para registrar este evento.");
        var entry = new SolarConnectionEntry { Id = clean.Operation, CompanyId = Company, BranchId = Branch, OrderId = order.Id, ConnectionId = id,
            Version = ++row.Version, Attempt = (plan.Previous?.Attempt ?? 0) + (plan.Status == ConnectionSubmitted ? 1 : 0), Action = action,
            Protocol = clean.Protocol!, Day = clean.Day!.Value, Notes = clean.Notes!, Author = access.User.Name, Recorded = DateTimeOffset.UtcNow,
            Documents = JsonSerializer.Serialize(plan.Documents), RequestHash = hash, FileName = storedProof?.Name, FileMedia = storedProof?.Media,
            FileContent = storedProof?.Content };
        (row.Status, row.Protocol, row.Day, row.Notes) = (plan.Status, entry.Protocol, entry.Day, entry.Notes);
        (row.FileName, row.FileMedia, row.FileContent) = (null, null, null);
        db.SolarConnectionEntries.Add(entry);
        audit.Log(id, "solar.homologacao_" + action);
        await db.SaveChangesAsync(ct);
        return entry.Id;
    }

    public async Task<SolarFile> ConnectionFileAsync(Guid id, Guid? movement, CancellationToken ct)
    {
        Require();
        if (!await ConnectionRows().AnyAsync(row => row.Id == id, ct)) throw new MissingRecord();
        var attachment = movement.HasValue
            ? await ConnectionEntries.AsNoTracking().Where(entry => entry.Id == movement && entry.ConnectionId == id && entry.FileContent != null)
                .Select(entry => new SolarFile(entry.FileName!, entry.FileMedia!, entry.FileContent!)).SingleOrDefaultAsync(ct)
            : await Connections.AsNoTracking().Where(row => row.Id == id && row.Status == ConnectionDraft && row.FileContent != null)
                .Select(row => new SolarFile(row.FileName!, row.FileMedia!, row.FileContent!)).SingleOrDefaultAsync(ct);
        if (attachment is null) throw new MissingRecord();
        audit.Log(id, "solar.homologacao_baixar");
        await db.SaveChangesAsync(ct);
        return attachment;
    }
}
