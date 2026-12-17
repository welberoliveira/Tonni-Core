using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

public sealed partial class WorkService
{
    private const string ExtinguisherRouteStamp = "__rota_oficina";

    internal async Task<IReadOnlyList<ExtinguisherRouteChoice>> ExtinguisherRouteChoicesAsync(Guid? route, ushort[]? numbers, CancellationToken ct,
        DateOnly? due = null, Guid[]? selected = null, int limit = 100)
    {
        if (product.Slug != "extintores") throw new MissingRecord();
        if (numbers is { Length: 0 }) return [];
        const string intake = ExtinguisherRouting.Collection;
        const string delivery = ExtinguisherRouting.Delivery;
        var layouts = await LayoutsAsync(ct);
        var orders = Visible().AsNoTracking().Where(row => !row.Archived && row.Closed == null);
        if (numbers is not null) orders = orders.Where(row => numbers.Contains(row.SequenceNumber));
        if (selected is not null) orders = orders.Where(row => selected.Contains(row.Id));
        if (due is DateOnly day)
        {
            var start = DueAt(day.AddDays(-1)).AddMinutes(1);
            var end = DueAt(day).AddMinutes(1);
            orders = orders.Where(row => row.Due >= start && row.Due < end);
        }
        var reserved = db.ExtinguisherRouteStops.Where(row => row.CompanyId == access.CompanyId && row.BranchId == access.BranchId
            && row.ActiveOrderId != null && (!route.HasValue || row.RouteId != route.Value));
        var receipts = db.ExtinguisherReceipts.Where(row => row.CompanyId == access.CompanyId && row.BranchId == access.BranchId);
        var approvals = db.WorkApprovals.Where(row => row.CompanyId == access.CompanyId && row.BranchId == access.BranchId && row.Approved == null);
        var available = orders.Where(order => !reserved.Any(stop => stop.OrderId == order.Id) && !approvals.Any(row => row.OrderId == order.Id));
        var collections = available.Where(AtStages(layouts, stage => stage.Key == intake))
            .Where(order => !receipts.Any(receipt => receipt.OrderId == order.Id));
        var deliveries = available.Where(AtStages(layouts, stage => stage.Key == delivery))
            .Where(order => receipts.Any(receipt => receipt.OrderId == order.Id && receipt.BatchedOn != null && receipt.ReleasedOn == null));
        var assigned = collections.Select(order => new { order.Id, order.SequenceNumber, order.AssignedId, order.ClientUnitId, order.Due, Stage = intake })
            .Concat(deliveries.Select(order => new { order.Id, order.SequenceNumber, order.AssignedId, order.ClientUnitId, order.Due, Stage = delivery }));
        return await (from row in assigned
                      join unit in db.ClientUnits.AsNoTracking() on row.ClientUnitId equals unit.Id
                      join client in db.Clients.AsNoTracking() on unit.ClientId equals client.Id
                      let address = OpeningRecords.AsNoTracking().Where(item => item.OrderId == row.Id && item.ClientUnitId == unit.Id)
                          .Select(item => item.Address).FirstOrDefault() ?? unit.Address
                      orderby row.SequenceNumber descending
                      select new ExtinguisherRouteChoice(row.Id, row.SequenceNumber, row.Stage, client.Name, address, row.AssignedId, row.Due))
            .Take(numbers?.Length ?? selected?.Length ?? limit).ToArrayAsync(ct);
    }

    private async Task<(ExtinguisherRoute Route, ExtinguisherRouteStop Stop)?> ActiveExtinguisherStopAsync(WorkOrder order, bool tracking, CancellationToken ct)
    {
        if (product.Slug != "extintores") return null;
        var routes = tracking ? db.ExtinguisherRoutes : db.ExtinguisherRoutes.AsNoTracking();
        var stops = tracking ? db.ExtinguisherRouteStops : db.ExtinguisherRouteStops.AsNoTracking();
        var result = await (from stop in stops
                            join route in routes on new { stop.CompanyId, stop.BranchId, Id = stop.RouteId }
                                equals new { route.CompanyId, route.BranchId, route.Id }
                            where stop.CompanyId == order.CompanyId && stop.BranchId == order.BranchId && stop.ActiveOrderId == order.Id
                            select new { Route = route, Stop = stop }).SingleOrDefaultAsync(ct);
        return result is null ? null : (result.Route, result.Stop);
    }

