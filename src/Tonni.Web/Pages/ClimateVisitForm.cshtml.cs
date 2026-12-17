using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class ClimateVisitFields
{
    public Guid Operation { get; set; } = Guid.NewGuid();
    public Guid? OrderId { get; set; }
    public Guid? ClientId { get; set; }
    public Guid? EquipmentId { get; set; }
    public Guid? RoomId { get; set; }
    public Guid? TechnicianId { get; set; }
    public string? Kind { get; set; } = "Preventiva";
    public DateOnly? Day { get; set; }
    public TimeOnly? Time { get; set; } = new TimeOnly(9, 0);
    public int Minutes { get; set; } = 60;
    public string? Note { get; set; }
    public int Version { get; set; }
}

public sealed class ClimateVisitFormModel(ClimateAgenda service, ClimatePlans plans, WorkService work, ClimateAssets assets) : ClimateAgendaPage(service)
{
    [BindProperty] public ClimateVisitFields Input { get; set; } = new();
    [BindProperty(SupportsGet = true, Name = "ordem")] public Guid? SourceOrder { get; set; }
    [BindProperty(SupportsGet = true, Name = "equipamento")] public Guid? SourceEquipment { get; set; }
    public Guid? Id { get; private set; }
    public string? OrderLabel { get; private set; }
    public string? EquipmentLabel { get; private set; }
    public ClimateOrderDescription? Opening { get; private set; }
    public string? QuotePlace { get; private set; }
    public IReadOnlyList<ClimateChoice> Clients { get; private set; } = [];
    public IReadOnlyList<ClimateRoomOption> Rooms { get; private set; } = [];
    public IReadOnlyList<ClimatePlanAsset> Assets { get; private set; } = [];
    public IReadOnlyList<ClimateChoice> Technicians { get; private set; } = [];
    public bool LockClient => Input.OrderId.HasValue || SourceEquipment.HasValue;
    public bool LockAsset => LockClient;
    public string Back => Id is Guid id ? Link($"/{id:D}") : SourceOrder is Guid order ? $"{Request.PathBase}/ordens?id={order:D}"
        : SourceEquipment is Guid equipment ? $"{Request.PathBase}/equipamentos/{equipment:D}" : Link();

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        Agenda.Require(true);
        Id = id;
        if (id.HasValue && !Agenda.MayEdit) return Forbid();
        if (id is Guid key)
        {
            var record = await Agenda.GetAsync(key, ct);
            if (record.Status != "Agendada") return LocalRedirect(Back);
            var visit = record.Visit;
            Input = new() { OrderId = visit.OrderId, ClientId = record.ClientId, EquipmentId = record.EquipmentId, RoomId = visit.RoomId,
                TechnicianId = visit.TechnicianId, Kind = visit.Kind, Day = ClimateAgenda.LocalDay(visit.Starts),
                Time = ClimateAgenda.LocalTime(visit.Starts), Minutes = (int)(visit.Ends - visit.Starts).TotalMinutes, Note = visit.Note, Version = visit.Version };
        }
        else if (SourceOrder.HasValue)
        {
            var context = await work.GetAsync(SourceOrder.Value, false, ct);
            if (context.ClimateVisit is { } existing) return LocalRedirect($"{Request.PathBase}{existing.Route}/{existing.Id:D}");
            if (!await Agenda.CanBookAsync(context.Order, ct)) return LocalRedirect(Back);
            var due = WorkService.DueDay(context.Order.Due);
            Input = new() { OrderId = SourceOrder, ClientId = context.Order.ClientUnitId, EquipmentId = context.ClimateEquipment?.EquipmentId,
                Time = context.ClimateQuote?.ExecutionDay == due ? context.ClimateQuote?.ExecutionTime ?? new TimeOnly(9, 0) : new TimeOnly(9, 0),
                RoomId = context.ClimateOpening?.Location.RoomId ?? context.ClimateEquipment?.RoomId, TechnicianId = context.Order.AssignedId,
                Day = due,
                Kind = context.ClimateOpening?.Category ?? (context.ClimateRoutine is not null ? "Preventiva" : "Corretiva") };
        }
        else if (SourceEquipment.HasValue)
        {
            var record = await assets.SnapshotAsync(SourceEquipment.Value, ct);
            Input = new() { ClientId = record.ClientUnitId, EquipmentId = record.EquipmentId, RoomId = record.RoomId,
                Day = Start ?? ClimateAgenda.LocalDay(DateTimeOffset.UtcNow) };
        }
        else Input.Day = Start ?? ClimateAgenda.LocalDay(DateTimeOffset.UtcNow);
        await OptionsAsync(ct);
        return Page();
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        Agenda.Require(true);
        Id = id;
        try
        {
            if (!ModelState.IsValid || !Input.Day.HasValue || !Input.Time.HasValue)
                throw new Tonni.Application.InvalidData("Confira os campos do agendamento.");
            if (id is null && (SourceOrder.HasValue && Input.OrderId != SourceOrder || SourceEquipment.HasValue && Input.EquipmentId != SourceEquipment))
                throw new Tonni.Application.InvalidData("Mantenha a ordem ou equipamento de origem.");
            var saved = await Agenda.SaveAsync(id, new(Input.Operation, Input.OrderId, Input.ClientId ?? Guid.Empty, Input.EquipmentId,
                Input.RoomId, Input.TechnicianId ?? Guid.Empty, Input.Kind ?? "", Input.Day.Value, Input.Time.Value, Input.Minutes, Input.Note, Input.Version), ct);
            TempData["RegistroSalvo"] = "Visita salva.";
            return LocalRedirect(Link($"/{saved:D}"));
        }
        catch (Tonni.Application.InvalidData error) { await OptionsAsync(ct); return FormError(error.Message); }
        catch (ConcurrentEdit error) { await OptionsAsync(ct); return FormError(error.Message, 409); }
    }

    private async Task OptionsAsync(CancellationToken ct)
    {
        Clients = await Agenda.ClientsAsync(ct);
        Technicians = await plans.TechniciansAsync(ct);
        var rooms = await Agenda.RoomsAsync(ct);
        Rooms = LockClient ? rooms.Where(room => room.ClientId == Input.ClientId).ToArray() : rooms;
        if (Input.OrderId is Guid orderId)
        {
            var linked = await work.GetAsync(orderId, false, ct);
            OrderLabel = linked.Order.Number + " · " + linked.Order.Title;
            EquipmentLabel = linked.ClimateEquipment?.Code;
            Opening = linked.ClimateOpening;
            if (linked.ClimateQuote?.Location is { } proposed)
            {
                QuotePlace = proposed.Place;
                Rooms = Rooms.Where(room => room.PlaceId == proposed.PlaceId).ToArray();
            }
        }
        else if (SourceEquipment is Guid equipment) EquipmentLabel = (await assets.SnapshotAsync(equipment, ct)).Code;
        else Assets = (await plans.AssetsAsync(null, ct)).OrderBy(row => row.Client).ThenBy(row => row.Code).ToArray();
    }
}
