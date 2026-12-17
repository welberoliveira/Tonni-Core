using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record ExtinguisherRouteTransport(Guid? CarrierId);
public sealed record ExtinguisherRouteInput(Guid Operation, DateOnly? Day, Guid? Technician, string? Distance, string? Stops, int Version = 0,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ExtinguisherRouteTransport? Transport = null);
public sealed record ExtinguisherRouteRow(Guid Id, string Code, DateOnly Day, Guid TechnicianId, string Technician, decimal? Distance,
    string Status, int Version, int Collections, int Deliveries, int Confirmed, string CancelReason, WorkshopRouteCarrier? Carrier = null);
public sealed record ExtinguisherRouteStopRow(int Position, Guid? OrderId, string Order, string Stage, string Client, string Address, string Window,
    Guid? EventId, DateOnly? ConfirmedOn);
public sealed record ExtinguisherRouteDetail(ExtinguisherRouteRow Route, IReadOnlyList<ExtinguisherRouteStopRow> Stops);
public sealed record ExtinguisherRoutePage(IReadOnlyList<ExtinguisherRouteRow> Items, bool More);
public sealed record ExtinguisherRouteChoice(Guid OrderId, ushort Number, string Stage, string Client, string Address, Guid? AssignedId, DateTimeOffset Due);
public sealed record ExtinguisherRouteBinding(Guid Id, string Code, int Position, DateOnly Day, string Address, string Window,
    string Status, string Technician, DateOnly? ConfirmedOn, WorkshopRouteCarrier? Carrier = null);

public sealed class ExtinguisherRouting(TonniDb db, Product product, Access access, AccessService audit, TeamAdministration team, WorkService work)
{
    public const string Title = "Rotas de coleta e entrega";
    public const string Planned = "Programada";
    public const string Dispatched = "Despachada";
    public const string Completed = "Concluída";
    public const string Cancelled = "Cancelada";
    internal const string Collection = "recebimentos";
    internal const string Delivery = "expedicao";
    private const int PageSize = 25;
    private const string Prefix = "RT";
    public static IReadOnlyList<string> States { get; } = [Planned, Dispatched, Completed, Cancelled];

    private IQueryable<ExtinguisherRoute> Routes => db.ExtinguisherRoutes.Where(row => row.CompanyId == access.CompanyId && row.BranchId == access.BranchId);
    private IQueryable<ExtinguisherRouteStop> Stops => db.ExtinguisherRouteStops.Where(row => row.CompanyId == access.CompanyId && row.BranchId == access.BranchId);
    private IQueryable<ExtinguisherRoute> Visible => access.Unit.Administrator
        ? Routes : Routes.Where(row => row.Dispatched != null && row.TechnicianId == access.User.Id);

    public void Require(bool manage = false)
    {
        if (product.Slug != "extintores") throw new MissingRecord();
        access.Require(Permission.Operations);
        if (manage) access.RequireAdmin();
    }

    public async Task<ExtinguisherRoutePage> ListAsync(DateOnly? day, string? status, string? search, int page, CancellationToken ct, Guid? carrier = null)
    {
        Require();
        var query = Visible.AsNoTracking();
        if (day.HasValue) query = query.Where(row => row.Day == day.Value);
        if (carrier.HasValue) query = query.Where(row => row.CarrierId == carrier.Value);
        query = status switch
        {
            null or "" => query,
            Planned => query.Where(row => row.Dispatched == null && row.Cancelled == null),
            Dispatched => query.Where(row => row.Dispatched != null && row.Completed == null && row.Cancelled == null),
            Completed => query.Where(row => row.Completed != null),
            Cancelled => query.Where(row => row.Cancelled != null),
            _ => throw new InvalidData("Selecione uma situação da rota.")
        };
        var term = CompanyService.Text(search, "Busca", 150, false);
        if (term.Length > 0)
        {
            var code = RecordCode.Parse(term, Prefix);
            query = query.Where(row => row.SequenceNumber == code || row.Technician.Contains(term)
                || row.CarrierName != null && row.CarrierName.Contains(term));
        }
        var rows = await query.OrderByDescending(row => row.Day).ThenByDescending(row => row.SequenceNumber)
            .Skip((Math.Clamp(page, 1, 10000) - 1) * PageSize).Take(PageSize + 1)
            .Select(row => new
            {
                Route = row,
                Collections = Stops.Count(stop => stop.RouteId == row.Id && stop.Stage == Collection),
                Deliveries = Stops.Count(stop => stop.RouteId == row.Id && stop.Stage == Delivery),
                Confirmed = Stops.Count(stop => stop.RouteId == row.Id && stop.EventId != null)
            }).ToArrayAsync(ct);
        return new(rows.Take(PageSize).Select(row => Row(row.Route, row.Collections, row.Deliveries, row.Confirmed)).ToArray(), rows.Length > PageSize);
    }

