using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record PestVisitInput(Guid Operation, Guid? Order, Guid? Client, Guid? Technician, string? Kind, string? Site,
    DateOnly? Day, TimeOnly? Time, int? Minutes, string? Reason, string? PreviousResult, Guid? Inspection, Guid? Previous, int Version = 0, Guid? AddressId = null);
public sealed record PestVisitFilter(string? Search = null, Guid? Order = null, Guid? Technician = null, string? State = null,
    DateOnly? From = null, DateOnly? To = null, bool Returns = false);
public sealed record PestVisitRow
{
    public required PestVisit Visit { get; init; }
    public string Technician { get; init; } = "";
    public ushort OrderNumber { get; init; }
    public string OrderTitle { get; init; } = "";
    public bool OpenOrder { get; init; }
    public string Code => RecordCode.Format(Visit.Number, PestVisits.Prefix);
    public string OrderCode => RecordCode.Format(OrderNumber, RecordCode.OrderPrefix);
    public string Status => Visit.Cancelled.HasValue ? PestVisits.Cancelled : Visit.Completed.HasValue ? PestVisits.Completed : PestVisits.Scheduled;
}
public sealed record PestVisitPage(IReadOnlyList<PestVisitRow> Rows, bool HasNext);
public sealed record PestVisitDetail(PestVisitRow Item, IReadOnlyList<PestHistory> History, IReadOnlyList<PestVisitRow> Related);
public sealed record PestVisitSource(Guid Id, Guid Client, string Customer, string Site, string Code, string Contract, int? Interval,
    string PreviousResult, Guid? Technician, bool CanBookReturn, IReadOnlyList<PestChoice> Inspections, Guid? PlaceId, DateOnly? RecurringThrough = null);
public sealed record PestVisitChange(int Version, string? Note, decimal? TreatedArea = null);

public sealed class PestVisits(TonniDb db, Access access, AccessService audit, Product product, WorkService work, PestMonitoring monitoring)
{
    public const string Prefix = "VS";
    public const string Appointment = "Atendimento";
    public const string Return = "Retorno";
    public const string Recurring = "Visita recorrente";
    public const string Scheduled = "Agendada";
    public const string Completed = "Realizada";
    public const string Cancelled = "Cancelada";
    public const int PageSize = 31;
    public static IReadOnlyList<string> States { get; } = [Scheduled, Completed, Cancelled];
    public bool MayManage => access.Unit.Administrator;

    public void Require(bool manage = false)
    {
        if (product.Slug != "dedetizacao") throw new MissingRecord();
        access.Require(Permission.Operations);
        if (manage) access.RequireAdmin();
    }

    private static IQueryable<T> Scope<T>(IQueryable<T> rows, Guid company, Guid branch) where T : class, IBranchRecord =>
        rows.Where(row => row.CompanyId == company && row.BranchId == branch);
    private IQueryable<T> Local<T>(IQueryable<T> rows) where T : class, IBranchRecord => Scope(rows, access.CompanyId, access.BranchId);
    private IQueryable<PestVisit> Visits => Local(db.PestVisits);
    private IQueryable<PestVisit> Visible => Visits.Where(row => MayManage || row.TechnicianId == access.User.Id);

    public Task<PestChoice[]> ClientsAsync(CancellationToken ct) => monitoring.ClientsAsync(ct);
    public bool MayOpenVisit(PestVisit visit) => MayManage || visit.TechnicianId == access.User.Id;

    public async Task<PestChoice[]> ReturnOriginsAsync(string? search, CancellationToken ct)
    {
        Require(true);
        var term = CompanyService.Text(search, "Busca da ordem", 150, false);
        var code = RecordCode.Parse(term, RecordCode.OrderPrefix);
        var events = Local(db.WorkEvents).Where(item => item.Stage == "certificados" && !item.Held);
        var orders = await Local(db.Orders).AsNoTracking().Where(row => !row.Archived && events.Any(item => item.OrderId == row.Id)
            && (term == "" || row.SequenceNumber == code || row.Title.Contains(term))).OrderByDescending(row => row.Created)
            .Take(50).Select(row => new { row.Id, row.Title, row.SequenceNumber }).ToArrayAsync(ct);
        return orders.Select(row => new PestChoice(row.Id, $"{RecordCode.Format(row.SequenceNumber, RecordCode.OrderPrefix)} · {row.Title}")).ToArray();
    }

