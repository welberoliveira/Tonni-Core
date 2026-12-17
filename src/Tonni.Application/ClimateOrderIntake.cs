using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record ClimateOrderFields(string? Category, string? Priority, string? Problem, string? Notes,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? CustomerNotes = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ClimateOpeningItemInput[]? Items = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ClimateOrderAddressInput? ServiceAddress = null);
public sealed record ClimateOrderLocation(Guid PlaceId, string Place, Guid? RoomId, string? Room);
public sealed record ClimateOrderDescription(ClimateOrderLocation Location, string Category, string Priority, string Problem, string Notes,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? CustomerNotes = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<ClimateOpeningItem>? Items = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ClimateOrderAddress? ServiceAddress = null);
public sealed record ClimateOrderIntakeInput(Guid Operation, string Title, Guid Client, Guid? Assigned, DateOnly? Due,
    Guid Place, Guid? Room, Guid? Equipment, Guid? Procedure, ClimateOrderFields Fields, DateTime? ScheduledStart = null,
    int? ScheduledMinutes = null, DateOnly? PerformedOn = null, TimeOnly? PerformedAt = null, string? Service = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? DraftVersion = null);
public sealed record ClimateOrderPlace(Guid Id, Guid Client, string Name);
public sealed record ClimateOrderRoom(Guid Id, Guid Place, string Name);
public sealed record ClimateOrderOptions(IReadOnlyList<ClimateOrderPlace> Places, IReadOnlyList<ClimateOrderRoom> Rooms,
    IReadOnlyList<RecordedVisitOption> Equipment);

