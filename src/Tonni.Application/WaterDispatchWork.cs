using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record WaterDispatchOrder(WorkSummary Order, string Item, int Quantity, string Separator, string Address,
    string District, Guid? SeparationEvent, bool RouteRegistered, bool Delivered, WaterDispatchBinding? Route,
    WaterFailedAttempt? LastFailure);
public sealed record WaterDispatchBinding(Guid Id, string Code, int Position, string Address, string Status,
    DateOnly Day, string Window, string Courier);
public sealed record WaterFailedAttempt(Guid StopId, Guid RouteId, string RouteCode, DateTimeOffset Date, string Reason, bool MayOpenRoute);
public sealed record WaterSeparationPreview(string Item, int Quantity, int Available, int Remaining, string Separator);
public sealed record WaterSeparationQueue(IReadOnlyList<WaterDispatchOrder> Items, bool More);

public sealed partial class WorkService
{
    private const string ToSeparate = "A separar";
    private const string Separated = "Separado";
    private const string Dispatched = "Despachado";
    public static IReadOnlyList<string> WaterSeparationStates { get; } = [ToSeparate, Separated, Dispatched, WaterDeliveryRouting.RetryWaiting];

    public async Task<WaterSeparationQueue> WaterSeparationQueueAsync(string? status, string? search, int page,
        CancellationToken ct)
    {
        RequireWaterDispatch();
        if (status is not null and not "" && !WaterSeparationStates.Contains(status))
            throw new InvalidData("Selecione uma situação da separação.");
        var query = Visible().Where(row => !row.Archived);
        var applied = db.WorkEvents.Where(row => row.CompanyId == access.CompanyId && row.BranchId == access.BranchId && !row.Held);
        var sent = from stop in db.WaterDeliveryStops
                   join route in db.WaterDeliveryRoutes on stop.RouteId equals route.Id
                   where stop.CompanyId == access.CompanyId && stop.BranchId == access.BranchId && stop.ActiveOrderId != null
                       && route.Dispatched != null
                   select stop.OrderId;
        if (status is null or "" or ToSeparate)
            query = query.Where(row => row.Closed == null).Where(AtStages(await LayoutsAsync(ct), stage => stage.Key == "separacao"));
        else
        {
            query = query.Where(row => applied.Any(evt => evt.OrderId == row.Id && evt.Stage == "separacao"));
            var failures = FailedWaterStops().Select(row => row.OrderId);
            query = status switch
            {
                Separated => query.Where(row => !failures.Contains(row.Id) && !sent.Contains(row.Id)
                    && !applied.Any(evt => evt.OrderId == row.Id && evt.Stage == "rotas")),
                WaterDeliveryRouting.RetryWaiting => query.Where(row => failures.Contains(row.Id) && !sent.Contains(row.Id)
                    && row.Closed == null && !applied.Any(evt => evt.OrderId == row.Id && evt.Stage == "entregas")),
                _ => query.Where(row => sent.Contains(row.Id) || !failures.Contains(row.Id)
                    && applied.Any(evt => evt.OrderId == row.Id && evt.Stage == "rotas"))
            };
        }
        const int pageSize = WaterDeliveryRouting.PageSize;
        var orders = await ListAsync(query, search, (Math.Clamp(page, 1, 10000) - 1) * pageSize, pageSize + 1, ct, false);
        return new(await WaterDispatchRowsAsync(orders.Take(pageSize).ToArray(), ct), orders.Count > pageSize);
    }

    internal async Task<IReadOnlyList<WaterDispatchOrder>> WaterRouteChoicesAsync(Guid? currentRoute, int limit,
        ushort[]? numbers, CancellationToken ct)
    {
        RequireWaterDispatch();
        if (numbers is { Length: 0 }) return [];
        var layouts = await LayoutsAsync(ct);
        var active = Visible().Where(row => !row.Archived && row.Closed == null);
        var failures = FailedWaterStops().Select(row => row.OrderId);
        var query = active.Where(AtStages(layouts, stage => stage.Key == "rotas"))
            .Union(active.Where(AtStages(layouts, stage => stage.Key == "entregas")).Where(row => failures.Contains(row.Id)));
        if (numbers is not null) query = query.Where(row => numbers.Contains(row.SequenceNumber));
        var stops = db.WaterDeliveryStops.Where(row => row.CompanyId == access.CompanyId && row.BranchId == access.BranchId
            && row.ActiveOrderId.HasValue && (currentRoute == null || row.RouteId != currentRoute));
        query = query.Where(order => !stops.Any(stop => stop.OrderId == order.Id));
        var orders = await ListAsync(query, null, 0, limit, ct, false);
        return (await WaterDispatchRowsAsync(orders, ct)).Where(row => row.SeparationEvent.HasValue && row.Address.Length > 0).ToArray();
    }