    public async Task<PestChoice[]> TechniciansAsync(CancellationToken ct)
    {
        Require();
        var members = await (from member in Local(db.Memberships).AsNoTracking()
                             join account in db.Accounts on member.AccountId equals account.Id
                             where member.Active && account.Active && (MayManage || account.Id == access.User.Id)
                             orderby account.Name
                             select new { account.Id, account.Name, member.Permissions }).ToArrayAsync(ct);
        return members.Where(item => item.Permissions.Contains(Permission.Operations)).Select(item => new PestChoice(item.Id, item.Name)).ToArray();
    }

    private IQueryable<PestVisitRow> Rows() =>
        from visit in Visible.AsNoTracking()
        join order in Local(db.Orders).AsNoTracking() on visit.OrderId equals order.Id
        join person in db.Accounts on visit.TechnicianId equals person.Id
        select new PestVisitRow { Visit = visit, Technician = person.Name, OrderNumber = order.SequenceNumber, OrderTitle = order.Title,
            OpenOrder = MayManage || order.AssignedId == access.User.Id };

    public async Task<PestVisitPage> ListAsync(PestVisitFilter filter, int page, CancellationToken ct)
    {
        Require();
        if (filter.From is { Year: < 2000 or > 2100 } || filter.To is { Year: < 2000 or > 2100 } || filter.From > filter.To)
            throw new InvalidData("Selecione um período válido.");
        var rows = Rows();
        if (filter.Order.HasValue) rows = rows.Where(row => row.Visit.OrderId == filter.Order);
        if (filter.Returns) rows = rows.Where(row => row.Visit.Kind != Appointment);
        if (filter.Technician.HasValue) rows = rows.Where(row => row.Visit.TechnicianId == filter.Technician);
        if (filter.From is DateOnly start) rows = rows.Where(row => row.Visit.Starts >= ClimateAgenda.At(start, TimeOnly.MinValue));
        if (filter.To is DateOnly finish)
        {
            var end = ClimateAgenda.At(finish.AddDays(1), TimeOnly.MinValue);
            rows = rows.Where(row => row.Visit.Starts < end);
        }
        var term = CompanyService.Text(filter.Search, "Busca", 150, false);
        if (term.Length > 0)
        {
            var visit = RecordCode.Parse(term, Prefix);
            var orderNumber = RecordCode.Parse(term, RecordCode.OrderPrefix);
            rows = rows.Where(row => row.Visit.Number == visit || row.OrderNumber == orderNumber || row.Visit.Client.Contains(term)
                || row.Visit.Site.Contains(term) || row.Visit.Contract.Contains(term) || row.Technician.Contains(term) || row.OrderTitle.Contains(term));
        }
        rows = filter.State switch
        {
            null or "" => rows,
            Scheduled => rows.Where(row => row.Visit.Cancelled == null && row.Visit.Completed == null),
            Completed => rows.Where(row => row.Visit.Completed != null),
            Cancelled => rows.Where(row => row.Visit.Cancelled != null),
            _ => throw new InvalidData("Selecione uma situação válida.")
        };
        var sorted = filter.Order.HasValue || filter.Returns ? rows.OrderByDescending(row => row.Visit.Starts) : rows.OrderBy(row => row.Visit.Starts);
        var result = await sorted.ThenBy(row => row.Visit.Number).Skip((Math.Clamp(page, 1, 10000) - 1) * PageSize)
            .Take(PageSize + 1).ToArrayAsync(ct);
        return new(result.Take(PageSize).ToArray(), result.Length > PageSize);
    }