    public async Task<ExtinguisherRouteDetail> DetailAsync(Guid id, CancellationToken ct)
    {
        Require();
        var route = await Visible.AsNoTracking().SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
        var stops = await (from stop in Stops.AsNoTracking()
                           join order in db.Orders.AsNoTracking() on new { stop.CompanyId, stop.BranchId, Id = stop.OrderId }
                               equals new { order.CompanyId, order.BranchId, order.Id }
                           where stop.RouteId == id
                           orderby stop.Position
                           select new { Stop = stop, order.SequenceNumber, order.AssignedId }).ToArrayAsync(ct);
        return new(Row(route, stops.Count(row => row.Stop.Stage == Collection), stops.Count(row => row.Stop.Stage == Delivery),
            stops.Count(row => row.Stop.EventId.HasValue)), stops.Select(row => new ExtinguisherRouteStopRow(row.Stop.Position,
                access.Unit.Administrator || row.AssignedId == access.User.Id ? row.Stop.OrderId : null,
                RecordCode.Format(row.SequenceNumber, RecordCode.OrderPrefix), row.Stop.Stage, row.Stop.Client, row.Stop.Address,
                row.Stop.Window, row.Stop.EventId, row.Stop.ConfirmedOn)).ToArray());
    }

    public Task<IReadOnlyList<ExtinguisherRouteChoice>> ChoicesAsync(Guid? route, CancellationToken ct)
    {
        Require(true);
        return work.ExtinguisherRouteChoicesAsync(route, null, ct);
    }

