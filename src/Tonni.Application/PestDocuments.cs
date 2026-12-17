using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record PestDocumentInput(Guid Operation, Guid Order, string? Kind, string? Mode, Guid? Responsible,
    string? Title, Guid? Inspection, Guid? Revision, string? RevisionLabel, string? Notes, int Version = 0);
public sealed record PestDocumentFileRow(Guid Id, int Revision, string Name, string Media, string Author, DateTimeOffset Created);
public sealed record PestDocumentDetail(PestDocument Record, string OrderCode, string OrderTitle, string? InspectionCode, bool OrderArchived,
    IReadOnlyList<PestDocumentFileRow> Files)
{
    public string Code => RecordCode.Format(Record.Number, PestDocuments.Prefix);
    public string Status => Record.Archived ? PestDocuments.Archived : Record.RegisteredAt.HasValue ? PestDocuments.Registered : PestDocuments.Draft;
}
public sealed record PestDocumentSource(Guid Id, string Code, string Title, string Client, bool Archived, Guid? Assigned, bool ContractReady,
    IReadOnlyList<PestChoice> Inspections);
public sealed record PestDocumentBinary(string Name, string Media, byte[] Bytes);

public sealed partial class PestDocuments(TonniDb db, Access access, AccessService audit, Product product, WorkService work,
    PestVisits visits, DocumentTemplates templates, IObjectStore storage, FileVerification verifier)
{
    public const string Prefix = "LD";
    public const string Report = "Laudo";
    public const string Statement = "Termo de vistoria";
    public const string Contract = "Contrato";
    public const string Certificate = "Certificado";
    public const string Received = "Arquivo recebido";
    public const string Generated = "Gerado no Tonni";
    public const string StageEmission = "Emissão da ordem";
    public const string Draft = "Rascunho";
    public const string Registered = "Registrado";
    public const string Archived = "Arquivado";
    public const int PageSize = 25;
    public static IReadOnlyList<string> Kinds { get; } = [Report, Statement, Contract];
    public static IReadOnlyList<string> Origins { get; } = [Generated, Received, StageEmission];
    public static IReadOnlyList<string> States { get; } = [Draft, Registered, Archived];
    public bool MayWrite => access.Unit.Can(Permission.Reports);
    public bool MayArchive => access.Unit.Administrator;
    public bool MayViewContracts => access.Unit.Can(Permission.Finance);

    public void Require(bool write = false)
    {
        if (product.Slug != "dedetizacao") throw new MissingRecord();
        access.Require(Permission.Operations);
        if (write) access.Require(Permission.Reports);
    }

    private IQueryable<T> Local<T>(IQueryable<T> rows) where T : class, IBranchRecord =>
        rows.Where(row => row.CompanyId == access.CompanyId && row.BranchId == access.BranchId);
    private IQueryable<WorkOrder> Orders => Local(db.Orders).Where(row => access.Unit.Administrator || row.AssignedId == access.User.Id);
    private IQueryable<PestDocument> Documents => Local(db.PestDocuments).Where(row => (MayViewContracts || row.Kind != Contract)
        && Orders.Any(order => order.Id == row.OrderId));
    private IQueryable<PestDocumentFile> Files => Local(db.PestDocumentFiles);
    private IQueryable<PestInspection> Inspections(Guid order) => Local(db.PestInspections).AsNoTracking().Where(row => row.OrderId == order
        && (row.Status == PestMonitoring.Registered || row.Status == PestMonitoring.Reviewed));

    public Task<PestChoice[]> TechniciansAsync(CancellationToken ct) => visits.TechniciansAsync(ct);

    public Task<IReadOnlyList<WorkSummary>> SearchOrdersAsync(string? search, CancellationToken ct)
    {
        Require(true);
        return work.ListAsync(CompanyService.Text(search, "Busca", 150, false), 0, 50, ct);
    }

    public async Task<PestDocumentSource> SourceAsync(Guid id, CancellationToken ct)
    {
        Require();
        var order = await work.GetAsync(id, false, ct);
        var inspections = await Inspections(id).Where(row => row.ClientUnitId == order.Order.ClientUnitId)
            .OrderByDescending(row => row.InspectedOn).ThenByDescending(row => row.Number).Take(100).ToArrayAsync(ct);
        return new(id, order.Order.Number, order.Order.Title, order.Client, order.Order.Archived, order.Order.AssignedId, ContractReady(order),
            inspections.Select(row => new PestChoice(row.Id, $"{PestMonitoring.InspectionCode(row.Number)} · {row.InspectedOn:dd/MM/yyyy} · {row.Point}")).ToArray());
    }

    public async Task<PestDocumentDetail> DetailAsync(Guid id, CancellationToken ct)
    {
        Require();
        var found = await (from row in Documents.AsNoTracking() join order in Orders on row.OrderId equals order.Id
                           join item in Local(db.PestInspections).AsNoTracking() on row.InspectionId equals item.Id into joined
                           from item in joined.DefaultIfEmpty()
                           where row.Id == id select new { Document = row, order.SequenceNumber, order.Title, order.Archived, Inspection = (ushort?)item.Number })
            .SingleOrDefaultAsync(ct) ?? throw new MissingRecord();
        var files = await Files.AsNoTracking().Where(row => row.DocumentId == id).OrderByDescending(row => row.Revision)
            .Select(row => new PestDocumentFileRow(row.Id, row.Revision, row.Name, row.Media, row.Actor, row.Created)).ToArrayAsync(ct);
        return new(found.Document, RecordCode.Format(found.SequenceNumber, RecordCode.OrderPrefix), found.Title,
            found.Inspection is ushort number ? PestMonitoring.InspectionCode(number) : null, found.Archived, files);
    }

    public async Task<DocumentOption[]> ModelsAsync(Guid? selected, CancellationToken ct)
    {
        Require(true);
        return await (from revision in db.DocumentRevisions.AsNoTracking()
                      join template in db.DocumentTemplates.AsNoTracking() on revision.TemplateId equals template.Id
                      where revision.CompanyId == access.CompanyId && template.CompanyId == access.CompanyId
                         && (template.Kind == "Relatório" || template.Kind == "Termo")
                         && (revision.Id == selected || template.Active && revision.Number == template.Published)
                      orderby revision.Name, revision.Number
                      select new DocumentOption(revision.Id, revision.Name, revision.Number, template.Active, template.Kind)).ToArrayAsync(ct);
    }

    public async Task<Guid> SaveAsync(Guid? id, PestDocumentInput input, CancellationToken ct, Upload? upload = null)
    {
        Require(true);
        ValidateOperation(input.Operation);
        if (!Kinds.Contains(input.Kind) || input.Mode is not (Generated or Received))
            throw new InvalidData("Selecione o tipo e a origem do documento.");
        if (input.Kind == Contract) access.Require(Permission.Finance);
        if (input.Kind == Contract && input.Mode != Received)
            throw new InvalidData("Emita o contrato pela etapa da ordem ou registre um arquivo recebido nesta central.");
        if (input.Mode == Generated && (upload is not null || !input.Inspection.HasValue)
            || input.Mode == Received && (input.Inspection.HasValue || input.Revision.HasValue))
            throw new InvalidData("Use uma inspeção confirmada para gerar o documento ou selecione a origem Arquivo recebido.");
        var data = upload is null ? null : await VerifyFileAsync(upload, ct);
        await LockAsync(ct);
        var order = await work.GetAsync(input.Order, false, ct);
        if (!id.HasValue && await Documents.AsNoTracking().SingleOrDefaultAsync(row => row.CreatorId == access.User.Id && row.OperationId == input.Operation, ct) is { } replay)
        {
            if (replay.OrderId != input.Order || replay.Kind != input.Kind || replay.Mode != input.Mode)
                throw new ConcurrentEdit("Identificador de cadastro já utilizado.");
            return replay.Id;
        }
        if (order.Order.Archived) throw new InvalidData("Restaure a ordem para incluir ou editar documentos.");
        if (input.Kind == Contract && !ContractReady(order)) throw new InvalidData("Registre a etapa de contrato antes de incluir o arquivo recebido.");
        var row = id.HasValue ? await FindAsync(id.Value, ct) : new PestDocument { CompanyId = access.CompanyId, BranchId = access.BranchId,
            OrderId = order.Order.Id, Kind = input.Kind!, Mode = input.Mode, CreatorId = access.User.Id, OperationId = input.Operation, Created = DateTimeOffset.UtcNow };
        if (id.HasValue)
        {
            RequireDraft(row, input.Version);
            if (row.OrderId != input.Order || row.Kind != input.Kind || row.Mode != input.Mode)
                throw new InvalidData("A ordem, o tipo e a origem do documento são definidos no cadastro.");
            row.Version++;
        }
        else
        {
            var max = await Local(db.PestDocuments).MaxAsync(item => (int?)item.Number, ct) ?? 0;
            if (max >= ushort.MaxValue) throw new InvalidData("A sequência de documentos da filial atingiu o limite.");
            row.Number = (ushort)(max + 1);
            db.PestDocuments.Add(row);
        }
        var responsible = (await TechniciansAsync(ct)).SingleOrDefault(person => person.Id == input.Responsible)
            ?? throw new InvalidData("Escolha um responsável habilitado na filial.");
        if (input.Inspection is Guid inspection)
            row.InspectionVersion = (await FindInspectionAsync(order, inspection, ct)).Version;
        var model = input.Revision.HasValue ? (await ModelsAsync(row.RevisionId, ct)).SingleOrDefault(item => item.Id == input.Revision
            && item.Kind == (input.Kind == Report ? "Relatório" : "Termo")) ?? throw new InvalidData("Selecione uma revisão publicada compatível com o documento.") : null;
        row.InspectionId = input.Inspection;
        row.RevisionId = model?.Id;
        row.ResponsibleId = responsible.Id;
        row.Responsible = responsible.Name;
        row.Client = order.Client;
        row.Title = CompanyService.Text(input.Title, "Título do documento", 160);
        row.RevisionLabel = model is null ? CompanyService.Text(input.RevisionLabel, "Referência do modelo ou revisão", 170, false)
            : $"{model.Name} · revisão {model.Revision}";
        row.Notes = CompanyService.Text(input.Notes, "Observações do documento", 2400, false);
        await PersistAsync(row, data, input.Operation, id.HasValue ? "dedet.documento_editar" : "dedet.documento_criar", ct);
        return row.Id;
    }

    public async Task<Guid> AttachAsync(Guid id, int version, Guid operation, Upload upload, CancellationToken ct)
    {
        Require(true);
        ValidateOperation(operation);
        var data = await VerifyFileAsync(upload, ct);
        await LockAsync(ct);
        var row = await FindAsync(id, ct);
        if (row.Mode != Received) throw new InvalidData("O documento foi configurado para geração pelo Tonni.");
        if (await Files.AsNoTracking().Where(item => item.DocumentId == id && item.OperationId == operation && item.ActorId == access.User.Id)
            .Select(item => (Guid?)item.Id).SingleOrDefaultAsync(ct) is Guid replay) return replay;
        RequireDraft(row, version);
        if (!await Orders.AnyAsync(order => order.Id == row.OrderId && !order.Archived, ct)) throw new InvalidData("Restaure a ordem antes de anexar arquivos.");
        row.Version++;
        return (await PersistAsync(row, data, operation, "dedet.documento_anexar", ct))!.Value;
    }

    public async Task SetActiveAsync(Guid id, PestActivation input, CancellationToken ct)
    {
        Require();
        access.RequireAdmin();
        await LockAsync(ct);
        var row = await FindAsync(id, ct);
        if (row.Version != input.Version) throw new ConcurrentEdit();
        if (row.Archived == !input.Active) return;
        row.Archived = !input.Active;
        row.Version++;
        audit.Log(id, "dedet.documento_situacao", detail: row.Archived ? Archived : "Restaurado");
        await db.SaveChangesAsync(ct);
    }

    private async Task<PestInspection> FindInspectionAsync(WorkView order, Guid inspection, CancellationToken ct) =>
        await Inspections(order.Order.Id).SingleOrDefaultAsync(row => row.ClientUnitId == order.Order.ClientUnitId && row.Id == inspection, ct)
        ?? throw new InvalidData("Selecione uma inspeção de manejo confirmada e vinculada a esta ordem.");

    private static bool ContractReady(WorkView order) => order.History.Any(row => row.Stage == "contratos" && !row.Held);

    private static void ValidateOperation(Guid operation)
    {
        if (operation == Guid.Empty) throw new InvalidData("Identifique o envio antes de salvar.");
    }

    private static void RequireDraft(PestDocument row, int version)
    {
        if (row.Version != version) throw new ConcurrentEdit();
        if (row.Archived || row.RegisteredAt.HasValue) throw new InvalidData("Apenas rascunhos ativos podem ser alterados.");
    }

    private async Task LockAsync(CancellationToken ct)
    {
        if (!await DbScope.LockActiveBranchAsync(db, access.CompanyId, access.BranchId, ct)) throw new MissingRecord();
    }

    private async Task<PestDocument> FindAsync(Guid id, CancellationToken ct) => await Documents.SingleOrDefaultAsync(row => row.Id == id, ct)
        ?? throw new MissingRecord();
}