    public async Task<PestVisitDetail> DetailAsync(Guid id, CancellationToken ct)
    {
        Require();
        var item = await Rows().SingleOrDefaultAsync(row => row.Visit.Id == id, ct) ?? throw new MissingRecord();
        var trail = await (from entry in Local(db.Audit).AsNoTracking()
                           join author in db.Accounts on entry.ActorId equals author.Id
                           where entry.EntityId == id && entry.Action.StartsWith("dedet.visita_")
                           orderby entry.Created descending, entry.Id descending
                           select new PestHistory(entry.Action, author.Name, entry.Created, entry.Detail)).Take(100).ToArrayAsync(ct);
        var related = await Rows().Where(row => row.Visit.OrderId == item.Visit.OrderId && row.Visit.Id != id)
            .OrderByDescending(row => row.Visit.Starts).ThenByDescending(row => row.Visit.Number).Take(20).ToArrayAsync(ct);
        return new(item, trail, related);
    }

    public async Task<PestVisitSource> SourceAsync(Guid orderId, CancellationToken ct)
    {
        Require(true);
        var view = await work.GetAsync(orderId, false, ct);
        var contract = StageValues(view, "contratos");
        var local = StageValues(view, "oportunidades").GetValueOrDefault("local");
        var appointment = await Visits.AsNoTracking().Where(item => item.OrderId == orderId && item.Kind == Appointment && item.Cancelled == null)
            .OrderByDescending(item => item.Number).Select(item => new { item.Site, item.PlaceId }).FirstOrDefaultAsync(ct);
        var quote = appointment is null ? await PestCommercial.ForOrderAsync(db, view.Order, ct) : null;
        local = appointment?.Site ?? quote?.Site ?? local;
        if (string.IsNullOrEmpty(local))
            local = await Local(db.ClientUnits).Where(row => row.Id == view.Order.ClientUnitId).Select(row => row.Address).SingleAsync(ct);
        var inspectionRows = await ActiveResults(orderId).OrderByDescending(row => row.InspectedOn).ThenByDescending(row => row.Number)
            .Take(25).ToArrayAsync(ct);
        var inspections = inspectionRows.Select(row => new PestChoice(row.Id, $"{PestMonitoring.InspectionCode(row.Number)} · {row.Point}")).ToArray();
        var interval = PestBilling.RecurringInterval(contract);
        var through = interval.HasValue ? await PestRecurringContracts.EndDateAsync(db, access.CompanyId, access.BranchId, orderId, ct) : null;
        return new(view.Order.Id, view.Order.ClientUnitId, view.Client, local, view.Order.Number, contract.GetValueOrDefault("contrato") ?? "",
            interval, ReadApplicationResult(view), view.Order.AssignedId, !view.Order.Archived && StageValues(view, "certificados").Count > 0,
            inspections, appointment is null ? quote?.PlaceId : appointment.PlaceId, through);
    }

