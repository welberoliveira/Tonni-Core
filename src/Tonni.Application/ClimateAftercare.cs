using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record ClimateExecution(Guid OrderId, string Number, string Title, string Client, string? Location, string? Room,
    Guid? EquipmentId, string? Equipment, string? Kind, DateTimeOffset Performed, string Technician, string Service,
    string? Temperature, string? Conclusion, bool Archived, Guid? WarrantyId, bool Confirmed, bool TimeKnown, bool Recorded)
{
    public string Origin { get; init; } = ClimateAftercare.OrderSource;
    public string Status { get; init; } = ClimateAftercare.Confirmed;
    public string? Reviewer { get; init; }
    public DateTimeOffset? Decided { get; init; }
    public string? DecisionNote { get; init; }
    public string? Routine { get; init; }
    public bool ScheduleCancelled { get; init; }
}
public sealed record ClimateWarrantyInput(Guid Operation, Guid Order, string Service, DateOnly StartsOn, int Days, string Conditions, int Version = 0);
public sealed record ClimateWarrantyView(Guid Id, string Number, Guid OrderId, string OrderNumber, string Client, string Service,
    DateOnly StartsOn, DateOnly EndsOn, string Conditions, int Version, DateTimeOffset? Issued, string? Issuer,
    DateTimeOffset? Archived, string? ArchiveReason, bool OrderArchived, string State, bool Automatic = false);

public sealed partial class ClimateAftercare(TonniDb db, Access access, AccessService audit, Product product)
{
    public const int PageSize = 25;
    internal const string Prefix = "GT";
    public bool Manage => access.Unit.Administrator;
    private DateOnly Today => ClimateAgenda.LocalDay(DateTimeOffset.UtcNow);

    public void Require(bool manager = false)
    {
        if (product.Slug != "climatizacao") throw new MissingRecord();
        access.Require(Permission.Operations);
        if (manager) access.RequireAdmin();
    }

    private IQueryable<T> Scope<T>(IQueryable<T> rows) where T : class, IBranchRecord =>
        rows.Where(row => row.CompanyId == access.CompanyId && row.BranchId == access.BranchId);

    private IQueryable<WorkOrder> Orders()
    {
        var user = access.User.Id;
        var manager = Manage;
        return Scope(db.Orders).AsNoTracking().Where(row => manager || row.AssignedId == user);
    }

    private IQueryable<WorkEvent> Events(string stage) => Scope(db.WorkEvents).AsNoTracking()
        .Where(row => row.Stage == stage && !row.Held && !row.Clinical);

    private sealed record ExecutionRow
    {
        public Guid OrderId { get; init; }
        public ushort Sequence { get; init; }
        public string Title { get; init; } = "";
        public Guid ClientId { get; init; }
        public string Client { get; init; } = "";
        public string? PlaceKey { get; init; }
        public string? EquipmentCode { get; init; }
        public string? Routine { get; init; }
        public string Origin { get; init; } = "";
        public string Status { get; init; } = "";
        public bool Repair { get; init; }
        public string? Reviewer { get; init; }
        public DateTimeOffset? Decided { get; init; }
        public string? DecisionNote { get; init; }
        public bool ScheduleCancelled { get; init; }
        public bool Archived { get; init; }
        public Guid? EventId { get; init; }
        public bool TimeKnown { get; init; }
        public bool Recorded { get; init; }
        public string? Service { get; init; }
        public string? Temperature { get; init; }
        public DateTimeOffset Performed { get; init; }
        public string Values { get; init; } = "{}";
        public string Technician { get; init; } = "";
        public Guid? EquipmentId { get; init; }
        public string? Snapshot { get; init; }
        public string? Location { get; init; }
        public string? Room { get; init; }
        public string? Kind { get; init; }
        public Guid? WarrantyId { get; init; }
    }

