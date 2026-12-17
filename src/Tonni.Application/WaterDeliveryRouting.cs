using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record WaterRouteInput(Guid Operation, DateOnly? Day, Guid? Courier, string? Vehicle,
    string? Stops, string? Distance, int Version = 0);
public sealed record WaterRouteRow(Guid Id, string Code, DateOnly Day, Guid CourierId, string Courier, string Vehicle, decimal? Distance,
    string Status, int Version, DateTimeOffset? Dispatched, DateTimeOffset? Completed, DateTimeOffset? Cancelled, string CancelReason);
public sealed record WaterRoutePage(IReadOnlyList<WaterRouteRow> Items, bool More);
public sealed record WaterRouteStopRow(int Position, Guid OrderId, string Order, string Client, string Item, int Quantity,
    string District, string Address, string Window, bool RouteRegistered, bool Delivered, Guid Id, int OrderVersion,
    DateTimeOffset? FailedAt, string? FailureAuthor, string? FailureReason, bool CanRetry);
public sealed record WaterDeliveryFailureInput(Guid Operation, int RouteVersion, int OrderVersion, string? Reason);
public sealed record WaterRouteDetail(WaterRouteRow Route, IReadOnlyList<WaterRouteStopRow> Stops);
public sealed record WaterRoutePreview(string Courier, IReadOnlyList<WaterRouteStopRow> Stops);
public sealed record WaterRouteDispatch(WaterRouteDetail Detail, string Token);
public sealed record WaterRouteOptimization(string Stops, decimal? Distance, int Minutes, string Source);