    public async Task<Guid> SaveAsync(Guid? id, PestVisitInput input, CancellationToken ct)
    {
        await LockAsync(true, ct);
        if (!id.HasValue && input.Operation == Guid.Empty) throw new InvalidData("Identifique o envio do agendamento.");
        if (!id.HasValue && await Visits.AsNoTracking().Where(row => row.OperationId == input.Operation)
                .Select(row => (Guid?)row.Id).SingleOrDefaultAsync(ct) is Guid previous) return previous;
        if (input.Kind is not (Appointment or Return or Recurring)) throw new InvalidData("Selecione o tipo de visita.");
        if (input.Day is not { Year: >= 2000 and <= 2100 } day || day < PestMonitoring.Today || input.Time is not TimeOnly hour
            || input.Minutes is not (>= 15 and <= 480) || hour.Ticks % TimeSpan.TicksPerMinute != 0
            || hour.Ticks + TimeSpan.FromMinutes(input.Minutes.Value).Ticks >= TimeSpan.TicksPerDay)
            throw new InvalidData("Informe uma data a partir de hoje, horário e duração de 15 a 480 minutos no mesmo dia.");
        if (input.Technician is not Guid technician) throw new InvalidData("Selecione o técnico responsável da filial.");
        await work.ValidateAssignmentAsync(technician, ct);
        var start = ClimateAgenda.At(day, hour);
        var end = start.AddMinutes(input.Minutes.Value);
        var row = id.HasValue ? await VisitAsync(id.Value, ct) : null;
        if (row is not null)
        {
            CheckActive(row, input.Version);
            if (await PestRouting.VisitPositionAsync(db, row, false, ct) is not null)
                throw new InvalidData("Retire a visita do roteiro programado antes de remarcar ou editar.");
            if (row.OrderId != input.Order || row.Kind != input.Kind || row.ClientUnitId != input.Client || row.PreviousId != input.Previous)
                throw new InvalidData("Ordem, cliente, tipo e visita anterior são definidos no agendamento.");
        }
        if (await Visits.AnyAsync(item => item.Id != id && item.Cancelled == null && item.TechnicianId == technician
            && item.Starts < end && item.Ends > start, ct)) throw new ConcurrentEdit("O técnico já tem uma visita nesse horário.");

        var source = input.Order is Guid orderId ? await SourceAsync(orderId, ct) : null;
        var clientId = source?.Client ?? input.Client ?? throw new InvalidData("Selecione um cliente.");
        if (input.Client.HasValue && input.Client != clientId || !await DbScope.ActiveClientAsync(db, access.CompanyId, access.BranchId, clientId, ct))
            throw new InvalidData("Escolha o cliente ativo da ordem nesta filial.");
        if (input.Kind != Appointment && source?.CanBookReturn != true)
            throw new InvalidData("Escolha uma ordem ativa com certificado registrado como origem.");
        var order = source is null ? null : await Local(db.Orders).AsNoTracking().SingleAsync(item => item.Id == source.Id, ct);
        if (input.Kind == Appointment && order is not null)
        {
            if (!await work.MayScheduleStageAsync(order, "ordens", ct)) throw new InvalidData("A ordem já passou pela etapa de atribuição ou está indisponível.");
            if (await Visits.AnyAsync(item => item.Id != id && item.OrderId == order.Id && item.Kind == Appointment && item.Cancelled == null, ct))
                throw new ConcurrentEdit("A ordem já tem um atendimento agendado. Abra a ficha para editar.");
        }
        var inherited = source?.PlaceId;
        var priorSite = source?.Site;
        if (input.Kind == Recurring)
        {
            if (source?.Interval is null || input.Previous is not Guid predecessor)
                throw new InvalidData("Inicie a recorrência por uma visita realizada de um contrato com periodicidade.");
            if (source.RecurringThrough is DateOnly through && day > through)
                throw new InvalidData("A data da visita está após o encerramento da recorrência.");
            var origin = await VisitAsync(predecessor, ct);
            if (origin.OrderId != source.Id || origin.Completed is null || day <= ClimateAgenda.LocalDay(origin.Starts))
                throw new InvalidData("Escolha uma data posterior à visita de origem do mesmo contrato.");
            if (await Visits.AnyAsync(item => item.Id != id && item.PreviousId == predecessor && item.Cancelled == null, ct))
                throw new ConcurrentEdit("Já há uma próxima visita para esta ocorrência.");
            inherited = origin.PlaceId;
            priorSite = origin.Site;
        }
        else if (input.Previous.HasValue) throw new InvalidData("A visita anterior identifica um ciclo recorrente.");
        var inspection = input.Inspection is Guid selected
            ? await ActiveResults(source?.Id).AsNoTracking().SingleOrDefaultAsync(item => item.Id == selected, ct) ?? throw new MissingRecord()
            : null;
        var places = new PestPlaces(db, access);
        if (!input.AddressId.HasValue && !string.IsNullOrWhiteSpace(input.Site) && input.Site != priorSite) inherited = null;
        var place = await places.ResolveAsync(clientId, input.AddressId, row is null ? inherited : row.PlaceId, ct);
        var site = place?.Name ?? CompanyService.Text(input.Site, "Local atendido", 300);
        var reason = CompanyService.Text(input.Reason, "Motivo ou serviço", 400);
        var result = CompanyService.Text(input.PreviousResult, "Resultado anterior", 3000, false);
        if (order is not null && input.Kind == Appointment)
            await work.EditAsync(order.Id, new(order.Title, order.ClientUnitId, technician, day, order.Version), ct, throughPestVisits: true);
        if (row is null)
        {
            var key = source?.Id ?? await work.CreateAsync(new($"Atendimento · {site[..Math.Min(site.Length, 150)]}", clientId, technician, day), ct);
            var number = (await Visits.Select(item => (int?)item.Number).MaxAsync(ct) ?? 0) + 1;
            if (number > ushort.MaxValue) throw new InvalidData("A sequência de visitas chegou ao limite.");
            var customer = source?.Customer ?? await (from unit in Local(db.ClientUnits) join client in db.Clients on unit.ClientId equals client.Id
                                                     where unit.Id == clientId select client.Name).SingleAsync(ct);
            row = new PestVisit { CompanyId = access.CompanyId, BranchId = access.BranchId, OperationId = input.Operation,
                OrderId = key, Kind = input.Kind, ClientUnitId = clientId, Client = customer, Number = (ushort)number, PreviousId = input.Previous };
            db.PestVisits.Add(row);
        }
        else row.Version++;
        row.Site = site;
        places.Apply(row, place);
        row.TechnicianId = technician;
        row.Starts = start;
        row.Ends = end;
        row.Contract = source?.Contract ?? row.Contract;
        row.IntervalDays = source?.Interval ?? row.IntervalDays;
        row.Reason = reason;
        row.InspectionId = inspection?.Id;
        row.PreviousResult = result.Length > 0 ? result : inspection?.Review is { Length: > 0 } review ? review : inspection?.Action ?? "";
        await SaveAsync(row.Id, id.HasValue ? "dedet.visita_editar" : "dedet.visita_agendar", $"{day:dd/MM/yyyy} · {hour:HH:mm}", ct);
        return row.Id;
    }

