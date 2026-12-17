using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record SolarHandoverInput(Guid Operation, Guid Project, DateOnly? Day, string? Responsible, string? Recipient,
    bool Documented, string? Notes, int Version = 0);
public sealed record SolarHandoverSnapshot(Guid Id, string Code, int Version, DateOnly Day, string Responsible, string Recipient,
    bool Documented, string Notes, string? ProofName, SolarHandoverTermDefaults? Term = null);
public sealed record SolarHandoverView(Guid Project, string ProjectCode, string Title, Guid Order, string OrderCode, string Client,
    SolarHandoverSnapshot Record, bool Active, bool Registered, bool Pending, bool OrderOpen, IReadOnlyList<SolarTechnicalReference> Documents, string? TermCode = null)
{
    public bool CanEdit => Active && !Registered && !Pending && OrderOpen;
    public bool CanRegister => CanEdit && Record.Documented && Documents.Count > 0;
    public string Status => Registered ? "Entregue" : !Active ? "Arquivada" : Pending ? "Aguardando aprovação" : "Em preparação";
}
public sealed record SolarHandoverResult(Guid Id, bool Registered, bool Pending, bool Held);

public sealed partial class SolarEngineering
{
    public const string DeliveryStage = "entrega";
    public const string DeliveryTitle = "Entrega técnica";
    public const string DeliveryPath = "/entrega-tecnica";
    private IQueryable<SolarHandover> Handovers => Within(db.SolarHandovers);

    private sealed class DeliveryRow
    {
        public Guid Id { get; init; }
        public Guid Project { get; init; }
        public ushort ProjectNumber { get; init; }
        public Guid Order { get; init; }
        public ushort OrderNumber { get; init; }
        public required string Title { get; init; }
        public ushort Number { get; init; }
        public int Version { get; init; }
        public DateOnly Day { get; init; }
        public required string Responsible { get; init; }
        public required string Recipient { get; init; }
        public bool Documented { get; init; }
        public required string Notes { get; init; }
        public string? ProofName { get; init; }
        public bool Active { get; init; }
        public bool Registered { get; init; }
        public bool Pending { get; init; }
        public bool OrderOpen { get; init; }
        public required string Scope { get; init; }
        public required string Documents { get; init; }
        public string? TermSettingsJson { get; init; }
        public string? TermCode { get; init; }
    }

    private IQueryable<DeliveryRow> DeliveryRows() => from row in Handovers.AsNoTracking()
        join project in Within(db.SolarProjects).AsNoTracking() on row.ProjectId equals project.Id
        join order in VisibleOrders on row.OrderId equals order.Id
        select new DeliveryRow
        {
            Id = row.Id, Project = row.ProjectId, ProjectNumber = project.Number, Order = order.Id, OrderNumber = order.SequenceNumber,
            Title = project.Title, Number = row.Number, Version = row.Version, Day = row.Day, Responsible = row.Responsible,
            Recipient = row.Recipient, Documented = row.Documented, Notes = row.Notes, ProofName = row.ProofName, Active = row.Active,
            Registered = row.RegisteredEventId.HasValue, Pending = db.WorkApprovals.Any(approval => approval.CompanyId == Company && approval.BranchId == Branch
                && approval.OrderId == order.Id && approval.Approved == null), OrderOpen = !order.Archived && order.Closed == null,
            Scope = project.Scope, Documents = row.Documents, TermSettingsJson = row.TermSettingsJson, TermCode = row.TermCode
        };

    private static SolarHandoverView HandoverView(DeliveryRow row) =>
        new(row.Project, RecordCode.Format(row.ProjectNumber, "PF"), row.Title, row.Order, RecordCode.Format(row.OrderNumber, RecordCode.OrderPrefix),
            ReadProjectScope(row.Scope).Client,
            new(row.Id, DeliveryCode(row.Number), row.Version, row.Day, row.Responsible, row.Recipient, row.Documented, row.Notes, row.ProofName,
                ParseHandoverTermSettings(row.TermSettingsJson)),
            row.Active, row.Registered, row.Pending, row.OrderOpen, ReadConnectionDocuments(row.Documents), row.TermCode);

    public static string DeliveryCode(ushort number) => RecordCode.Format(number, "ET");
    internal static SolarHandoverSnapshot HandoverSnapshot(SolarHandover row) =>
        new(row.Id, DeliveryCode(row.Number), row.Version, row.Day, row.Responsible, row.Recipient, row.Documented, row.Notes, row.ProofName,
            ParseHandoverTermSettings(row.TermSettingsJson));