public sealed class WaterDeliveryRouting(TonniDb db, Product product, Access access, AccessService audit,
    WorkService work, TeamAdministration team, ExternalEstimates estimates)
{
    public const string Title = "Rotas de entrega";
    public const string SeparationTitle = "Separação e despacho";
    public const string Planned = "Programada";
    public const string Dispatched = "Despachada";
    public const string Completed = "Concluída";
    public const string Cancelled = "Cancelada";
    public const string RetryWaiting = "Aguardando nova tentativa";
    public const int PageSize = 25;
    private const int StopLimit = 30;
    internal const string Prefix = "RT";
    public static IReadOnlyList<string> States { get; } = [Planned, Dispatched, Completed, Cancelled];

    private IQueryable<WaterDeliveryRoute> Routes => db.WaterDeliveryRoutes.Where(row => row.CompanyId == access.CompanyId && row.BranchId == access.BranchId);
    private IQueryable<WaterDeliveryStop> Stops => db.WaterDeliveryStops.Where(row => row.CompanyId == access.CompanyId && row.BranchId == access.BranchId);
    private IQueryable<WaterDeliveryRoute> Visible => access.Unit.Administrator ? Routes : Routes.Where(row => row.Dispatched != null && row.CourierId == access.User.Id);

    public void Require(bool manage = false)
    {
        if (product.Slug != "agua-e-gas") throw new MissingRecord();
        access.Require(Permission.Operations);
        if (manage) access.RequireAdmin();
    }

    public async Task<WaterRoutePage> ListAsync(DateOnly? day, string? status, string? q, int page, CancellationToken ct)
    {
        Require();
        var rows = Visible.AsNoTracking();
        if (day.HasValue)
        {
            ValidateDay(day);
            rows = rows.Where(row => row.Day == day.Value);
        }
        rows = status switch
        {
            Planned => rows.Where(row => row.Dispatched == null && row.Cancelled == null),
            Dispatched => rows.Where(row => row.Dispatched != null && row.Completed == null),
            Completed => rows.Where(row => row.Completed != null),
            Cancelled => rows.Where(row => row.Cancelled != null),
            null or "" => rows, _ => throw new InvalidData("Selecione uma situação do roteiro.")
        };
        var term = CompanyService.Text(q, "Busca", 150, false);
        if (term.Length > 0)
        {
            var code = RecordCode.Parse(term, Prefix);
            rows = rows.Where(row => row.SequenceNumber == code || row.Courier.Contains(term) || row.Vehicle.Contains(term));
        }
        var result = await rows.OrderByDescending(row => row.Day).ThenByDescending(row => row.SequenceNumber)
            .Skip((Math.Clamp(page, 1, 10000) - 1) * PageSize).Take(PageSize + 1).ToArrayAsync(ct);
        return new(result.Take(PageSize).Select(Row).ToArray(), result.Length > PageSize);
    }

    public async Task<WaterRouteDetail> DetailAsync(Guid id, CancellationToken ct)
    {
        Require();
        var route = await Visible.AsNoTracking().SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
        var stops = await ReadStopsAsync(id, ct);
        var orders = (await work.WaterRouteOrdersAsync(stops.Select(row => row.OrderId).ToArray(), ct,
            stops.Where(row => row.FailedAt.HasValue).Select(row => row.OrderId).ToArray())).ToDictionary(row => row.Order.Id);
        return new(Row(route), stops.Where(row => orders.ContainsKey(row.OrderId)).Select(row => StopRow(row, orders[row.OrderId])).ToArray());
    }

    public async Task<WaterDispatchOrder> RetryChoiceAsync(Guid stopId, CancellationToken ct)
    {
        Require(true);
        var stop = await Stops.AsNoTracking().SingleOrDefaultAsync(row => row.Id == stopId && row.FailedAt != null, ct)
            ?? throw new MissingRecord();
        var order = await work.WaterDispatchOrderAsync(stop.OrderId, ct);
        var number = RecordCode.Parse(order.Order.Number, RecordCode.OrderPrefix)!.Value;
        return (await work.WaterRouteChoicesAsync(null, 1, [number], ct)).SingleOrDefault()
            ?? throw new ConcurrentEdit("O pedido já está em outra rota ou não está disponível para nova tentativa.");
    }

    public async Task<IReadOnlyList<WaterDispatchOrder>> ChoicesAsync(Guid? route, CancellationToken ct)
    {
        Require(true);
        if (route.HasValue) await GetDraftAsync(route.Value, null, false, ct);
        return await work.WaterRouteChoicesAsync(route, 100, null, ct);
    }

    public async Task<WaterRoutePreview> PreviewAsync(Guid? id, WaterRouteInput input, CancellationToken ct)
    {
        Require(true);
        if (id.HasValue) await GetDraftAsync(id.Value, input.Version, false, ct);
        var plan = await PrepareAsync(id, input, ct);
        return new(plan.Courier, plan.Stops.Select((item, index) => StopRow(MakeStop(id ?? Guid.Empty, item, index + 1), item.Order)).ToArray());
    }

    public async Task<WaterRouteOptimization> OptimizeAsync(Guid? id, WaterRouteInput input, double latitude, double longitude, CancellationToken ct)
    {
        Require(true);
        if (id.HasValue) await GetDraftAsync(id.Value, input.Version, false, ct);
        var plan = await PrepareAsync(id, input, ct);
        if (plan.Stops.Length > 15) throw new InvalidData("Selecione até 15 paradas para sugerir a sequência pelo provedor de rotas.");
        var result = await estimates.RouteAsync(new(latitude, longitude, plan.Stops.Select((row, index) =>
            new DeliveryPoint(index + 1, row.Order.Address + (row.Order.District.Length > 0 ? " · " + row.Order.District : ""))).ToArray()), ct);
        if (result.Sequence.Any(index => index < 1 || index > plan.Stops.Length) || result.Sequence.Distinct().Count() != plan.Stops.Length)
            throw new ExternalUnavailable("O provedor devolveu uma sequência incompleta para esta rota.");
        var ordered = string.Join('\n', result.Sequence.Select(index => StopInput(plan.Stops[index - 1].Order.Order.Number, plan.Stops[index - 1].Window)));
        return new(ordered, result.Kilometres > 0 ? result.Kilometres : null, result.Minutes, result.Source);
    }

    public async Task<Guid> SaveAsync(Guid? id, WaterRouteInput input, CancellationToken ct)
    {
        await LockAsync(ct);
        if (!id.HasValue && input.Operation == Guid.Empty) throw new InvalidData("Identifique o envio da rota.");
        var submission = Hash(new { input.Day, input.Courier, input.Vehicle, input.Stops, input.Distance });
        if (!id.HasValue && await Routes.AsNoTracking().SingleOrDefaultAsync(row => row.OperationId == input.Operation, ct) is { } saved)
        {
            if (saved.Submission != submission) throw new ConcurrentEdit("O envio anterior já criou outra rota. Abra um novo cadastro.");
            return saved.Id;
        }
        var route = id.HasValue ? await GetDraftAsync(id.Value, input.Version, true, ct) : new WaterDeliveryRoute
        {
            CompanyId = access.CompanyId, BranchId = access.BranchId, OperationId = input.Operation,
            Submission = submission, Created = DateTimeOffset.UtcNow
        };
        var plan = await PrepareAsync(id, input, ct);
        if (id.HasValue)
        {
            db.WaterDeliveryStops.RemoveRange(await Stops.Where(row => row.RouteId == route.Id).ToArrayAsync(ct));
            await db.SaveChangesAsync(ct);
            route.Version++;
        }
        else db.WaterDeliveryRoutes.Add(route);
        route.Day = plan.Day;
        route.CourierId = plan.CourierId;
        route.Courier = plan.Courier;
        route.Vehicle = plan.Vehicle;
        route.Distance = plan.Distance;
        db.WaterDeliveryStops.AddRange(plan.Stops.Select((item, index) => MakeStop(route.Id, item, index + 1)));
        await SaveAuditAsync(route.Id, id.HasValue ? "agua.rota_editar" : "agua.rota_criar", ct);
        return route.Id;
    }

    public async Task<WaterRouteDispatch> PreviewDispatchAsync(Guid id, int version, CancellationToken ct)
    {
        Require(true);
        var route = await GetDraftAsync(id, version, false, ct);
        var (rows, orders) = await DispatchOrdersAsync(route.Id, ct);
        return new(new(Row(route), rows.Select((row, index) => StopRow(row, orders[index])).ToArray()), DispatchToken(route, rows, orders));
    }

    public async Task DispatchAsync(Guid id, int version, string? confirmation, CancellationToken ct)
    {
        await LockAsync(ct);
        var route = await Routes.SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
        if (route.Dispatched.HasValue && !string.IsNullOrEmpty(confirmation) && route.DispatchConfirmation == confirmation) return;
        ValidateDraft(route, version);
        var (rows, orders) = await DispatchOrdersAsync(id, ct);
        if (string.IsNullOrEmpty(confirmation)) throw new InvalidData("Confira a prévia do despacho antes de confirmar.");
        if (confirmation != DispatchToken(route, rows, orders))
            throw new ConcurrentEdit("Os pedidos mudaram. Confira uma nova prévia do despacho.");
        await RequireCourierAsync(route.CourierId, ct);
        foreach (var order in orders) await work.AssignWaterCourierAsync(order.Order.Id, order.Order.Version, route.CourierId,
            order.LastFailure is not null, ct);
        route.Dispatched = DateTimeOffset.UtcNow;
        route.DispatchConfirmation = confirmation;
        route.Version++;
        await SaveAuditAsync(id, "agua.rota_despachar", ct);
    }

    public async Task CancelAsync(Guid id, int version, string? reason, CancellationToken ct)
    {
        await LockAsync(ct);
        var explanation = CompanyService.Text(reason, "Motivo do cancelamento", 300);
        var route = await Routes.SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
        if (route.Cancelled.HasValue && route.CancelReason == explanation) return;
        ValidateDraft(route, version);
        var stops = await Stops.Where(row => row.RouteId == id).ToArrayAsync(ct);
        foreach (var stop in stops) stop.ActiveOrderId = null;
        route.Cancelled = DateTimeOffset.UtcNow;
        route.CancelReason = explanation;
        route.Version++;
        await SaveAuditAsync(id, "agua.rota_cancelar", ct);
    }

    public async Task CompleteAsync(Guid id, int version, CancellationToken ct)
    {
        await LockAsync(ct);
        var route = await Routes.SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
        if (route.Completed.HasValue) return;
        if (route.Version != version) throw new ConcurrentEdit();
        if (!route.Dispatched.HasValue) throw new InvalidData("Despache a rota antes de encerrá-la.");
        var stops = await ReadStopsAsync(id, ct);
        var awaitingDelivery = stops.Where(row => row.FailedAt is null).Select(row => row.OrderId).ToArray();
        var orders = await work.WaterRouteOrdersAsync(awaitingDelivery, ct);
        if (stops.Length == 0 || orders.Count != awaitingDelivery.Length || orders.Any(row => !row.Delivered))
            throw new InvalidData("Registre a entrega ou o motivo da não entrega de cada parada antes de encerrar a rota.");
        route.Completed = DateTimeOffset.UtcNow;
        route.Version++;
        await SaveAuditAsync(id, "agua.rota_concluir", ct);
    }

    public async Task RegisterFailureAsync(Guid id, Guid stopId, WaterDeliveryFailureInput input, CancellationToken ct)
    {
        Require();
        if (input.Operation == Guid.Empty) throw new InvalidData("Identifique a operação.");
        var reason = CompanyService.Text(input.Reason, "Motivo da não entrega", 300);
        if (!await DbScope.LockActiveBranchAsync(db, access.CompanyId, access.BranchId, ct)) throw new MissingRecord();
        var route = await Visible.SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
        var stop = await Stops.SingleOrDefaultAsync(row => row.RouteId == id && row.Id == stopId, ct) ?? throw new MissingRecord();
        if (stop.FailureOperation == input.Operation && stop.FailureActorId == access.User.Id && stop.FailureReason == reason) return;
        if (route.Version != input.RouteVersion || stop.FailedAt.HasValue || await Stops.AnyAsync(row => row.FailureOperation == input.Operation, ct))
            throw new ConcurrentEdit();
        if (Status(route) != Dispatched || stop.ActiveOrderId != stop.OrderId)
            throw new InvalidData("Registre a tentativa em uma parada ativa de uma rota despachada.");
        await work.ReleaseWaterAttemptAsync(stop.OrderId, input.OrderVersion, ct);
        stop.FailedAt = DateTimeOffset.UtcNow;
        stop.FailureOperation = input.Operation;
        stop.FailureActorId = access.User.Id;
        stop.FailureAuthor = access.User.Name;
        stop.FailureReason = reason;
        stop.ActiveOrderId = null;
        route.Version++;
        await SaveAuditAsync(stop.Id, "agua.rota_nao_entregue", ct);
    }

    private async Task<(WaterDeliveryStop[] Stops, WaterDispatchOrder[] Orders)> DispatchOrdersAsync(Guid id, CancellationToken ct)
    {
        var stops = await ReadStopsAsync(id, ct);
        var orders = await work.WaterRouteOrdersAsync(stops.Select(row => row.OrderId).ToArray(), ct);
        var available = (await work.WaterRouteChoicesAsync(id, StopLimit, orders.Select(row => RecordCode.Parse(row.Order.Number, RecordCode.OrderPrefix)!.Value)
            .ToArray(), ct)).ToDictionary(row => row.Order.Id);
        if (stops.Length == 0 || stops.Any(row => !available.TryGetValue(row.OrderId, out var current) || current.SeparationEvent != row.SeparationEventId))
            throw new ConcurrentEdit("Há pedidos fora da separação ou prontos para outra rota. Revise as paradas antes do despacho.");
        return (stops, stops.Select(row => available[row.OrderId]).ToArray());
    }

    private async Task<RoutePlan> PrepareAsync(Guid? id, WaterRouteInput input, CancellationToken ct)
    {
        var day = ValidateDay(input.Day);
        var driver = await RequireCourierAsync(input.Courier, ct);
        var selections = ReadSequence(input.Stops);
        var available = (await work.WaterRouteChoicesAsync(id, StopLimit, selections.Select(row => row.Number).ToArray(), ct))
            .ToDictionary(row => RecordCode.Parse(row.Order.Number, RecordCode.OrderPrefix)!.Value);
        if (selections.Any(row => !available.ContainsKey(row.Number)))
            throw new InvalidData("Selecione apenas pedidos separados, com endereço e disponíveis para esta rota.");
        var vehicle = CompanyService.Text(input.Vehicle, "Veículo", 100, false);
        return new(day, driver.Account, driver.Name, vehicle, ReadDistance(input.Distance),
            selections.Select(row => new PlannedStop(available[row.Number], row.Window)).ToArray());
    }

    private sealed record PlannedStop(WaterDispatchOrder Order, string Window);
    private sealed record RoutePlan(DateOnly Day, Guid CourierId, string Courier, string Vehicle, decimal? Distance, PlannedStop[] Stops);
    internal static (ushort Number, string Window)[] ReadSequence(string? input)
    {
        var lines = CompanyService.Text(input, "Sequência das paradas", 2000).Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (lines.Length is < 1 or > StopLimit) throw new InvalidData("Informe de 1 a 30 paradas.");
        var stops = new List<(ushort, string)>();
        foreach (var line in lines)
        {
            var parts = line.Split('|', StringSplitOptions.TrimEntries);
            if (parts.Length > 2 || RecordCode.Parse(parts[0], RecordCode.OrderPrefix) is not ushort code)
                throw new InvalidData("Informe o código do pedido e, quando necessário, a janela no formato OP001 | 09:00-10:00.");
            var window = parts.Length > 1 ? parts[1] : "";
            if (window.Length > 0)
            {
                var times = window.Split('-', StringSplitOptions.TrimEntries);
                if (times.Length != 2 || !TimeOnly.TryParseExact(times[0], "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var starts)
                    || !TimeOnly.TryParseExact(times[1], "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var ends) || starts >= ends)
                    throw new InvalidData("Use uma janela no formato 09:00-10:00, com início antes do fim.");
                window = string.Join('-', times);
            }
            stops.Add((code, window));
        }
        if (stops.Select(row => row.Item1).Distinct().Count() != stops.Count) throw new InvalidData("Inclua cada pedido uma única vez na rota.");
        return stops.ToArray();
    }

    private static decimal? ReadDistance(string? input)
    {
        if (string.IsNullOrWhiteSpace(input)) return null;
        if (!decimal.TryParse(input.Trim().Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var value)
            || value > 100_000 || value != decimal.Round(value, 3)) throw new InvalidData("Informe uma quilometragem válida com até três casas decimais.");
        return value;
    }

    private static DateOnly ValidateDay(DateOnly? day) => day is { Year: >= 2000 and <= 2100 } valid ? valid : throw new InvalidData("Informe uma data de entrega válida.");
    private async Task<TeamMember> RequireCourierAsync(Guid? id, CancellationToken ct) =>
        (await team.AssigneesAsync(ct)).SingleOrDefault(row => row.Account == id) ?? throw new InvalidData("Selecione um entregador ativo da filial.");
    private async Task LockAsync(CancellationToken ct)
    {
        Require(true);
        if (!await DbScope.LockActiveBranchAsync(db, access.CompanyId, access.BranchId, ct)) throw new MissingRecord();
    }

    private async Task<WaterDeliveryRoute> GetDraftAsync(Guid id, int? version, bool tracking, CancellationToken ct)
    {
        var route = await (tracking ? Routes : Routes.AsNoTracking()).SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
        ValidateDraft(route, version);
        return route;
    }

    private static void ValidateDraft(WaterDeliveryRoute route, int? version)
    {
        if (version.HasValue && route.Version != version) throw new ConcurrentEdit();
        if (route.Cancelled.HasValue || route.Dispatched.HasValue) throw new InvalidData("A rota precisa estar programada para realizar esta ação.");
    }

    private async Task SaveAuditAsync(Guid id, string action, CancellationToken ct)
    {
        audit.Log(id, action);
        await db.SaveChangesAsync(ct);
    }

    private Task<WaterDeliveryStop[]> ReadStopsAsync(Guid id, CancellationToken ct) => Stops.AsNoTracking()
        .Where(row => row.RouteId == id).OrderBy(row => row.Position).ToArrayAsync(ct);

    private WaterDeliveryStop MakeStop(Guid route, PlannedStop selection, int position) => new()
    {
        CompanyId = access.CompanyId, BranchId = access.BranchId, RouteId = route, OrderId = selection.Order.Order.Id,
        ActiveOrderId = selection.Order.Order.Id, Position = position, Address = selection.Order.Address, District = selection.Order.District,
        Window = selection.Window, SeparationEventId = selection.Order.SeparationEvent!.Value
    };

    private WaterRouteStopRow StopRow(WaterDeliveryStop stop, WaterDispatchOrder order) =>
        new(stop.Position, order.Order.Id, order.Order.Number, order.Order.Client, order.Item, order.Quantity,
            stop.District, stop.Address, stop.Window, stop.FailedAt is null && order.RouteRegistered,
            stop.FailedAt is null && order.Delivered, stop.Id, stop.FailedAt is null ? order.Order.Version : 0,
            stop.FailedAt, stop.FailureAuthor, stop.FailureReason,
            access.Unit.Administrator && stop.Id == order.LastFailure?.StopId && !order.Delivered && order.Order.Closed is null && order.Route is null);
    private static string Code(WaterDeliveryRoute row) => RecordCode.Format(row.SequenceNumber, Prefix);
    private static string Status(WaterDeliveryRoute row) => row.Cancelled.HasValue ? Cancelled : row.Completed.HasValue ? Completed
        : row.Dispatched.HasValue ? Dispatched : Planned;
    private static WaterRouteRow Row(WaterDeliveryRoute row) => new(row.Id, Code(row), row.Day, row.CourierId,
        row.Courier, row.Vehicle, row.Distance, Status(row), row.Version, row.Dispatched, row.Completed, row.Cancelled, row.CancelReason);
    internal static WaterDispatchBinding Binding(WaterDeliveryRoute route, WaterDeliveryStop stop) =>
        new(route.Id, Code(route), stop.Position, stop.Address, Status(route), route.Day, stop.Window, route.Courier);
    public static string StopInput(string code, string window) => window.Length > 0 ? $"{code} | {window}" : code;
    private static string Hash<T>(T value) => AccessService.Hash(JsonSerializer.Serialize(value));
    private static string DispatchToken(WaterDeliveryRoute route, WaterDeliveryStop[] stops, WaterDispatchOrder[] orders) =>
        Hash(new { route.Id, route.Version, Stops = stops.Select((row, index) => new { row.Id, row.Position, OrderVersion = orders[index].Order.Version }) });
}