    private IQueryable<ExecutionRow> Executions(bool maintenance = false)
    {
        var events = Events("ordens");
        var now = DateTimeOffset.UtcNow;
        var reviews = Scope(db.WorkApprovals).AsNoTracking().Where(row => row.Stage == "ordens");
        var sheets = Scope(db.ClimateVisitEvidence).AsNoTracking().Where(row => row.Sheet);
        var visits = Scope(db.ClimateVisits).AsNoTracking();
        var customerRequests = Scope(db.ClimateQrRequests).AsNoTracking();
        return from order in Orders()
               join execution in events on order.Id equals execution.OrderId into executions
               from execution in executions.DefaultIfEmpty()
               join record in Scope(db.ClimateRecordedVisits).AsNoTracking() on order.Id equals record.OrderId into records
               from record in records.DefaultIfEmpty()
               join planned in visits on order.Id equals planned.OrderId into plans
               from visit in plans.DefaultIfEmpty()
               join request in reviews on order.Id equals request.OrderId into requests
               from review in requests.DefaultIfEmpty()
               where (record != null || execution != null || maintenance &&
                          (review != null || visit != null && (visit.Cancelled != null || visit.Ends <= now)))
                   && (execution == null || !events.Any(other => other.OrderId == order.Id && other.ResultVersion > execution.ResultVersion))
                   && (review == null || !reviews.Any(other => other.OrderId == order.Id && other.RequestVersion > review.RequestVersion))
                   && (visit == null || visit.Id == visits.Where(other => other.OrderId == order.Id)
                       .OrderBy(other => other.Cancelled != null).ThenByDescending(other => other.Cancelled).ThenByDescending(other => other.Id)
                       .Select(other => other.Id).FirstOrDefault())
               join unit in Scope(db.ClientUnits) on order.ClientUnitId equals unit.Id
               join client in db.Clients on unit.ClientId equals client.Id
               join actor in db.Accounts on (execution == null ? (Guid?)null : execution.ActorId) equals actor.Id into actors
               from actor in actors.DefaultIfEmpty()
               join snapshot in Scope(db.ClimateOrderEquipment) on order.Id equals snapshot.OrderId into snapshots
               from snapshot in snapshots.DefaultIfEmpty()
               join room in Scope(db.ClimateRooms) on (visit == null ? null : visit.RoomId) equals (Guid?)room.Id into rooms
               from room in rooms.DefaultIfEmpty()
               join catalog in Scope(db.Catalog) on (snapshot == null ? (Guid?)null : snapshot.EquipmentId) equals (Guid?)catalog.Id into catalogs
               from catalog in catalogs.DefaultIfEmpty()
               join run in Scope(db.ClimateRoutineRuns) on order.Id equals run.OrderId into runs
               from run in runs.DefaultIfEmpty()
               join link in Scope(db.ClimateOrderProcedures) on order.Id equals link.OrderId into links
               from link in links.DefaultIfEmpty()
               join procedure in Scope(db.ClimateProcedureRevisions) on (link == null ? (Guid?)null : link.RevisionId) equals (Guid?)procedure.Id into procedures
               from procedure in procedures.DefaultIfEmpty()
               join opened in Scope(db.ClimateOrderOpenings) on order.Id equals opened.OrderId into openings
               from opening in openings.DefaultIfEmpty()
               let newestReview = review != null && (execution == null || (review.DecisionVersion ?? review.RequestVersion) >= execution.ResultVersion)
               let kind = record != null ? record.Kind : opening != null ? opening.Category
                   : visit != null && visit.Cancelled == null ? visit.Kind : procedure == null ? null : procedure.Kind
               let currentVisit = visit != null && (maintenance || visit.Cancelled == null)
               let placeKey = opening != null ? opening.PlaceId.ToString()
                   : snapshot != null ? EF.Property<string?>(snapshot, "PlaceKey") : room == null || room.PlaceId == null ? null : room.PlaceId!.Value.ToString()
               join location in Scope(db.ClimatePlaces) on placeKey equals location.Id.ToString() into locations
               from place in locations.DefaultIfEmpty()
               join scheduledTechnician in db.Accounts on (visit == null ? (Guid?)null : visit.TechnicianId) equals (Guid?)scheduledTechnician.Id into technicians
               from scheduledTechnician in technicians.DefaultIfEmpty()
               join warranty in Scope(db.ClimateWarranties) on order.Id equals warranty.OrderId into warranties
               from warranty in warranties.DefaultIfEmpty()
               select new ExecutionRow { OrderId = order.Id, Sequence = order.SequenceNumber, Title = order.Title, ClientId = unit.Id, Client = client.Name,
                   Archived = order.Archived, EventId = execution == null ? null : execution.Id,
                   Performed = record != null ? record.Performed : execution != null ? execution.Created : review != null ? review.Requested : visit!.Starts,
                   Values = execution == null ? "{}" : execution.Values, Service = record == null ? null : record.Service,
                   Temperature = record == null ? null : record.Temperature, TimeKnown = record == null || record.TimeKnown, Recorded = record != null,
                   Technician = record != null ? record.Performer : actor != null ? actor.Name : review != null ? review.Requester
                       : scheduledTechnician != null ? scheduledTechnician.Name : "",
                   EquipmentId = snapshot == null ? null : snapshot.EquipmentId, Snapshot = snapshot == null ? null : snapshot.Snapshot,
                   EquipmentCode = catalog == null ? null : catalog.Code, Routine = run == null ? null : run.Name,
                   Location = opening != null ? opening.Place : currentVisit && visit!.Place != null ? visit.Place : place == null ? null : place.Name,
                   Room = opening != null ? opening.Room : currentVisit ? visit!.Room : null, PlaceKey = placeKey,
                   Kind = kind, WarrantyId = warranty == null ? null : warranty.Id,
                   Origin = record != null ? sheets.Any(file => file.VisitId == record.Id) ? SheetSource : record.External ? ExternalSource : RecordedSource
                       : customerRequests.Any(request => request.OrderId == order.Id) ? ClientSource
                       : execution != null || review != null ? OrderSource : ScheduleSource,
                   Status = newestReview && review!.Approved == null ? AwaitingApproval
                       : newestReview && review!.Approved == false ? Refused
                       : execution != null ? newestReview ? Approved : Confirmed
                       : record != null || review != null ? AwaitingReview : NotPerformed,
                   Repair = kind == "Corretiva" && (record != null || execution != null),
                   Reviewer = newestReview ? review!.Reviewer : null, Decided = newestReview ? review!.Decided : null,
                   DecisionNote = newestReview ? review!.Note : null, ScheduleCancelled = currentVisit && visit!.Cancelled != null };
    }