    public async Task ChangeAsync(Guid id, PestVisitChange input, bool cancel, CancellationToken ct)
    {
        await LockAsync(cancel, ct);
        var row = await VisitAsync(id, ct);
        CheckActive(row, input.Version);
        if (cancel && await PestRouting.VisitPositionAsync(db, row, false, ct) is not null)
            throw new InvalidData("Retire a visita do roteiro programado antes de cancelar.");
        if (!cancel && row.Starts > DateTimeOffset.UtcNow) throw new InvalidData("A visita ainda está prevista para um horário futuro.");
        if (!cancel && row.Kind == Recurring
            && await PestRecurringContracts.EndDateAsync(db, row.CompanyId, row.BranchId, row.OrderId, ct) is DateOnly through
            && ClimateAgenda.LocalDay(row.Starts) > through)
            throw new InvalidData("A visita está após o encerramento da recorrência.");
        var note = CompanyService.Text(input.Note, cancel ? "Motivo do cancelamento" : "Resultado da visita", cancel ? 400 : 3000);
        if (cancel) { row.Cancelled = DateTimeOffset.UtcNow; row.Cancellation = note; }
        else
        {
            ValidateArea(input.TreatedArea);
            row.TreatedArea = input.TreatedArea;
            row.Completed = DateTimeOffset.UtcNow;
            row.Result = note;
        }
        row.Version++;
        await SaveAsync(row.Id, cancel ? "dedet.visita_cancelar" : "dedet.visita_concluir", null, ct);
    }

    public async Task SetTreatedAreaAsync(Guid id, int version, decimal? area, CancellationToken ct)
    {
        await LockAsync(true, ct);
        var row = await VisitAsync(id, ct);
        if (row.Version != version) throw new ConcurrentEdit();
        if (!row.Completed.HasValue || row.Cancelled.HasValue) throw new InvalidData("A área pode ser revista após concluir a visita.");
        ValidateArea(area);
        if (row.TreatedArea == area) return;
        row.TreatedArea = area;
        row.Version++;
        await SaveAsync(row.Id, "dedet.visita_area", area is decimal value
            ? value.ToString("0.##", CultureInfo.GetCultureInfo("pt-BR")) + " m²" : "Área removida", ct);
    }