    public async Task<SolarPage<SolarHandoverView>> ListHandoversAsync(Guid? project, string? search, bool archived, int page, CancellationToken ct)
    {
        Require();
        if (project.HasValue) await ReadProjectAsync(project.Value, ct);
        var filter = DeliveryRows().Where(row => row.Active != archived && (!project.HasValue || row.Project == project));
        var term = CompanyService.Text(search, "Busca", 150, false);
        if (term.Length > 0)
        {
            var number = RecordCode.Parse(term, "ET");
            var code = term.ToUpperInvariant();
            filter = filter.Where(row => row.Number == number || row.TermCode == code || row.Title.Contains(term)
                || row.Recipient.Contains(term) || row.Responsible.Contains(term));
        }
        var result = await PageAsync(filter.OrderByDescending(row => row.Number), page, ct);
        return new(result.Rows.Select(HandoverView).ToArray(), result.More);
    }

    public async Task<SolarHandoverView> ReadHandoverAsync(Guid id, CancellationToken ct)
    {
        Require();
        return HandoverView(await DeliveryRows().SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord());
    }

    public async Task<SolarEngineeringOption[]> HandoverProjectsAsync(CancellationToken ct)
    {
        Require();
        var options = await (from project in Within(db.SolarProjects).AsNoTracking()
                             join order in VisibleOrders on project.OrderId equals order.Id
                             where project.RegisteredEventId != null && !order.Archived && order.Closed == null
                                && Within(db.SolarConnections).Any(row => row.ProjectId == project.Id && row.RegisteredEventId != null)
                                && !Handovers.Any(row => row.ProjectId == project.Id)
                             orderby project.Number descending
                             select new { project.Id, project.Number, project.Title }).ToArrayAsync(ct);
        return options.Select(row => new SolarEngineeringOption(row.Id, $"{RecordCode.Format(row.Number, "PF")} · {row.Title}")).ToArray();
    }

    public async Task<Guid> SaveHandoverAsync(Guid? id, SolarHandoverInput input, SolarFileInput? proof, CancellationToken ct)
    {
        await LockAsync(ct);
        if (input.Day is not { Year: >= 2000 and <= 2100 } day || day > Today) throw new InvalidData("Informe a data em que ocorreu a entrega.");
        var clean = input with { Operation = Key(id ?? input.Operation), Responsible = CompanyService.Text(input.Responsible, "Responsável pela entrega", 150),
            Recipient = CompanyService.Text(input.Recipient, "Recebedor", 150), Notes = CompanyService.Text(input.Notes, "Observações", 1500, false) };
        var hash = Fingerprint(new { clean, proof?.Name, Content = proof is null ? null : Convert.ToHexString(SHA256.HashData(proof.Content)) });
        var current = await DeliveryRows().SingleOrDefaultAsync(row => row.Id == clean.Operation, ct);
        if (current is null && id.HasValue) throw new MissingRecord();
        var record = current is null ? null : await Handovers.SingleAsync(row => row.Id == current.Id, ct);
        if (record is not null)
        {
            if (!id.HasValue) return Replay(record.Id, hash, record.CreateHash);
            CheckVersion(record.Version, clean.Version);
            if (!HandoverView(current!).CanEdit || record.ProjectId != clean.Project)
                throw new InvalidData("Edite uma entrega em preparação mantendo o projeto de origem.");
        }
        var project = await ReadProjectAsync(clean.Project, ct);
        var order = await work.GetAsync(project.Plan.Scope.Order, false, ct);
        var approval = order.History.FirstOrDefault(row => row.Stage == ConnectionStage && !row.Held && WorkService.SolarConnectionAt(row) is not null);
        if (!project.Registered || order.Next?.Key != DeliveryStage || !order.CanAdvance || approval is null)
            throw new InvalidData("Registre a homologação da distribuidora na operação para preparar a entrega.");
        if (day < WorkService.SolarConnectionAt(approval)!.Approved) throw new InvalidData("A entrega deve ocorrer na data da homologação ou depois.");
        var package = await work.SolarTechnicalStageAsync(order.Order.Id, ct);
        if (clean.Documented && package is not { Documents.Count: > 0 })
            throw new InvalidData("Publique os documentos técnicos antes de confirmar que foram entregues.");
        if (record is null && await Handovers.AnyAsync(row => row.ProjectId == clean.Project, ct))
            throw new ConcurrentEdit("Este projeto já tem uma ficha de entrega.");
        var file = await VerifySolarAttachmentAsync(proof, "O comprovante", ct);
        if (record is null)
        {
            var settings = await ReadHandoverTermSettingsAsync(ct);
            record = new SolarHandover { Id = clean.Operation, CompanyId = Company, BranchId = Branch, ProjectId = clean.Project,
                OrderId = order.Order.Id, CreateHash = hash,
                TermSettingsJson = JsonSerializer.Serialize(settings with { Version = 0, Numbering = null, LinkDays = null, ElectronicSignature = null }) };
            db.SolarHandovers.Add(record);
        }
        else record.Version++;
        (record.Day, record.Responsible, record.Recipient, record.Documented, record.Notes) = (day, clean.Responsible!, clean.Recipient!, clean.Documented, clean.Notes!);
        record.Documents = JsonSerializer.Serialize(package?.Documents ?? []);
        if (file is not null) (record.ProofName, record.ProofMedia, record.ProofContent) = (file.Name, file.Media, file.Content);
        audit.Log(record.Id, id.HasValue ? "solar.entrega_editar" : "solar.entrega_cadastrar");
        await db.SaveChangesAsync(ct);
        return record.Id;
    }