    public async Task<ExtinguisherRouteBinding?> ExtinguisherRouteForStageAsync(Guid id, string stage, CancellationToken ct)
    {
        if (product.Slug != "extintores" || !ExtinguisherRouting.IsStage(stage)) return null;
        var rows = from order in Visible().AsNoTracking()
                   join stop in db.ExtinguisherRouteStops.AsNoTracking() on new { order.CompanyId, order.BranchId, OrderId = order.Id }
                       equals new { stop.CompanyId, stop.BranchId, stop.OrderId }
                   join route in db.ExtinguisherRoutes.AsNoTracking() on new { stop.CompanyId, stop.BranchId, Id = stop.RouteId }
                       equals new { route.CompanyId, route.BranchId, route.Id }
                   where order.Id == id && stop.Stage == stage && (stop.ActiveOrderId != null || stop.EventId != null)
                       && (access.Unit.Administrator || route.TechnicianId == access.User.Id && route.Dispatched != null)
                   orderby stop.ActiveOrderId != null descending, route.SequenceNumber descending
                   select new { Route = route, Stop = stop };
        var match = await rows.FirstOrDefaultAsync(ct);
        return match is null ? null : new(match.Route.Id, ExtinguisherRouting.Code(match.Route), match.Stop.Position,
            match.Route.Day, match.Stop.Address, match.Stop.Window, ExtinguisherRouting.Status(match.Route), match.Route.Technician, match.Stop.ConfirmedOn,
            ExtinguisherRouting.Carrier(match.Route));
    }

    private async Task BindExtinguisherStopAsync(WorkOrder order, string stage, Dictionary<string, string> values, CancellationToken ct)
    {
        if (await ActiveExtinguisherStopAsync(order, false, ct) is not { } binding || binding.Stop.Stage != stage) return;
        ValidateExtinguisherStop(order, binding.Route, binding.Stop, values);
        values[ExtinguisherRouteStamp] = binding.Stop.Id.ToString("D");
    }

    private async Task ConfirmExtinguisherStopAsync(WorkOrder order, WorkEvent entry, Dictionary<string, string> values, CancellationToken ct)
    {
        var active = await ActiveExtinguisherStopAsync(order, true, ct);
        if (active is not { } binding || binding.Stop.Stage != entry.Stage)
        {
            if (values.ContainsKey(ExtinguisherRouteStamp)) throw new ConcurrentEdit("A parada mudou. Devolva a aprovação e registre a etapa novamente.");
            return;
        }
        if (values.GetValueOrDefault(ExtinguisherRouteStamp) != binding.Stop.Id.ToString("D"))
            throw new ConcurrentEdit("A parada mudou. Devolva a aprovação e registre a etapa novamente.");
        ValidateExtinguisherStop(order, binding.Route, binding.Stop, values);
        binding.Stop.ActiveOrderId = null;
        binding.Stop.EventId = entry.Id;
        binding.Stop.ConfirmedOn = WorkshopDate(values["data"]);
        binding.Route.Version++;
        security.Log(binding.Route.Id, "oficina.rota_confirmar_parada");
    }

    private static void ValidateExtinguisherStop(WorkOrder order, ExtinguisherRoute route, ExtinguisherRouteStop stop, Dictionary<string, string> values)
    {
        if (ExtinguisherRouting.Status(route) != ExtinguisherRouting.Dispatched)
            throw new InvalidData("Despache a rota antes de registrar a parada.");
        if (order.AssignedId != route.TechnicianId) throw new ConcurrentEdit("Confira o responsável da ordem e da rota.");
        var day = WorkshopDate(values["data"]);
        if (day < route.Day || day > ClimateAgenda.LocalDay(DateTimeOffset.UtcNow))
            throw new InvalidData("A data da parada deve estar entre a data programada da rota e hoje.");
        if (stop.Stage == ExtinguisherRouting.Collection && (!values.ContainsKey("equipamentos")
            || values.GetValueOrDefault("origem") != "Coleta externa" || values.GetValueOrDefault("ponto") != stop.Address))
            throw new InvalidData("Confirme a coleta externa no endereço da parada e informe os extintores recebidos.");
    }
}
