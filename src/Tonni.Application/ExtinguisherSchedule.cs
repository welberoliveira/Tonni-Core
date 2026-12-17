using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record ExtinguisherAppointmentInput(Guid Operation, string Kind, Guid ClientUnitId, Guid? OrderId, Guid? SourceOrderId,
    Guid? AssetId, Guid? InspectionEventId, Guid? TechnicianId, DateOnly Day, TimeOnly? Time, int? Duration, string? Note, int Version = 0);
public sealed record ExtinguisherScheduleSource(Guid OrderId, Guid AssetId, Guid EventId, Guid ClientUnitId, string Serial,
    string Client, string OrderNumber, DateOnly? NextReview, Guid? ActiveOrderId, Guid? TechnicianId);
public sealed record ExtinguisherAppointmentRow
{
    public required ExtinguisherAppointment Appointment { get; init; }
    public required string Client { get; init; }
    public string? Technician { get; init; }
    public string? Serial { get; init; }
    public Guid? RechargePlanId { get; init; }
    public ushort? OrderSequence { get; init; }
    public string? OrderTitle { get; init; }
    public Guid? VisitGroupId { get; init; }
    public DateTimeOffset? ConfirmedAt { get; init; }
    public int ConfirmationVersion { get; init; }
    public bool MayConfirm { get; init; }
    public bool Completed { get; init; }
    public bool CanOpenOrder { get; init; }
    public string? OrderNumber => OrderSequence is ushort value ? RecordCode.Format(value, RecordCode.OrderPrefix) : null;
    public string Status => Appointment.Cancelled.HasValue ? "Cancelado" : Completed ? "Concluído" : "Agendado";
    public bool CanEdit => !Completed && Appointment.Cancelled is null;
}

public sealed partial class ExtinguisherSchedule(TonniDb db, Access access, AccessService audit, WorkService work, Product product)
{
    public static IReadOnlyList<string> Kinds { get; } = ["Coleta", "Recarga", "Entrega"];
    public static IReadOnlyList<string> States { get; } = ["Agendado", "Concluído", "Cancelado"];
    public static string StageFor(string kind) => kind switch { "Coleta" => "recebimentos", "Recarga" => "recargas", _ => "expedicao" };
    private Guid Company => access.CompanyId;
    private Guid Branch => access.BranchId;

    public void Require(bool manager = false)
    {
        if (product.Slug != "extintores") throw new MissingRecord();
        access.Require(Permission.Operations);
        if (manager) access.RequireAdmin();
    }

    private IQueryable<ExtinguisherAppointmentRow> Rows()
    {
        var administrator = access.Unit.Administrator;
        var actor = access.User.Id;
        return from appointment in db.ExtinguisherAppointments.AsNoTracking()
               where appointment.CompanyId == Company && appointment.BranchId == Branch
               join local in db.ClientUnits on appointment.ClientUnitId equals local.Id
               join client in db.Clients on local.ClientId equals client.Id
               join item in db.Catalog on appointment.AssetId equals item.Id into assets
               from item in assets.DefaultIfEmpty()
               join order in db.Orders on appointment.OrderId equals order.Id into orders
               from order in orders.DefaultIfEmpty()
               join account in db.Accounts on appointment.TechnicianId equals account.Id into staff
               from account in staff.DefaultIfEmpty()
               join occurrence in db.ExtinguisherRechargeOccurrences on appointment.Id equals occurrence.AppointmentId into planned
               from occurrence in planned.DefaultIfEmpty()
               join state in VisitStates.AsNoTracking() on appointment.Id equals state.AppointmentId into states
               from state in states.DefaultIfEmpty()
               where administrator || appointment.TechnicianId == actor || order != null && order.AssignedId == actor
               let stage = appointment.Kind == "Coleta" ? "recebimentos" : appointment.Kind == "Recarga" ? "recargas" : "expedicao"
               select new ExtinguisherAppointmentRow
               {
                   Appointment = appointment, Client = client.Name, Serial = item == null ? null : item.Code,
                   VisitGroupId = state == null || !administrator && appointment.TechnicianId != actor ? null : state.GroupId,
                   ConfirmedAt = state == null ? null : state.ConfirmedAt,
                   ConfirmationVersion = state == null ? 0 : state.ConfirmationVersion,
                   MayConfirm = administrator || appointment.TechnicianId == actor,
                   RechargePlanId = occurrence == null ? null : occurrence.PlanId,
                   Technician = account == null ? null : account.Name,
                   OrderSequence = order == null || !administrator && order.AssignedId != actor ? null : order.SequenceNumber,
                   OrderTitle = order == null || !administrator && order.AssignedId != actor ? null : order.Title,
                   CanOpenOrder = order != null && (administrator || order.AssignedId == actor),
                   Completed = appointment.OrderId != null && db.WorkEvents.Any(entry => entry.CompanyId == Company && entry.BranchId == Branch
                       && entry.OrderId == appointment.OrderId && entry.Stage == stage && !entry.Held)
               };
    }

