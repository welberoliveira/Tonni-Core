using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record ClimateVisitInput(Guid Operation, Guid? OrderId, Guid ClientId, Guid? EquipmentId, Guid? RoomId,
    Guid TechnicianId, string Kind, DateOnly Day, TimeOnly Time, int Minutes, string? Note, int Version = 0);

public sealed record ClimateVisitRow
{
    public required ClimateVisit Visit { get; init; }
    public Guid ClientId { get; init; }
    public string Client { get; init; } = "";
    public string Technician { get; init; } = "";
    public string OrderTitle { get; init; } = "";
    public ushort OrderNumber { get; init; }
    public Guid? EquipmentId { get; init; }
    public string? EquipmentCode { get; init; }
    public bool Executed { get; init; }
    public bool CanOpenOrder { get; init; }
    public string Status => Visit.Cancelled.HasValue ? "Cancelada" : Executed ? "Realizada" : "Agendada";
}

public sealed record ClimateVisitSummary(Guid Id, DateTimeOffset Starts, DateTimeOffset Ends, string Kind, string? Place, string? Room, bool Grouped = false, bool HasTime = true)
{
    public DateOnly Day => ClimateAgenda.LocalDay(Starts);
    public string Window => HasTime ? $"{ClimateAgenda.LocalTime(Starts):HH:mm}–{ClimateAgenda.LocalTime(Ends):HH:mm}" : "Horário a combinar";
    public string Route => Grouped ? ClimateServiceVisits.Path : "/agenda";
}

public sealed record ClimateRoomOption
{
    public Guid Id { get; init; }
    public Guid ClientId { get; init; }
    public Guid PlaceId { get; init; }
    public string Label { get; init; } = "";
}