    private static ClimateEquipmentSnapshot? Asset(ExecutionRow row) =>
        row.Snapshot is null ? null : JsonSerializer.Deserialize<ClimateEquipmentSnapshot>(row.Snapshot);

    private static ClimateExecution Execution(ExecutionRow row, string? conclusion = null)
    {
        var asset = Asset(row);
        var values = WorkService.Parse(row.Values);
        var code = asset is null ? null : $"{asset.Code} · {asset.Model}";
        return new(row.OrderId, RecordCode.Format(row.Sequence, RecordCode.OrderPrefix), row.Title, asset?.Client ?? row.Client,
            asset?.Place ?? row.Location, asset?.Room ?? row.Room, asset?.EquipmentId, code, row.Kind, row.Performed,
            row.Technician, values.GetValueOrDefault("servico") ?? row.Service ?? "", values.GetValueOrDefault("temperatura") ?? row.Temperature,
            conclusion, row.Archived, row.WarrantyId, row.EventId.HasValue, row.TimeKnown, row.Recorded)
        {
            Origin = row.Origin, Status = row.Status, Reviewer = row.Reviewer, Decided = row.Decided,
            DecisionNote = row.DecisionNote, Routine = row.Routine, ScheduleCancelled = row.ScheduleCancelled
        };
    }