    internal async Task<IReadOnlyList<WaterDispatchOrder>> WaterRouteOrdersAsync(Guid[] ids, CancellationToken ct, Guid[]? failedHistory = null)
    {
        RequireWaterDispatch();
        if (ids.Length == 0) return [];
        var visible = Visible().Where(row => ids.Contains(row.Id));
        if (!access.Unit.Administrator && failedHistory is { Length: > 0 })
            visible = visible.Union(db.Orders.Where(row => row.CompanyId == access.CompanyId && row.BranchId == access.BranchId
                && failedHistory.Contains(row.Id)));
        var open = await ListAsync(visible, null, 0, ids.Length, ct, false);
        var archived = await ListAsync(visible, null, 0, ids.Length, ct, true);
        return await WaterDispatchRowsAsync(open.Concat(archived).ToArray(), ct);
    }

    public async Task<WaterDispatchOrder> WaterDispatchOrderAsync(Guid id, CancellationToken ct) =>
        (await WaterRouteOrdersAsync([id], ct)).SingleOrDefault() ?? throw new MissingRecord();

    private async Task<IReadOnlyList<WaterDispatchOrder>> WaterDispatchRowsAsync(IReadOnlyList<WorkSummary> orders, CancellationToken ct)
    {
        if (orders.Count == 0) return [];
        var ids = orders.Select(row => row.Id).ToArray();
        var events = await db.WorkEvents.AsNoTracking().Where(row => row.CompanyId == access.CompanyId && row.BranchId == access.BranchId
            && ids.Contains(row.OrderId) && !row.Held && !row.Clinical && new[] { "produtos", "pedidos", "separacao", "rotas", "entregas" }.Contains(row.Stage))
            .Select(row => new { row.Id, row.OrderId, row.Stage, row.Values, row.ResultVersion }).ToListAsync(ct);
        var grouped = events.OrderByDescending(row => row.ResultVersion).ToLookup(row => (row.OrderId, row.Stage));
        var addresses = await (from order in Visible().AsNoTracking()
            join unit in db.ClientUnits.AsNoTracking() on order.ClientUnitId equals unit.Id
            where ids.Contains(order.Id)
            select new { order.Id, unit.Address }).ToDictionaryAsync(row => row.Id, row => row.Address, ct);
        var linked = await (from stop in db.WaterDeliveryStops.AsNoTracking()
            join route in db.WaterDeliveryRoutes.AsNoTracking() on stop.RouteId equals route.Id
            where stop.CompanyId == access.CompanyId && stop.BranchId == access.BranchId && stop.ActiveOrderId != null && ids.Contains(stop.OrderId)
            select new { stop, route }).ToDictionaryAsync(row => row.stop.OrderId, row => WaterDeliveryRouting.Binding(row.route, row.stop), ct);
        var failures = (await ReadWaterFailures(ids).ToArrayAsync(ct)).ToLookup(row => row.OrderId);
        return orders.Select(order =>
        {
            var productValues = Parse(grouped[(order.Id, "produtos")].FirstOrDefault()?.Values ?? "{}");
            var sale = Parse(grouped[(order.Id, "pedidos")].FirstOrDefault()?.Values ?? "{}");
            var separation = grouped[(order.Id, "separacao")].FirstOrDefault();
            var data = Parse(separation?.Values ?? "{}");
            var address = sale.GetValueOrDefault("destino_pedido") ?? addresses.GetValueOrDefault(order.Id) ?? "";
            return new WaterDispatchOrder(order, productValues.GetValueOrDefault("produto") ?? "", OrderedWaterQuantity(sale),
                data.GetValueOrDefault("separador") ?? "", address, sale.GetValueOrDefault("bairro_pedido") ?? "", separation?.Id,
                grouped[(order.Id, "rotas")].Any(), grouped[(order.Id, "entregas")].Any(), linked.GetValueOrDefault(order.Id),
                failures[order.Id].FirstOrDefault()?.Failure);
        }).ToArray();
    }

    public async Task<WaterSeparationPreview> PreviewWaterSeparationAsync(Guid id, int version, int quantity, string? separator, CancellationToken ct)
    {
        RequireWaterDispatch();
        var view = await GetAsync(id, false, ct);
        if (view.Order.Version != version) throw new ConcurrentEdit();
        if (view.Next?.Key != "separacao" || !view.CanAdvance) throw new AccessDenied();
        var item = await WaterStockAsync(view.Order, ct);
        var sale = await WaterEventAsync(id, "pedidos", ct);
        CheckWaterSeparation(quantity, OrderedWaterQuantity(sale), item.Balance);
        if (!item.Active) throw new InvalidData("Restaure o produto antes de separar o pedido.");
        return new($"{item.Code} · {item.Name}", quantity, item.Balance, item.Balance - quantity,
            CompanyService.Text(separator, "Responsável pela separação", 300));
    }