    private static void ValidateArea(decimal? area)
    {
        if (area is decimal value && (value <= 0 || value > 100000000m || value != decimal.Round(value, 2)))
            throw new InvalidData("Informe uma área positiva com até duas casas decimais.");
    }

    private IQueryable<PestInspection> ActiveResults(Guid? order) => Local(db.PestInspections)
        .Where(item => order.HasValue && item.OrderId == order && (item.Status == PestMonitoring.Registered || item.Status == PestMonitoring.Reviewed));

    private async Task<PestVisit> VisitAsync(Guid id, CancellationToken ct) =>
        await Visible.SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();

    private static Dictionary<string, string> StageValues(WorkView view, string stage) => view.History.LastOrDefault(row => row.Stage == stage && !row.Held)
        is { } entry ? WorkService.Parse(entry.Values) : [];

    private static string ReadApplicationResult(WorkView view)
    {
        var recorded = StageValues(view, "aplicacoes");
        return string.Join(" · ", new[] { recorded.GetValueOrDefault("area_aplicacao"), recorded.GetValueOrDefault("produto"),
            recorded.GetValueOrDefault("observacoes_aplicacao") }.Where(value => !string.IsNullOrWhiteSpace(value)));
    }

    private static void CheckActive(PestVisit row, int version)
    {
        if (row.Version != version) throw new ConcurrentEdit();
        if (row.Completed.HasValue || row.Cancelled.HasValue) throw new InvalidData("Altere apenas visitas agendadas.");
    }

    private async Task LockAsync(bool manage, CancellationToken ct)
    {
        Require(manage);
        if (!await DbScope.LockActiveBranchAsync(db, access.CompanyId, access.BranchId, ct)) throw new MissingRecord();
    }

    private async Task SaveAsync(Guid id, string action, string? detail, CancellationToken ct)
    {
        audit.Log(id, action, detail: detail);
        await db.SaveChangesAsync(ct);
    }

    public static Task<bool> HasOrderVisitAsync(TonniDb db, WorkOrder order, bool activeOnly, CancellationToken ct) =>
        Scope(db.PestVisits, order.CompanyId, order.BranchId).AnyAsync(row => row.OrderId == order.Id
            && (!activeOnly || row.Cancelled == null && row.Completed == null), ct);

    internal static Task<PestVisit?> StageScheduleAsync(TonniDb db, WorkOrder order, string stage, CancellationToken ct)
    {
        var kind = stage == "visitas" ? Appointment : Return;
        return Scope(db.PestVisits, order.CompanyId, order.BranchId).AsNoTracking()
            .Where(row => row.OrderId == order.Id && row.Kind == kind && row.Cancelled == null)
            .OrderBy(row => row.Starts).ThenBy(row => row.Number).FirstOrDefaultAsync(ct);
    }

    public async Task<PestVisit?> ScheduleForAsync(WorkOrder order, string stage, CancellationToken ct)
    {
        Require();
        return await StageScheduleAsync(db, order, stage, ct);
    }

    public static string DateField(string stage) => stage == "visitas" ? "visita" : "data";

    internal static async Task UseScheduleAsync(TonniDb db, WorkOrder order, string stage, Dictionary<string, string?> supplied, CancellationToken ct)
    {
        if (await StageScheduleAsync(db, order, stage, ct) is not { } visit) return;
        var field = DateField(stage);
        var day = ClimateAgenda.LocalDay(visit.Starts).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        if (supplied.TryGetValue(field, out var entered) && !string.IsNullOrWhiteSpace(entered) && entered != day)
            throw new InvalidData("Use a data do agendamento vinculado à ordem.");
        supplied[field] = day;
        if (stage == "visitas" && await PestRouting.VisitPositionAsync(db, visit, true, ct) is { } route)
        {
            var position = route.Position.ToString(CultureInfo.InvariantCulture);
            if (supplied.TryGetValue("parada", out var declared) && !string.IsNullOrWhiteSpace(declared)
                && (!int.TryParse(declared, NumberStyles.None, CultureInfo.InvariantCulture, out var number) || number != route.Position))
                throw new InvalidData("Use a posição da visita no roteiro vinculado.");
            supplied["parada"] = position;
        }
    }
}