    public async Task<IReadOnlyList<ClimateExecution>> ListAsync(string? search, Guid? equipment, DateOnly? from, DateOnly? to, int page, CancellationToken ct)
    {
        Require();
        var term = CompanyService.Text(search, "Busca", 150, false);
        if (from is { Year: < 1001 or > 9997 } || to is { Year: < 1001 or > 9997 } || from > to)
            throw new InvalidData("Confira as datas da execução.");
        var rows = Executions();
        if (equipment.HasValue) rows = rows.Where(row => row.EquipmentId == equipment);
        if (term.Length > 0)
        {
            var number = RecordCode.Parse(term, RecordCode.OrderPrefix);
            rows = rows.Where(row => row.Sequence == number || row.Title.Contains(term) || row.Client.Contains(term)
                || row.Location != null && row.Location.Contains(term));
        }
        if (from.HasValue)
        {
            var start = ClimateAgenda.At(from.Value, TimeOnly.MinValue);
            rows = rows.Where(row => row.Performed >= start);
        }
        if (to.HasValue)
        {
            var end = ClimateAgenda.At(to.Value.AddDays(1), TimeOnly.MinValue);
            rows = rows.Where(row => row.Performed < end);
        }
        var selection = await rows.OrderByDescending(row => row.Performed).ThenByDescending(row => row.Sequence)
            .Skip((Math.Clamp(page, 1, 10000) - 1) * PageSize).Take(PageSize + 1).ToListAsync(ct);
        return selection.Select(row => Execution(row)).ToArray();
    }

    private Task<ExecutionRow?> FindExecutionAsync(Guid id, CancellationToken ct) =>
        Executions().SingleOrDefaultAsync(row => row.OrderId == id, ct);

    public async Task<ClimateExecution> DetailAsync(Guid id, CancellationToken ct, bool maintenance = false)
    {
        Require();
        var row = await Executions(maintenance).SingleOrDefaultAsync(item => item.OrderId == id, ct) ?? throw new MissingRecord();
        var report = await Events("historico").Where(item => item.OrderId == id).OrderByDescending(item => item.ResultVersion)
            .Select(item => item.Values).FirstOrDefaultAsync(ct);
        return Execution(row, report is null ? null : WorkService.Parse(report).GetValueOrDefault("conclusao"));
    }

    private sealed record WarrantyRow
    {
        public ClimateWarranty Record { get; init; } = null!;
        public ushort Sequence { get; init; }
        public string Client { get; init; } = "";
        public bool OrderArchived { get; init; }
    }

    private IQueryable<WarrantyRow> Warranties() =>
        from record in Scope(db.ClimateWarranties).AsNoTracking()
        join order in Orders() on record.OrderId equals order.Id
        join unit in Scope(db.ClientUnits) on order.ClientUnitId equals unit.Id
        join client in db.Clients on unit.ClientId equals client.Id
        select new WarrantyRow { Record = new ClimateWarranty { Id = record.Id, OrderId = record.OrderId, SequenceNumber = record.SequenceNumber,
            Service = record.Service, Conditions = record.Conditions, StartsOn = record.StartsOn, EndsOn = record.EndsOn,
            Version = record.Version, Issued = record.Issued, Issuer = record.Issuer, Archived = record.Archived, ArchiveReason = record.ArchiveReason,
            Automatic = record.Automatic },
            Sequence = order.SequenceNumber, Client = client.Name, OrderArchived = order.Archived };

    private static ClimateWarrantyView View(WarrantyRow source, DateOnly today)
    {
        var row = source.Record;
        var state = row.Archived.HasValue ? "Arquivada" : !row.Issued.HasValue ? "Rascunho"
            : row.EndsOn < today ? "Vencida" : row.StartsOn > today ? "A iniciar" : "Vigente";
        return new(row.Id, RecordCode.Format(row.SequenceNumber, Prefix), row.OrderId, RecordCode.Format(source.Sequence, RecordCode.OrderPrefix),
            source.Client, row.Service, row.StartsOn, row.EndsOn, row.Conditions, row.Version, row.Issued, row.Issuer,
            row.Archived, row.ArchiveReason, source.OrderArchived, state, row.Automatic);
    }