public sealed class ClimateOrderIntake(TonniDb db, Access access, Product product, WorkService work, ClimateAgenda agenda,
    ClimateVisitRegistration visits, ClimateOrderDrafts? drafts = null)
{
    public static IReadOnlyList<string> Categories { get; } = ["Corretiva", "Preventiva", "Instalação", "Vistoria"];
    public static IReadOnlyList<string> Priorities { get; } = ["Baixa", "Normal", "Alta", "Emergência"];

    public async Task<ClimateOrderOptions> OptionsAsync(CancellationToken ct)
    {
        Require(ClimatePermissions.OrdersRead);
        var places = Local(db.ClimatePlaces).AsNoTracking();
        var activePlaces = from place in places join client in Local(db.ClientUnits) on place.ClientUnitId equals client.Id
                           where place.Active && client.Active select place;
        var locations = await activePlaces.OrderBy(row => row.Name).ThenBy(row => row.Id)
            .Select(row => new ClimateOrderPlace(row.Id, row.ClientUnitId, row.Name)).ToListAsync(ct);
        var rooms = await (from room in Local(db.ClimateRooms).AsNoTracking()
                           join place in activePlaces on room.PlaceId equals place.Id
                           where room.Active orderby room.Name, room.Id
                           select new ClimateOrderRoom(room.Id, place.Id, room.Name)).ToListAsync(ct);
        return new(locations, rooms, await visits.OptionsAsync(ct));
    }

    public Task<ClimateOpeningItemChoice[]> ItemChoicesAsync(CancellationToken ct)
    {
        if (!ClimatePermissions.CanOrder(access.Unit, ClimatePermissions.OrdersCreate))
            Require(ClimatePermissions.OrdersEdit);
        return ClimateOpeningItems.ChoicesAsync(db, access.Unit, ct);
    }

    public Task<ClimateOrderAddressOptions> AddressOptionsAsync(Guid client, Guid? site, CancellationToken ct)
    {
        Require(ClimatePermissions.CanOrder(access.Unit, ClimatePermissions.OrdersCreate)
            ? ClimatePermissions.OrdersCreate : ClimatePermissions.OrdersEdit);
        return ClimateOrderAddresses.OptionsAsync(db, access.Unit, client, site, ct);
    }

    public async Task<Guid> CreateAsync(ClimateOrderIntakeInput input, CancellationToken ct)
    {
        Require(ClimatePermissions.OrdersCreate);
        if (input.Operation == Guid.Empty || input.Fields is null)
            throw new InvalidData("Confira os dados e a identificação do envio.");
        var performed = input.PerformedOn is not null;
        if (performed || input.ScheduledStart.HasValue) Require(ClimatePermissions.OrdersEdit);
        if (performed && (input.Due is not null || input.ScheduledStart is not null || input.ScheduledMinutes is not null)
            || !performed && (input.PerformedAt is not null || !string.IsNullOrWhiteSpace(input.Service))
            || input.ScheduledStart is null && input.ScheduledMinutes is not null)
            throw new InvalidData("Confira se a ordem é para executar, agendar ou registrar um serviço já realizado.");
        if (input.ScheduledStart is not null)
        {
            if (!access.Unit.Administrator || input.Assigned is null)
                throw new InvalidData("Para agendar na abertura, um administrador deve indicar o técnico da visita.");
            agenda.Require(true);
        }
        if (performed && input.Procedure.HasValue)
            throw new InvalidData("O procedimento de execução deve ser vinculado a uma ordem para executar.");
        var day = input.ScheduledStart is DateTime scheduled ? DateOnly.FromDateTime(scheduled) : (DateOnly?)null;
        var due = input.PerformedOn ?? input.Due ?? day ?? ClimateAgenda.LocalDay(DateTimeOffset.UtcNow);
        if (due.Year is < 2000 or > 2100 || day > due)
            throw new InvalidData("Confira o prazo e agende a visita até a data de atendimento.");
        var entry = new ClimateOrderOpening
        {
            CompanyId = access.CompanyId, BranchId = access.BranchId, OperationId = input.Operation, OpenedBy = access.User.Id,
            Submission = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(input)))
        };
        SetFields(entry, input.Fields);

        await using var owned = db.Database.CurrentTransaction is null
            ? await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.ReadCommitted, ct) : null;
        var transaction = db.Database.CurrentTransaction!;
        if (!await DbScope.LockActiveBranchAsync(db, access.CompanyId, access.BranchId, ct)) throw new MissingRecord();
        var previous = await Local(db.ClimateOrderOpenings).AsNoTracking().SingleOrDefaultAsync(row => row.OperationId == input.Operation, ct);
        if (previous is not null)
        {
            if (previous.OpenedBy != access.User.Id || previous.Submission != entry.Submission)
                throw new ConcurrentEdit("Este envio já foi utilizado para abrir uma ordem.");
            if (!await work.Visible().AnyAsync(row => row.Id == previous.OrderId, ct)) throw new MissingRecord();
            return previous.OrderId;
        }

        var draft = await (drafts ?? new ClimateOrderDrafts(db, access, new(db, access)))
            .ForConversionAsync(input.Operation, input.DraftVersion, ct);

        if (input.ScheduledStart is DateTime start && (start.Kind != DateTimeKind.Unspecified ||
            ClimateAgenda.At(DateOnly.FromDateTime(start), TimeOnly.FromDateTime(start)) < DateTimeOffset.UtcNow))
            throw new InvalidData("Informe uma data e hora futuras no horário da filial.");

        const string savepoint = "clima_abrir_ordem";
        if (owned is null) await transaction.CreateSavepointAsync(savepoint, ct);
        try
        {
            var place = await Local(db.ClimatePlaces).AsNoTracking().SingleOrDefaultAsync(row =>
                row.Id == input.Place && row.ClientUnitId == input.Client && row.Active, ct)
                ?? throw new InvalidData("Selecione um local ativo do cliente nesta filial.");
            var room = input.Room is Guid roomId
                ? await GetRoomAsync(roomId, place.Id, ct) : null;
            var equipment = input.Equipment is Guid equipmentId
                ? await ClimateAssets.FindSnapshotAsync(db, access.CompanyId, access.BranchId, equipmentId, ct) : null;
            if (equipment is not null && (equipment.ClientUnitId != input.Client || equipment.PlaceId != place.Id ||
                (room is not null && equipment.RoomId != room.Id)))
                throw new InvalidData("Selecione um equipamento compatível com o cliente, o local e o ambiente.");
            entry.CommercialDetails = await ClimateOpeningItems.PrepareAsync(db, access.Unit, entry, input.Client, input.Equipment, input.Fields, ct);
            entry.ServiceAddress = await ClimateOrderAddresses.PrepareAsync(db, access.Unit, input.Client, place, input.Fields.ServiceAddress, null, ct);
            entry.PlaceId = place.Id;
            entry.Place = place.Name;
            entry.RoomId = equipment?.RoomId ?? room?.Id;
            entry.Room = equipment?.Room ?? room?.Name;
            var order = new NewWork(input.Title, input.Client, input.Assigned, due, input.Equipment,
                ClimateProcedureId: input.Procedure, ClimatePriority: entry.Priority);
            entry.OrderId = performed ? await visits.SaveIntakeAsync(order, new(input.Operation, input.Client,
                input.Equipment ?? Guid.Empty, due, input.PerformedAt, entry.Category, input.Assigned, null, input.Service ?? "",
                null, null, null, null), ct) : await work.CreateAsync(order, ct);
            db.ClimateOrderOpenings.Add(entry);
            if (draft is not null)
            {
                db.ClimateOrderDrafts.Remove(draft);
                new AccessService(db, access).Log(entry.OrderId, "clima.ordem_rascunho_converter");
            }
            await db.SaveChangesAsync(ct);
            if (input.ScheduledStart is DateTime opening && day.HasValue)
                await agenda.SaveAsync(null, new(input.Operation, entry.OrderId, input.Client, input.Equipment, entry.RoomId,
                    input.Assigned!.Value, entry.Category, day.Value, TimeOnly.FromDateTime(opening), input.ScheduledMinutes ?? 60, null), ct);
            if (performed) await work.FinishRecordedClimateVisitAsync(entry.OrderId, ct);
            if (owned is not null) await owned.CommitAsync(ct);
            else await transaction.ReleaseSavepointAsync(savepoint, ct);
            return entry.OrderId;
        }
        catch
        {
            if (owned is null) await transaction.RollbackToSavepointAsync(savepoint, CancellationToken.None);
            db.ChangeTracker.Clear();
            throw;
        }
    }

    private IQueryable<T> Local<T>(IQueryable<T> rows) where T : class, IBranchRecord =>
        rows.Where(row => row.CompanyId == access.CompanyId && row.BranchId == access.BranchId);

    private async Task<ClimateRoom> GetRoomAsync(Guid room, Guid place, CancellationToken ct) =>
        await Local(db.ClimateRooms).AsNoTracking().SingleOrDefaultAsync(row => row.Id == room && row.PlaceId == place && row.Active, ct)
        ?? throw new InvalidData("Selecione um ambiente ativo no local da ordem.");

    private void Require(string permission)
    {
        if (product.Slug != "climatizacao") throw new MissingRecord();
        ClimatePermissions.RequireOrder(access.Unit, permission);
    }

    internal static IQueryable<ClimateOrderOpening> For(TonniDb db, WorkOrder order) =>
        db.ClimateOrderOpenings.Where(row => row.CompanyId == order.CompanyId && row.BranchId == order.BranchId && row.OrderId == order.Id);

    internal static async Task<ClimateOrderDescription?> DescribeAsync(TonniDb db, WorkOrder order, CancellationToken ct, bool prices = false)
    {
        var row = await For(db, order).AsNoTracking().SingleOrDefaultAsync(ct);
        if (row is null) return null;
        var details = ClimateOpeningItems.Read(row.CommercialDetails);
        return new(new(row.PlaceId, row.Place, row.RoomId, row.Room), row.Category, row.Priority, row.Problem, row.Notes,
            details.CustomerNotes, details.Items.Length == 0 ? null :
                prices ? details.Items : details.Items.Select(item => item with { UnitPrice = null }).ToArray(),
            ClimateOrderAddresses.Read(row.ServiceAddress));
    }

    internal static void SetFields(ClimateOrderOpening opening, ClimateOrderFields fields)
    {
        if (!Categories.Contains(fields.Category) || !Priorities.Contains(fields.Priority))
            throw new InvalidData("Selecione a categoria e a prioridade da ordem.");
        var problem = CompanyService.Text(fields.Problem, "Descrição do problema", 1500);
        var notes = CompanyService.Text(fields.Notes, "Observações da ordem", 1500, false);
        opening.Category = fields.Category!;
        opening.Priority = fields.Priority!;
        opening.Problem = problem;
        opening.Notes = notes;
    }
}