    public async Task<SolarHandoverResult> ConfirmHandoverAsync(Guid id, int version, Guid operation, CancellationToken ct)
    {
        await LockAsync(ct);
        var view = await ReadHandoverAsync(id, ct);
        if (view.Registered || view.Pending) return new(id, view.Registered, view.Pending, false);
        CheckVersion(view.Record.Version, version);
        if (!view.CanRegister) throw new InvalidData("Confirme a documentação entregue antes de encerrar o projeto.");
        var workView = await work.GetAsync(view.Order, false, ct);
        var result = await work.AdvanceAsync(view.Order, new(Key(operation), workView.Order.Version, DeliveryStage, []), false, ct);
        return new(id, !result.AwaitingApproval && !result.Held, result.AwaitingApproval, result.Held);
    }

    public async Task SetHandoverActiveAsync(Guid id, int version, bool active, CancellationToken ct)
    {
        await LockAsync(ct, manage: true);
        var view = await ReadHandoverAsync(id, ct);
        CheckVersion(view.Record.Version, version);
        if (view.Registered || view.Pending || !view.OrderOpen) throw new InvalidData("A situação só pode ser alterada durante a preparação da entrega.");
        var row = await Handovers.SingleAsync(row => row.Id == id, ct);
        if (row.Active == active) return;
        row.Active = active;
        row.Version++;
        audit.Log(id, active ? "solar.entrega_restaurar" : "solar.entrega_arquivar");
        await db.SaveChangesAsync(ct);
    }

    public async Task<SolarFile> HandoverProofAsync(Guid id, CancellationToken ct)
    {
        await ReadHandoverAsync(id, ct);
        var file = await Handovers.AsNoTracking().Where(row => row.Id == id && row.ProofContent != null)
            .Select(row => new SolarFile(row.ProofName!, row.ProofMedia!, row.ProofContent!)).SingleOrDefaultAsync(ct) ?? throw new MissingRecord();
        audit.Log(id, "solar.entrega_comprovante");
        await db.SaveChangesAsync(ct);
        return file;
    }

    public async Task<SolarFile> PreviewHandoverAsync(Guid id, CancellationToken ct)
    {
        var view = await ReadHandoverAsync(id, ct);
        var row = view.Record;
        var lines = new List<string> { "Prévia de conferência", $"{access.Unit.Company} · {access.Unit.Branch}",
            $"{view.ProjectCode} · {view.Title} · {view.OrderCode}", $"Cliente: {view.Client}", $"Data da entrega: {row.Day:dd/MM/yyyy}",
            $"Responsável pela entrega: {row.Responsible}", $"Recebedor: {row.Recipient}",
            $"Documentação conferida: {(row.Documented ? "Sim" : "Pendente")}" };
        if (view.TermCode is { } code) lines.Add($"Termo de entrega {code}");
        if (row.Notes.Length > 0) lines.Add("Observações: " + row.Notes);
        if (row.ProofName is not null) lines.Add("Comprovante: " + row.ProofName);
        lines.AddRange(view.Documents.Select(refDoc => $"{refDoc.Code} · revisão {refDoc.Revision} · {refDoc.Title}"));
        var title = "Prévia do termo de entrega técnica";
        if (row.Term is { } term)
        {
            var order = await work.GetAsync(view.Order, false, ct);
            var template = term.Template ?? order.StageDocumentRevisions?.GetValueOrDefault(DeliveryStage);
            if (template is Guid revisionId && revisionId != Guid.Empty)
            {
                var revision = await new DocumentTemplates(db, access, audit, product).PublishedAsync(revisionId, ct) ?? throw new MissingRecord();
                var document = DocumentTemplates.Render(new(revision.Name, revision.Heading, revision.Body), new Dictionary<string, string>
                {
                    ["segmento"] = product.Name, ["empresa"] = access.Unit.Company, ["filial"] = access.Unit.Branch, ["cliente"] = view.Client,
                    ["ordem"] = order.Order.Title, ["protocolo"] = view.OrderCode, ["etapa"] = DeliveryTitle,
                    ["conclusao"] = row.Day.ToString("dd/MM/yyyy"), ["emissao"] = "Prévia"
                });
                title = document.Heading;
                lines.AddRange(["", revision.Name + " · revisão " + revision.Number, document.Body]);
            }
            lines.Add("");
            term.AppendSections(lines);
        }
        audit.Log(id, "solar.entrega_prever");
        await db.SaveChangesAsync(ct);
        var footer = row.Term?.PageInitials == true ? SolarHandoverTermDefaults.InitialsLine : null;
        return new("previa-" + row.Code + ".pdf", "application/pdf", PdfReport.Create(title, lines, footerLine: footer));
    }
}