    public async Task<ExtinguisherAppointmentRow> GetAsync(Guid id, CancellationToken ct)
    {
        Require();
        return await Rows().SingleOrDefaultAsync(row => row.Appointment.Id == id, ct) ?? throw new MissingRecord();
    }

    public async Task<IReadOnlyList<ExtinguisherAppointmentRow>> ForOrderAsync(Guid id, CancellationToken ct)
    {
        Require();
        return await Rows().Where(row => row.Appointment.OrderId == id && row.Appointment.Cancelled == null)
            .OrderBy(row => row.Appointment.Day).ThenBy(row => row.Appointment.StartMinute).ToListAsync(ct);
    }

    public async Task<IReadOnlyList<ExtinguisherAppointmentRow>> ListAsync(DateOnly from, DateOnly to, string? kind, string? status, string? search,
        int page, int size, CancellationToken ct, Guid? technician = null)
    {
        Require();
        if (from.Year < 1000 || to < from || !string.IsNullOrEmpty(kind) && !Kinds.Contains(kind)) throw new InvalidData("Confira o período e o tipo do compromisso.");
        var query = Rows().Where(row => row.Appointment.Day >= from && row.Appointment.Day <= to);
        if (!string.IsNullOrEmpty(kind)) query = query.Where(row => row.Appointment.Kind == kind);
        if (technician is Guid selected) query = query.Where(row => row.Appointment.TechnicianId == selected);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = CompanyService.Text(search, "Busca", 150);
            var sequence = RecordCode.Parse(term, RecordCode.OrderPrefix);
            query = query.Where(row => row.Client.Contains(term) || row.Appointment.Kind.Contains(term)
                || row.Serial != null && row.Serial.Contains(term) || row.Technician != null && row.Technician.Contains(term)
                || row.OrderTitle != null && row.OrderTitle.Contains(term) || sequence.HasValue && row.OrderSequence == sequence);
        }
        query = status switch
        {
            null or "" => query,
            "Agendado" => query.Where(row => row.Appointment.Cancelled == null && !row.Completed),
            "Concluído" => query.Where(row => row.Appointment.Cancelled == null && row.Completed),
            "Cancelado" => query.Where(row => row.Appointment.Cancelled != null),
            _ => throw new InvalidData("Selecione uma situação válida.")
        };
        size = Math.Clamp(size, 1, 100);
        return await query.OrderBy(row => row.Appointment.Day).ThenBy(row => row.Appointment.StartMinute).ThenBy(row => row.Appointment.Id)
            .Skip((Math.Clamp(page, 1, 10000) - 1) * size).Take(size).ToListAsync(ct);
    }

    public async Task<ExtinguisherScheduleSource> SourceAsync(Guid orderId, Guid assetId, Guid eventId, CancellationToken ct, bool reuseOpenOrder = true)
    {
        Require(manager: true);
        var row = await (from item in db.ExtinguisherInspections.AsNoTracking()
                         join order in db.Orders.AsNoTracking() on item.OrderId equals order.Id
                         join asset in db.Catalog.AsNoTracking() on item.AssetId equals asset.Id
                         join local in db.ClientUnits on order.ClientUnitId equals local.Id
                         join client in db.Clients on local.ClientId equals client.Id
                         where item.CompanyId == Company && item.BranchId == Branch && item.OrderId == orderId && item.AssetId == assetId
                             && item.EventId == eventId && asset.Active && local.Active
                         select new { Order = order, asset.Code, client.Name, item.NextReview }).SingleOrDefaultAsync(ct) ?? throw new MissingRecord();
        if (await ExtinguisherAssets.ConflictsWithClientAsync(db, Company, Branch, assetId, row.Order.ClientUnitId, ct))
            throw new InvalidData("A inspeção selecionada pertence ao cliente anterior deste extintor.");
        var open = reuseOpenOrder && await work.MayScheduleStageAsync(row.Order, "recargas", ct) && !await StageRecordedAsync(row.Order.Id, "Recarga", ct);
        return new(orderId, assetId, eventId, row.Order.ClientUnitId, row.Code, row.Name, row.Order.Number, row.NextReview,
            open ? row.Order.Id : null, open ? row.Order.AssignedId : null);
    }

    public Task<Guid> SaveAsync(Guid? id, ExtinguisherAppointmentInput input, CancellationToken ct) => SaveCoreAsync(id, input, true, ct);

    internal Task<Guid> BookRecurringAsync(ExtinguisherAppointmentInput input, CancellationToken ct) => SaveCoreAsync(null, input, false, ct);

    private async Task<Guid> SaveCoreAsync(Guid? id, ExtinguisherAppointmentInput input, bool reuseOpenOrder, CancellationToken ct)
    {
        Require(manager: true);
        await LockAsync(ct);
        var key = id ?? input.Operation;
        if (key == Guid.Empty || !Kinds.Contains(input.Kind) || input.Day.Year < 1000)
            throw new InvalidData("Informe o tipo e a data do compromisso.");
        var minute = input.Time.HasValue ? input.Time.Value.Hour * 60 + input.Time.Value.Minute : (int?)null;
        var duration = minute.HasValue ? input.Duration ?? 60 : (int?)null;
        if (duration.HasValue && (duration.Value <= 0 || duration.Value > 1440 - minute!.Value))
            throw new InvalidData("Informe uma duração válida dentro do dia selecionado.");
        var note = CompanyService.Text(input.Note, "Observações", 2000, false);
        var existing = await DbScope.ExtinguisherAppointmentForUpdateAsync(db, Company, Branch, key, ct);
        if (id.HasValue && existing is null) throw new MissingRecord();
        if (id.HasValue && existing!.Version != input.Version) throw new ConcurrentEdit();

        var orderId = input.OrderId;
        var technician = input.TechnicianId;
        var hasSource = input.SourceOrderId.HasValue || input.AssetId.HasValue || input.InspectionEventId.HasValue;
        if (existing is null && hasSource)
        {
            if (input.Kind != "Recarga" || input.SourceOrderId is not Guid sourceOrder || input.AssetId is not Guid asset
                || input.InspectionEventId is not Guid entry) throw new InvalidData("Selecione uma inspeção para a recarga.");
            var source = await SourceAsync(sourceOrder, asset, entry, ct, reuseOpenOrder);
            if (source.ClientUnitId != input.ClientUnitId) throw new InvalidData("O cliente precisa corresponder à inspeção selecionada.");
            if (await DbScope.LatestExtinguisherInspectionAsync(db, Company, Branch, asset, ct) != entry)
                throw new ConcurrentEdit("Há uma inspeção mais recente para este extintor. Atualize a consulta de validades.");
            orderId = source.ActiveOrderId;
            technician ??= source.TechnicianId;
        }
        if (existing is not null)
        {
            if (!reuseOpenOrder) throw new ConcurrentEdit("O identificador deste agendamento já foi utilizado.");
            if (existing.Kind != input.Kind || existing.ClientUnitId != input.ClientUnitId || existing.SourceOrderId != input.SourceOrderId
                || existing.AssetId != input.AssetId || existing.InspectionEventId != input.InspectionEventId
                || (id.HasValue || input.OrderId.HasValue) && existing.OrderId != input.OrderId)
                throw new ConcurrentEdit("O cliente, o tipo ou o vínculo do compromisso foram alterados.");
            if (!id.HasValue)
            {
                if (existing.Day == input.Day && existing.StartMinute == minute && existing.Duration == duration
                    && (technician is null || existing.TechnicianId == technician) && existing.Note == note && existing.Cancelled is null) return key;
                throw new ConcurrentEdit("O identificador deste agendamento já foi utilizado.");
            }
            await CheckOpenAsync(existing, ct);
        }
        if (!await DbScope.ActiveClientAsync(db, Company, Branch, input.ClientUnitId, ct)) throw new InvalidData("Selecione um cliente ativo nesta filial.");
        if (orderId is Guid linked)
        {
            var order = await DbScope.OrderForUpdateAsync(db, Company, Branch, linked, ct) ?? throw new MissingRecord();
            if (order.ClientUnitId != input.ClientUnitId || !await work.MayScheduleStageAsync(order, StageFor(input.Kind), ct)
                || await StageRecordedAsync(linked, input.Kind, ct))
                throw new InvalidData("Selecione uma ordem aberta do cliente, com a etapa do compromisso ainda pendente.");
            technician ??= order.AssignedId;
            if (technician != order.AssignedId) throw new InvalidData("O responsável deve corresponder ao técnico da ordem vinculada.");
        }
        await work.ValidateAssignmentAsync(technician, ct);
        var existingItems = await DbScope.ExtinguisherScheduleCandidatesAsync(db, Company, Branch, key, input.Day, technician, orderId, input.AssetId, ct);
        foreach (var other in existingItems)
        {
            if (other.OrderId is Guid previous && await StageRecordedAsync(previous, other.Kind, ct)) continue;
            if (orderId.HasValue && other.OrderId == orderId && other.Kind == input.Kind || input.AssetId.HasValue && other.AssetId == input.AssetId)
                throw new ConcurrentEdit("Já existe um compromisso pendente para esta ordem ou extintor.");
            if (technician.HasValue && other.TechnicianId == technician && other.Day == input.Day &&
                minute.HasValue && other.StartMinute.HasValue && other.StartMinute < minute + duration && other.StartMinute + other.Duration > minute)
                throw new ConcurrentEdit("O técnico já tem um compromisso neste horário.");
        }
        if (existing is not null)
            await CheckVisitChangeAsync(existing, input.Day, minute, duration, technician, ct);

        var row = existing ?? new ExtinguisherAppointment { Id = key, CompanyId = Company, BranchId = Branch, Kind = input.Kind,
            ClientUnitId = input.ClientUnitId, OrderId = orderId, SourceOrderId = input.SourceOrderId, AssetId = input.AssetId, InspectionEventId = input.InspectionEventId };
        row.TechnicianId = technician;
        row.Day = input.Day;
        row.StartMinute = minute;
        row.Duration = duration;
        row.Note = note;
        if (existing is null) db.ExtinguisherAppointments.Add(row);
        else row.Version++;
        audit.Log(key, existing is null ? "oficina.agendar" : "oficina.agenda_editar");
        await db.SaveChangesAsync(ct);
        return key;
    }

    public async Task CancelAsync(Guid id, int version, CancellationToken ct)
    {
        Require(manager: true);
        await LockAsync(ct);
        var row = await DbScope.ExtinguisherAppointmentForUpdateAsync(db, Company, Branch, id, ct) ?? throw new MissingRecord();
        if (row.Version != version) throw new ConcurrentEdit();
        await CheckOpenAsync(row, ct);
        row.Cancelled = DateTimeOffset.UtcNow;
        row.Version++;
        audit.Log(id, "oficina.agenda_cancelar");
        await db.SaveChangesAsync(ct);
    }

    public async Task<Guid> OpenOrderAsync(Guid id, int version, CancellationToken ct)
    {
        Require(manager: true);
        await LockAsync(ct);
        var row = await DbScope.ExtinguisherAppointmentForUpdateAsync(db, Company, Branch, id, ct) ?? throw new MissingRecord();
        if (row.Cancelled.HasValue) throw new InvalidData("O compromisso foi cancelado.");
        if (row.OrderId is Guid order) return order;
        if (row.Version != version) throw new ConcurrentEdit();
        var suffix = row.AssetId is Guid asset
            ? await db.Catalog.Where(item => item.CompanyId == Company && item.BranchId == Branch && item.Id == asset && item.Active)
                .Select(item => " · " + item.Code).SingleOrDefaultAsync(ct) ?? throw new InvalidData("O extintor está indisponível no cadastro da filial.")
            : " agendada";
        var target = await work.CreateAsync(new(row.Kind + suffix, row.ClientUnitId, row.TechnicianId, row.Day), ct);
        row.OrderId = target;
        row.Version++;
        audit.Log(id, "oficina.agenda_abrir_ordem");
        await db.SaveChangesAsync(ct);
        return target;
    }

    private async Task CheckOpenAsync(ExtinguisherAppointment row, CancellationToken ct)
    {
        if (row.Cancelled.HasValue) throw new InvalidData("O compromisso já está cancelado.");
        if (row.OrderId is not Guid orderId) return;
        await DbScope.OrderForUpdateAsync(db, Company, Branch, orderId, ct);
        if (await StageRecordedAsync(orderId, row.Kind, ct)) throw new InvalidData("A etapa vinculada já concluiu este compromisso.");
    }

    private Task<bool> StageRecordedAsync(Guid order, string kind, CancellationToken ct) =>
        DbScope.ExtinguisherStageRecordedAsync(db, Company, Branch, order, StageFor(kind), ct);

    private async Task LockAsync(CancellationToken ct)
    {
        if (!await DbScope.LockActiveBranchAsync(db, Company, Branch, ct)) throw new MissingRecord();
    }
}