    private static void CheckWaterSeparation(int quantity, int expected, int balance)
    {
        if (quantity < 1 || quantity != expected || quantity > balance)
            throw new InvalidData("A separação deve corresponder ao pedido e caber no saldo disponível.");
    }

    internal async Task AssignWaterCourierAsync(Guid id, int version, Guid courier, bool retry, CancellationToken ct)
    {
        RequireWaterDispatch();
        access.RequireAdmin();
        var order = await Visible().SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
        if (order.Version != version || order.Archived || order.Closed.HasValue || await HasPendingApprovalAsync(id, ct))
            throw new ConcurrentEdit("Confira o andamento e as aprovações do pedido antes de despachar.");
        await ValidateAssignmentAsync(courier, ct);
        if (order.AssignedId == courier && !retry) return;
        order.AssignedId = courier;
        order.Version++;
        security.Log(id, "agua.rota_atribuir_entregador");
        await db.SaveChangesAsync(ct);
    }

    internal async Task ReleaseWaterAttemptAsync(Guid id, int version, CancellationToken ct)
    {
        RequireWaterDispatch();
        var order = await Visible().SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
        if (order.Version != version || await HasPendingApprovalAsync(id, ct)) throw new ConcurrentEdit();
        var layout = (await LayoutsAsync(ct)).GetValueOrDefault(order.WorkflowVersion) ?? product.Stages;
        if (order.Archived || order.Closed.HasValue || order.Step >= layout.Length || layout[order.Step].Key is not ("rotas" or "entregas"))
            throw new InvalidData("A parada já foi concluída ou o pedido não está disponível para entrega.");
        order.Version++;
    }

    private IQueryable<WaterDeliveryStop> FailedWaterStops() => db.WaterDeliveryStops.AsNoTracking()
        .Where(row => row.CompanyId == access.CompanyId && row.BranchId == access.BranchId && row.FailedAt != null);

    private sealed record WaterFailureRow(Guid OrderId, WaterFailedAttempt Failure);

    private IQueryable<WaterFailureRow> ReadWaterFailures(Guid[] orderIds) =>
        from stop in FailedWaterStops()
        join route in db.WaterDeliveryRoutes.AsNoTracking() on stop.RouteId equals route.Id
        where orderIds.Contains(stop.OrderId)
        orderby stop.FailedAt descending, route.SequenceNumber descending
        select new WaterFailureRow(stop.OrderId, new WaterFailedAttempt(stop.Id, route.Id,
            RecordCode.Format(route.SequenceNumber, "RT"), stop.FailedAt!.Value, stop.FailureReason!,
            access.Unit.Administrator || route.CourierId == access.User.Id));

    private static string? WaterDispatchBlock(string? stage, WaterDispatchBinding? dispatch, bool hasFailure)
    {
        if (stage is not ("rotas" or "entregas")) return null;
        if (hasFailure && dispatch?.Status != WaterDeliveryRouting.Dispatched)
            return "Programe e despache uma nova tentativa antes de registrar a entrega.";
        return dispatch?.Status == WaterDeliveryRouting.Planned ? "Despache a rota antes de confirmar a parada." : null;
    }

    private void RequireWaterDispatch()
    {
        if (product.Slug != "agua-e-gas") throw new MissingRecord();
        access.Require(Permission.Operations);
    }

    private async Task<WaterDispatchBinding?> ActiveWaterDispatchAsync(WorkOrder order, CancellationToken ct)
    {
        if (product.Slug != "agua-e-gas") return null;
        var result = await (from stop in db.WaterDeliveryStops.AsNoTracking()
            join route in db.WaterDeliveryRoutes.AsNoTracking() on stop.RouteId equals route.Id
            where stop.CompanyId == order.CompanyId && stop.BranchId == order.BranchId && stop.ActiveOrderId == order.Id
            select new { route, stop }).SingleOrDefaultAsync(ct);
        return result is null ? null : WaterDeliveryRouting.Binding(result.route, result.stop);
    }

    public static string WaterQuantityInput(int quantity) => quantity.ToString(CultureInfo.InvariantCulture);
    private static int OrderedWaterQuantity(Dictionary<string, string> data) =>
        int.TryParse(data.GetValueOrDefault("quantidade"), NumberStyles.None, CultureInfo.InvariantCulture, out var quantity) ? quantity : 0;
}