public sealed class ClimateAgenda(TonniDb db, Access access, AccessService audit, WorkService work, ClimatePlans plans)
{
    private static readonly TimeZoneInfo SaoPaulo = TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo");
    public static IReadOnlyList<string> Kinds { get; } = ["Preventiva", "Corretiva", "Visita de inspeção", "Instalação", "Vistoria"];
    public static IReadOnlyList<string> States { get; } = ["Agendada", "Realizada", "Cancelada"];
    public static DateOnly LocalDay(DateTimeOffset instant) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(instant, SaoPaulo).DateTime);
    public static TimeOnly LocalTime(DateTimeOffset instant) => TimeOnly.FromDateTime(TimeZoneInfo.ConvertTime(instant, SaoPaulo).DateTime);
    public static DateTimeOffset StartOfLocalDay(DateOnly day)
    {
        var midnight = day.ToDateTime(TimeOnly.MinValue);
        return At(day, SaoPaulo.IsInvalidTime(midnight) ? new TimeOnly(1, 0) : TimeOnly.MinValue);
    }

    public static DateTimeOffset At(DateOnly day, TimeOnly time)
    {
        var value = day.ToDateTime(time);
        if (SaoPaulo.IsInvalidTime(value)) throw new InvalidData("O horário informado não existe na data local selecionada.");
        return new DateTimeOffset(value, SaoPaulo.GetUtcOffset(value)).ToUniversalTime();
    }

    public void Require(bool manager = false)
    {
        plans.Require(manager);
        ClimatePermissions.RequireAgenda(access.Unit);
        if (manager && !Manage) throw new AccessDenied();
    }

    public bool Manage => ClimatePermissions.CanPlanAgenda(access.Unit);
    public bool MayEdit => Manage && ClimatePermissions.CanOrder(access.Unit, ClimatePermissions.OrdersEdit);
    public bool MayFilterTechnicians => access.Unit.Administrator;
    private Guid Company => access.CompanyId;
    private Guid Branch => access.BranchId;
    private IQueryable<T> Scope<T>(IQueryable<T> rows) where T : class, IBranchRecord =>
        rows.Where(row => row.CompanyId == Company && row.BranchId == Branch);

    private IQueryable<ClimateVisitRow> Rows()
    {
        var manager = access.Unit.Administrator;
        var mayReadOrder = ClimatePermissions.CanOrder(access.Unit, ClimatePermissions.OrdersRead);
        var user = access.User.Id;
        var events = Scope(db.WorkEvents).Where(row => row.Stage == "ordens" && !row.Held);
        return from visit in Scope(db.ClimateVisits).AsNoTracking()
               join order in Scope(db.Orders) on visit.OrderId equals order.Id
               join unit in Scope(db.ClientUnits) on order.ClientUnitId equals unit.Id
               join client in db.Clients on unit.ClientId equals client.Id
               join technician in db.Accounts on visit.TechnicianId equals technician.Id
               join asset in Scope(db.ClimateOrderEquipment) on order.Id equals asset.OrderId into equipment
               from asset in equipment.DefaultIfEmpty()
               join catalog in Scope(db.Catalog) on (Guid?)asset.EquipmentId equals catalog.Id into equipmentCatalog
               from catalog in equipmentCatalog.DefaultIfEmpty()
               where manager || visit.TechnicianId == user
               select new ClimateVisitRow { Visit = visit, ClientId = unit.Id, Client = client.Name, Technician = technician.Name,
                   OrderTitle = order.Title, OrderNumber = order.SequenceNumber, EquipmentId = asset == null ? null : asset.EquipmentId,
                   EquipmentCode = catalog == null ? null : catalog.Code, Executed = order.Closed != null || events.Any(row => row.OrderId == order.Id),
                   CanOpenOrder = mayReadOrder && (manager || order.AssignedId == user) };
    }

    public async Task<ClimateVisitRow> GetAsync(Guid id, CancellationToken ct)
    {
        Require();
        return await Rows().SingleOrDefaultAsync(row => row.Visit.Id == id, ct) ?? throw new MissingRecord();
    }

    public async Task<IReadOnlyList<ClimateVisitRow>> ListAsync(DateOnly from, DateOnly to, Guid? technician, string? state, string? search, int page, CancellationToken ct)
        => await Filtered(from, to, technician, state, search).Skip((Math.Clamp(page, 1, 10000) - 1) * 30).Take(30).ToListAsync(ct);

    public async Task<IReadOnlyList<ClimateVisitRow>> WeekAsync(DateOnly from, DateOnly to, Guid? technician, string? state, string? search, CancellationToken ct)
        => await Filtered(from, to, technician, state, search).Take(501).ToListAsync(ct);

    private IOrderedQueryable<ClimateVisitRow> Filtered(DateOnly from, DateOnly to, Guid? technician, string? state, string? search)
    {
        Require();
        if (from.Year < 2000 || to.Year > 2100 || from > to || to.DayNumber - from.DayNumber > 92)
            throw new InvalidData("Selecione um período de até 93 dias.");
        var first = At(from, TimeOnly.MinValue);
        var last = At(to.AddDays(1), TimeOnly.MinValue);
        var rows = Rows().Where(row => row.Visit.Starts < last && row.Visit.Ends > first);
        if (technician.HasValue) rows = rows.Where(row => row.Visit.TechnicianId == technician);
        var term = CompanyService.Text(search, "Busca", 150, false);
        if (term.Length > 0)
            rows = rows.Where(row => row.Client.Contains(term) || row.Visit.Place!.Contains(term) || row.Visit.Room!.Contains(term)
                || row.EquipmentCode!.Contains(term) || row.OrderTitle.Contains(term));
        rows = state switch
        {
            null or "" => rows,
            "Agendada" => rows.Where(row => row.Visit.Cancelled == null && !row.Executed),
            "Realizada" => rows.Where(row => row.Visit.Cancelled == null && row.Executed),
            "Cancelada" => rows.Where(row => row.Visit.Cancelled != null),
            _ => throw new InvalidData("Selecione uma situação válida.")
        };
        return rows.OrderBy(row => row.Visit.Starts).ThenBy(row => row.Visit.Id);
    }

    public async Task<IReadOnlyList<ClimateChoice>> ClientsAsync(CancellationToken ct)
    {
        Require(true);
        return await (from unit in Scope(db.ClientUnits).AsNoTracking() join client in db.Clients on unit.ClientId equals client.Id
                      where unit.Active orderby client.Name select new ClimateChoice(unit.Id, client.Name)).ToListAsync(ct);
    }

    public async Task<IReadOnlyList<ClimateRoomOption>> RoomsAsync(CancellationToken ct)
    {
        Require(true);
        return await (from room in Scope(db.ClimateRooms).AsNoTracking() join place in Scope(db.ClimatePlaces) on room.PlaceId equals place.Id
                      join unit in Scope(db.ClientUnits) on place.ClientUnitId equals unit.Id join client in db.Clients on unit.ClientId equals client.Id
                      where room.Active && place.Active && unit.Active orderby client.Name, place.Name, room.Name
                      select new ClimateRoomOption { Id = room.Id, ClientId = unit.Id, PlaceId = place.Id, Label = client.Name + " · " + place.Name + " · " + room.Name }).ToListAsync(ct);
    }

    public async Task<bool> CanBookAsync(WorkOrder order, CancellationToken ct) => MayEdit
        && !await Scope(db.ClimateRecordedVisits).AnyAsync(row => row.OrderId == order.Id, ct)
        && !await ClimateServiceVisits.IsLinkedAsync(db, order, false, ct)
        && await work.MayScheduleStageAsync(order, "ordens", ct);

    public static async Task<ClimateVisitSummary?> ForOrderAsync(TonniDb db, WorkOrder order, CancellationToken ct) =>
        await db.ClimateVisits.AsNoTracking()
        .Where(row => row.CompanyId == order.CompanyId && row.BranchId == order.BranchId && row.OrderId == order.Id && row.Cancelled == null)
        .Select(row => new ClimateVisitSummary(row.Id, row.Starts, row.Ends, row.Kind, row.Place, row.Room, false, true)).SingleOrDefaultAsync(ct)
        ?? await ClimateServiceVisits.ForOrderAsync(db, order, ct);

    public async Task<Guid> SaveAsync(Guid? id, ClimateVisitInput input, CancellationToken ct)
    {
        await LockAsync(ct);
        var key = id ?? input.Operation;
        if (key == Guid.Empty) throw new InvalidData("Identifique o envio do formulário.");
        if (!Kinds.Contains(input.Kind) || input.Day.Year is < 2000 or > 2100 || input.Minutes is < 15 or > 480 || input.Time.Ticks % TimeSpan.TicksPerMinute != 0
            || input.Time.Ticks + TimeSpan.FromMinutes(input.Minutes).Ticks >= TimeSpan.TicksPerDay)
            throw new InvalidData("Informe data, horário e duração de 15 a 480 minutos no mesmo dia, além do tipo da visita.");
        var begins = At(input.Day, input.Time);
        var ends = begins.AddMinutes(input.Minutes);
        var note = CompanyService.Text(input.Note, "Observações", 1000, false);
        var row = await Scope(db.ClimateVisits).SingleOrDefaultAsync(row => row.Id == key, ct);
        if (id.HasValue && row is null) throw new MissingRecord();
        if (id is null && row is not null)
        {
            var linked = await Scope(db.Orders).AsNoTracking().SingleOrDefaultAsync(order => order.Id == row.OrderId, ct) ?? throw new MissingRecord();
            var equipment = await ClimateAssets.OrderEquipmentAsync(db, Company, Branch, linked.Id, ct);
            if (row.Cancelled is null && row.Starts == begins && row.Ends == ends && row.TechnicianId == input.TechnicianId && row.Kind == input.Kind
                && row.Note == note && (input.OrderId == null || input.OrderId == row.OrderId) && input.ClientId == linked.ClientUnitId
                && (input.EquipmentId == null || input.EquipmentId == equipment?.EquipmentId) && (input.RoomId == null || input.RoomId == row.RoomId)) return key;
            throw new ConcurrentEdit("Este identificador de agendamento já foi utilizado.");
        }
        if (row is not null && (row.Version != input.Version || row.Cancelled.HasValue)) throw new ConcurrentEdit();
        if (row is not null && input.OrderId is Guid other && other != row.OrderId)
            throw new InvalidData("A ordem faz parte do agendamento original.");
        if (input.TechnicianId == Guid.Empty) throw new InvalidData("Selecione o profissional responsável.");
        await work.ValidateAssignmentAsync(input.TechnicianId, ct);
        if (await Scope(db.ClimateVisits).AnyAsync(other => other.Id != key && other.Cancelled == null && other.TechnicianId == input.TechnicianId
            && other.Starts < ends && other.Ends > begins, ct)) throw new ConcurrentEdit("O profissional já tem uma visita nesse horário.");

        await ClimateServiceVisits.CheckTimeAsync(db, Company, Branch, input.TechnicianId, begins, ends, null, ct);

        var orderId = row?.OrderId ?? input.OrderId;
        var order = orderId is Guid existing ? await Scope(db.Orders).AsNoTracking().SingleOrDefaultAsync(row => row.Id == existing, ct) ?? throw new MissingRecord() : null;
        if (order is not null && order.ClientUnitId != input.ClientId) throw new InvalidData("O cliente deve ser o mesmo da ordem vinculada.");
        if (order is not null && !await CanBookAsync(order, ct)) throw new InvalidData("A ordem já iniciou a execução ou está indisponível para agendamento.");
        if (order is not null && await Scope(db.ClimateVisits).AnyAsync(item => item.OrderId == order.Id && item.Id != key && item.Cancelled == null, ct))
            throw new ConcurrentEdit("A ordem já tem uma visita ativa. Edite ou cancele o agendamento existente.");
        var opening = order is null ? null : await ClimateOrderIntake.DescribeAsync(db, order, ct);
        if (opening is not null && (input.Kind != opening.Category || input.Day > WorkService.DueDay(order!.Due)
            || input.RoomId is Guid plannedRoom && plannedRoom != opening.Location.RoomId))
            throw new InvalidData("Agende a categoria, o local e o ambiente definidos na ordem, até o prazo de atendimento.");
        var asset = order is null
            ? (input.EquipmentId is Guid idAsset ? await ClimateAssets.FindSnapshotAsync(db, Company, Branch, idAsset, ct) : null)
            : await ClimateAssets.OrderEquipmentAsync(db, Company, Branch, order.Id, ct);
        if (asset is not null && (asset.ClientUnitId != input.ClientId || input.RoomId.HasValue && input.RoomId != asset.RoomId)
            || input.EquipmentId.HasValue && input.EquipmentId != asset?.EquipmentId)
            throw new InvalidData("Selecione um ambiente e um equipamento compatíveis com o cliente e a ordem.");

        var quotePlace = order is null || opening is not null ? null : await ClimateCommercial.QuoteLocationForOrderAsync(db, order, ct);
        var location = asset is null && input.RoomId is Guid roomId ? await RoomAsync(roomId, input.ClientId, ct) : null;
        if (quotePlace is not null && location is not null && location.PlaceId != quotePlace.PlaceId)
            throw new InvalidData("Selecione um ambiente do local aprovado no orçamento.");
        var orderKey = order?.Id ?? await work.CreateAsync(new($"{input.Kind} · {asset?.Code ?? location?.Room ?? "atendimento"}",
            input.ClientId, input.TechnicianId, input.Day, asset?.EquipmentId), ct);
        if (order is not null)
            await work.EditAsync(order.Id, new(order.Title, order.ClientUnitId, input.TechnicianId,
                opening is null ? input.Day : WorkService.DueDay(order.Due), order.Version), ct, throughClimateAgenda: true);
        if (row is null)
        {
            row = new ClimateVisit { Id = key, CompanyId = Company, BranchId = Branch, OrderId = orderKey };
            db.ClimateVisits.Add(row);
        }
        else row.Version++;
        row.RoomId = opening?.Location.RoomId ?? asset?.RoomId ?? input.RoomId;
        row.Place = opening?.Location.Place ?? quotePlace?.Place ?? asset?.Place ?? location?.Place;
        row.Room = opening?.Location.Room ?? asset?.Room ?? location?.Room;
        row.Kind = input.Kind;
        row.Starts = begins;
        row.Ends = ends;
        row.TechnicianId = input.TechnicianId;
        row.Note = note;
        audit.Log(key, id.HasValue ? "clima.visita_editar" : "clima.visita_agendar");
        await db.SaveChangesAsync(ct);
        return key;
    }

    public async Task CancelAsync(Guid id, int version, CancellationToken ct)
    {
        ClimatePermissions.RequireOrder(access.Unit, ClimatePermissions.OrdersEdit);
        await LockAsync(ct);
        var row = await Scope(db.ClimateVisits).SingleOrDefaultAsync(item => item.Id == id, ct) ?? throw new MissingRecord();
        if (row.Version != version) throw new ConcurrentEdit();
        if (row.Cancelled.HasValue) return;
        var order = await Scope(db.Orders).AsNoTracking().SingleAsync(item => item.Id == row.OrderId, ct);
        if (!await CanBookAsync(order, ct)) throw new InvalidData("A ordem já iniciou a execução. A agenda permanece no histórico.");
        await work.EditAsync(order.Id, new(order.Title, order.ClientUnitId, order.AssignedId, WorkService.DueDay(order.Due), order.Version), ct, throughClimateAgenda: true);
        row.Cancelled = DateTimeOffset.UtcNow;
        row.Version++;
        audit.Log(id, "clima.visita_cancelar");
        await db.SaveChangesAsync(ct);
    }

    private sealed record ClimateRoomLocation(Guid PlaceId, string Place, string Room);

    private async Task<ClimateRoomLocation> RoomAsync(Guid id, Guid client, CancellationToken ct) => await (
        from room in Scope(db.ClimateRooms).AsNoTracking() join place in Scope(db.ClimatePlaces) on room.PlaceId equals place.Id
        where room.Id == id && room.Active && place.Active && place.ClientUnitId == client
        select new ClimateRoomLocation(place.Id, place.Name, room.Name)).SingleOrDefaultAsync(ct)
        ?? throw new InvalidData("Escolha um ambiente ativo do cliente na filial.");

    private async Task LockAsync(CancellationToken ct)
    {
        Require(true);
        if (!await DbScope.LockActiveBranchAsync(db, Company, Branch, ct)) throw new MissingRecord();
    }
}