    public async Task<IReadOnlyList<ClimateWarrantyView>> WarrantiesAsync(string? search, string? state, int page, CancellationToken ct)
    {
        Require();
        var term = CompanyService.Text(search, "Busca", 150, false);
        var today = Today;
        var rows = Warranties();
        rows = state switch
        {
            null or "" => rows.Where(row => row.Record.Archived == null),
            "Arquivada" => rows.Where(row => row.Record.Archived != null),
            "Rascunho" => rows.Where(row => row.Record.Archived == null && row.Record.Issued == null),
            "Vigente" => rows.Where(row => row.Record.Archived == null && row.Record.Issued != null && row.Record.StartsOn <= today && row.Record.EndsOn >= today),
            "A iniciar" => rows.Where(row => row.Record.Archived == null && row.Record.Issued != null && row.Record.StartsOn > today),
            "Vencida" => rows.Where(row => row.Record.Archived == null && row.Record.Issued != null && row.Record.EndsOn < today),
            _ => throw new InvalidData("Selecione uma situação válida.")
        };
        if (term.Length > 0)
        {
            var number = RecordCode.Parse(term, Prefix);
            var order = RecordCode.Parse(term, RecordCode.OrderPrefix);
            rows = rows.Where(row => row.Record.SequenceNumber == number || row.Sequence == order || row.Record.Service.Contains(term) || row.Client.Contains(term));
        }
        var selection = await rows.OrderByDescending(row => row.Record.SequenceNumber)
            .Skip((Math.Clamp(page, 1, 10000) - 1) * PageSize).Take(PageSize + 1).ToListAsync(ct);
        return selection.Select(row => View(row, today)).ToArray();
    }

    public async Task<ClimateWarrantyView> WarrantyAsync(Guid id, CancellationToken ct)
    {
        Require();
        var row = await Warranties().SingleOrDefaultAsync(row => row.Record.Id == id, ct) ?? throw new MissingRecord();
        return View(row, Today);
    }

    public async Task<Guid> SaveAsync(Guid? id, ClimateWarrantyInput input, CancellationToken ct)
    {
        await LockAsync(ct);
        var order = await FindExecutionAsync(input.Order, ct) ?? throw new MissingRecord();
        if (order.EventId is not Guid source) throw new InvalidData("Confirme a etapa de execução na ordem antes de cadastrar a garantia.");
        var service = CompanyService.Text(input.Service, "Tipo de serviço", 150);
        var conditions = CompanyService.Text(input.Conditions, "Condições da garantia", 2000);
        if (input.StartsOn < ClimateAgenda.LocalDay(order.Performed) || input.StartsOn.Year > 9988 || input.Days is < 1 or > 3650)
            throw new InvalidData("Informe um início a partir da execução e um prazo de 1 a 3650 dias.");
        var end = input.StartsOn.AddDays(input.Days - 1);
        var key = id ?? input.Operation;
        if (key == Guid.Empty) throw new InvalidData("Identifique a operação de cadastro.");
        var row = await Scope(db.ClimateWarranties).SingleOrDefaultAsync(item => item.Id == key, ct);
        if (row is not null && row.OrderId != input.Order) throw new MissingRecord();
        if (id is null && row is not null)
        {
            if (row.Service == service && row.Conditions == conditions && row.StartsOn == input.StartsOn && row.EndsOn == end) return key;
            throw new ConcurrentEdit();
        }
        if (id.HasValue && row is null) throw new MissingRecord();
        if (order.Archived) throw new InvalidData("Restaure a ordem de origem antes de alterar a garantia.");
        if (row is null)
        {
            if (order.WarrantyId.HasValue) throw new ConcurrentEdit("A execução já possui um termo de garantia.");
            row = new ClimateWarranty { Id = key, CompanyId = access.CompanyId, BranchId = access.BranchId, OrderId = input.Order, EventId = source };
            db.ClimateWarranties.Add(row);
        }
        else
        {
            if (row.Version != input.Version || row.Issued.HasValue || row.Archived.HasValue) throw new ConcurrentEdit();
            row.Version++;
        }
        row.Service = service;
        row.Conditions = conditions;
        row.StartsOn = input.StartsOn;
        row.EndsOn = end;
        audit.Log(key, id.HasValue ? "clima.garantia_editar" : "clima.garantia_criar");
        await db.SaveChangesAsync(ct);
        return key;
    }