    public async Task<Guid> SaveAsync(Guid? id, ExtinguisherRouteInput input, CancellationToken ct)
    {
        await LockAsync(ct);
        if (!id.HasValue && input.Operation == Guid.Empty) throw new InvalidData("Identifique o envio da rota.");
        var submission = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(input)));
        if (!id.HasValue && await Routes.AsNoTracking().SingleOrDefaultAsync(row => row.OperationId == input.Operation, ct) is { } saved)
        {
            if (saved.Submission != submission) throw new ConcurrentEdit("Este envio já criou uma rota com outros dados.");
            return saved.Id;
        }
        var route = id.HasValue ? await FindAsync(id.Value, input.Version, ct) : new ExtinguisherRoute
        {
            CompanyId = access.CompanyId, BranchId = access.BranchId, OperationId = input.Operation, Submission = submission
        };
        if (Status(route) != Planned) throw new InvalidData("Edite apenas rotas programadas.");
        if (input.Day is not { Year: >= 2000 and <= 2100 } day) throw new InvalidData("Informe uma data válida para a rota.");
        var technician = await TechnicianAsync(input.Technician, ct);
        var distance = ReadDistance(input.Distance);
        if (input.Transport is { } transport && route.CarrierId != transport.CarrierId)
            AssignCarrier(route, transport.CarrierId is Guid carrier ? await WorkshopCarriers.ForRouteAsync(db, route.CompanyId, route.BranchId, carrier, ct) : null);
        var selections = ParseStops(input.Stops);
        var choices = (await work.ExtinguisherRouteChoicesAsync(id, selections.Select(row => row.Number).ToArray(), ct))
            .ToDictionary(row => row.Number);
        var stops = selections.Select((row, index) =>
        {
            if (!choices.TryGetValue(row.Number, out var order) || row.Stage != order.Stage)
                throw new InvalidData($"Confira a etapa e a disponibilidade da ordem {RecordCode.Format(row.Number, RecordCode.OrderPrefix)}.");
            return new ExtinguisherRouteStop
            {
                CompanyId = route.CompanyId, BranchId = route.BranchId, RouteId = route.Id,
                Position = index + 1, OrderId = order.OrderId, ActiveOrderId = order.OrderId, Stage = order.Stage,
                Client = order.Client,
                Address = CompanyService.Text((row.Address.Length > 0 ? row.Address : order.Address).ReplaceLineEndings(" "), "Endereço da parada", 600),
                Window = row.Window
            };
        }).ToArray();
        if (id.HasValue)
        {
            db.ExtinguisherRouteStops.RemoveRange(await ReadStopsAsync(route.Id, ct));
            await db.SaveChangesAsync(ct);
            route.Version++;
        }
        else db.ExtinguisherRoutes.Add(route);
        route.Day = day;
        route.TechnicianId = technician.Account;
        route.Technician = technician.Name;
        route.Distance = distance;
        db.ExtinguisherRouteStops.AddRange(stops);
        await SaveAuditAsync(route.Id, id.HasValue ? "oficina.rota_editar" : "oficina.rota_criar", ct);
        return route.Id;
    }

    public async Task DispatchAsync(Guid id, int version, CancellationToken ct)
    {
        await LockAsync(ct);
        var route = await FindAsync(id, version, ct);
        if (Status(route) != Planned) throw new InvalidData("Despache uma rota programada.");
        await TechnicianAsync(route.TechnicianId, ct);
        var carrier = route.CarrierId is Guid selected ? await WorkshopCarriers.ForRouteAsync(db, route.CompanyId, route.BranchId, selected, ct) : null;
        var stops = await ReadStopsAsync(id, ct);
        var orders = await db.Orders.AsNoTracking().Where(row => row.CompanyId == access.CompanyId && row.BranchId == access.BranchId
            && db.ExtinguisherRouteStops.Any(stop => stop.RouteId == id && stop.OrderId == row.Id)).ToArrayAsync(ct);
        var choices = (await work.ExtinguisherRouteChoicesAsync(id, orders.Select(row => row.SequenceNumber).ToArray(), ct))
            .ToDictionary(row => row.OrderId);
        foreach (var stop in stops)
        {
            if (!choices.TryGetValue(stop.OrderId, out var order) || order.Stage != stop.Stage)
                throw new InvalidData("Uma parada mudou de etapa ou deixou de estar disponível. Revise a programação.");
            if (order.AssignedId != route.TechnicianId)
                throw new InvalidData($"Atribua {RecordCode.Format(order.Number, RecordCode.OrderPrefix)} ao responsável da rota antes de despachar.");
        }
        AssignCarrier(route, carrier);
        route.Dispatched = DateTimeOffset.UtcNow;
        route.Version++;
        await SaveAuditAsync(id, "oficina.rota_despachar", ct);
    }

    public async Task CancelAsync(Guid id, int version, string? reason, CancellationToken ct)
    {
        await LockAsync(ct);
        var route = await FindAsync(id, version, ct);
        if (route.Completed.HasValue || route.Cancelled.HasValue) throw new InvalidData("A rota está encerrada.");
        var explanation = CompanyService.Text(reason, "Motivo do cancelamento", 300);
        foreach (var stop in await ReadStopsAsync(id, ct)) stop.ActiveOrderId = null;
        route.CancelReason = explanation;
        route.Cancelled = DateTimeOffset.UtcNow;
        route.Version++;
        await SaveAuditAsync(id, "oficina.rota_cancelar", ct);
    }

    public async Task CompleteAsync(Guid id, int version, CancellationToken ct)
    {
        await LockAsync(ct);
        var route = await FindAsync(id, version, ct);
        if (Status(route) != Dispatched) throw new InvalidData("Despache a rota antes de encerrá-la.");
        var stops = await ReadStopsAsync(id, ct);
        if (stops.Length == 0 || stops.Any(row => !row.EventId.HasValue))
            throw new InvalidData("Confirme todas as paradas nas etapas de coleta ou entrega antes de concluir.");
        route.Completed = DateTimeOffset.UtcNow;
        route.Version++;
        await SaveAuditAsync(id, "oficina.rota_concluir", ct);
    }

    internal static bool IsStage(string stage) => stage is Collection or Delivery;
    public static string Kind(string stage) => stage == Collection ? "Coleta" : "Entrega";
    public static string Status(ExtinguisherRoute row) => row.Cancelled.HasValue ? Cancelled : row.Completed.HasValue ? Completed
        : row.Dispatched.HasValue ? Dispatched : Planned;
    internal static string Code(ExtinguisherRoute row) => RecordCode.Format(row.SequenceNumber, Prefix);

    private static ExtinguisherRouteRow Row(ExtinguisherRoute row, int collections, int deliveries, int confirmed) =>
        new(row.Id, Code(row), row.Day, row.TechnicianId, row.Technician, row.Distance, Status(row), row.Version,
            collections, deliveries, confirmed, row.CancelReason, Carrier(row));

    internal static WorkshopRouteCarrier? Carrier(ExtinguisherRoute route) => route.CarrierId is Guid id && route.CarrierName is { } name
        ? new(id, name, route.CarrierPhone) : null;

    private static void AssignCarrier(ExtinguisherRoute route, WorkshopRouteCarrier? carrier)
    {
        route.CarrierId = carrier?.Id;
        route.CarrierName = carrier?.Name;
        route.CarrierPhone = carrier?.Phone;
    }

    public static string StopLine(string stage, string order, string window, string address) =>
        $"{Kind(stage)} | {order} | {window} | {address}";

    private sealed record StopSelection(ushort Number, string Stage, string Window, string Address);

    private static StopSelection[] ParseStops(string? input)
    {
        var lines = (input ?? "").Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (lines.Length is < 1 or > 30) throw new InvalidData("Inclua de uma a 30 paradas.");
        var stops = new List<StopSelection>(lines.Length);
        foreach (var line in lines)
        {
            var fields = line.Split('|', 4, StringSplitOptions.TrimEntries);
            var stage = fields[0] switch { "Coleta" => Collection, "Entrega" => Delivery, _ => null };
            if (fields.Length < 2 || stage is null || RecordCode.Parse(fields[1], RecordCode.OrderPrefix) is not ushort number)
                throw new InvalidData("Use o formato Coleta | OP001 | 09:00-10:00 | Endereço, ou comece a linha com Entrega.");
            var window = fields.Length > 2 ? fields[2] : "";
            if (window.Length > 0)
            {
                var times = window.Split('-', StringSplitOptions.TrimEntries);
                if (times.Length != 2 || !TimeOnly.TryParseExact(times[0], "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var start)
                    || !TimeOnly.TryParseExact(times[1], "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var end) || start >= end)
                    throw new InvalidData("Use uma janela no formato 09:00-10:00, com início antes do fim.");
                window = string.Join('-', times);
            }
            stops.Add(new(number, stage, window, fields.Length > 3 ? fields[3] : ""));
        }
        if (stops.Select(row => row.Number).Distinct().Count() != stops.Count) throw new InvalidData("Inclua cada ordem uma única vez na rota.");
        return stops.ToArray();
    }

    private static decimal? ReadDistance(string? input)
    {
        if (string.IsNullOrWhiteSpace(input)) return null;
        if (!decimal.TryParse(input.Trim().Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var distance)
            || distance > 100_000 || distance != decimal.Round(distance, 3))
            throw new InvalidData("Informe uma quilometragem válida com até três casas decimais.");
        return distance;
    }

    private Task<ExtinguisherRouteStop[]> ReadStopsAsync(Guid id, CancellationToken ct) =>
        Stops.Where(row => row.RouteId == id).OrderBy(row => row.Position).ToArrayAsync(ct);

    private async Task<TeamMember> TechnicianAsync(Guid? id, CancellationToken ct) =>
        (await team.AssigneesAsync(ct)).SingleOrDefault(row => row.Account == id)
        ?? throw new InvalidData("Selecione um responsável ativo com acesso a operações nesta filial.");

    private async Task<ExtinguisherRoute> FindAsync(Guid id, int version, CancellationToken ct)
    {
        var route = await Routes.SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
        if (route.Version != version) throw new ConcurrentEdit();
        return route;
    }

    private async Task LockAsync(CancellationToken ct)
    {
        Require(true);
        if (!await DbScope.LockActiveBranchAsync(db, access.CompanyId, access.BranchId, ct)) throw new MissingRecord();
    }

    private async Task SaveAuditAsync(Guid id, string action, CancellationToken ct)
    {
        audit.Log(id, action);
        await db.SaveChangesAsync(ct);
    }
}