    public async Task IssueAsync(Guid id, int version, CancellationToken ct)
    {
        await LockAsync(ct);
        var row = await FindAsync(id, ct);
        var source = await FindExecutionAsync(row.OrderId, ct) ?? throw new MissingRecord();
        if (row.Archived.HasValue || source.Archived) throw new InvalidData("Restaure os registros antes de emitir o termo.");
        if (row.Issued.HasValue) return;
        if (row.Version != version) throw new ConcurrentEdit();
        row.Issued = DateTimeOffset.UtcNow;
        row.Issuer = access.User.Name;
        row.Pdf = await RenderAsync(row, Execution(source), false, ct);
        row.Version++;
        audit.Log(id, "clima.garantia_emitir");
        await db.SaveChangesAsync(ct);
    }

    public async Task ArchiveAsync(Guid id, int version, bool archive, string? reason, CancellationToken ct)
    {
        await LockAsync(ct);
        var row = await FindAsync(id, ct);
        if (row.Version != version) throw new ConcurrentEdit();
        if (archive == row.Archived.HasValue) return;
        row.Archived = archive ? DateTimeOffset.UtcNow : null;
        if (archive)
        {
            row.ArchiveReason = CompanyService.Text(reason, "Motivo do arquivamento", 350);
            await ClimatePortal.RevokeWarrantyLinksAsync(db, access, audit, row.OrderId, ct);
        }
        row.Version++;
        audit.Log(id, archive ? "clima.garantia_arquivar" : "clima.garantia_restaurar", detail: row.ArchiveReason);
        await db.SaveChangesAsync(ct);
    }

    public async Task<(byte[] Content, string Name)> PdfAsync(Guid id, CancellationToken ct)
    {
        var view = await WarrantyAsync(id, ct);
        var row = await FindAsync(id, ct);
        var content = row.Pdf;
        if (content is null) content = await RenderAsync(row, await DetailAsync(view.OrderId, ct), true, ct);
        audit.Log(id, content == row.Pdf ? "clima.garantia_exportar" : "clima.garantia_prever");
        await db.SaveChangesAsync(ct);
        return (content, $"{view.Number}.pdf");
    }

    private async Task<ClimateWarranty> FindAsync(Guid id, CancellationToken ct) =>
        await Scope(db.ClimateWarranties).SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();

    private async Task LockAsync(CancellationToken ct)
    {
        Require(true);
        if (!await DbScope.LockActiveBranchAsync(db, access.CompanyId, access.BranchId, ct)) throw new MissingRecord();
    }

    private async Task<byte[]> RenderAsync(ClimateWarranty row, ClimateExecution execution, bool preview, CancellationToken ct)
    {
        var lines = new List<string> { $"{access.Unit.Company} · {access.Unit.Branch}",
            $"{RecordCode.Format(row.SequenceNumber, Prefix)} · Ordem {execution.Number}", $"Cliente: {execution.Client}",
            $"Execução: {ClimateAgenda.LocalDay(execution.Performed):dd/MM/yyyy}",
            $"Serviço: {row.Service}", $"Vigência: {row.StartsOn:dd/MM/yyyy} a {row.EndsOn:dd/MM/yyyy}", "", "Condições", row.Conditions };
        if (execution.Equipment is not null) lines.Insert(3, $"Equipamento: {execution.Equipment}");
        if (row.Issued.HasValue) lines.Add($"Emissão em {ClimateAgenda.LocalDay(row.Issued.Value):dd/MM/yyyy} por {row.Issuer}");
        if (row.Automatic) lines.Add("Emitido automaticamente no fechamento da ordem.");
        var identity = await ClimateCompanyIdentity.ForDocumentAsync(db, row.CompanyId, ct);
        return PdfReport.Create(preview ? "Prévia do termo de garantia" : "Termo de garantia", lines, brand: identity.Brand);
    }
}
