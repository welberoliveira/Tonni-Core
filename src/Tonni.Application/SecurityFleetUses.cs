using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record SecurityFleetUseChoices(SecurityFleetChoice[] Vehicles, SecurityFleetChoice[] Drivers, SecurityFleetChoice[] Orders, Guid CurrentDriver);

public sealed partial class SecurityFleet
{
    private IQueryable<WorkOrder> VisibleOrders => Administrator ? Orders : Orders.Where(row => row.AssignedId == access.User.Id);

    public async Task<SecurityFleetUseChoices> UseChoicesAsync(Guid? order, CancellationToken ct)
    {
        Require();
        var driver = access.User.Id;
        if (order.HasValue)
            driver = await VisibleOrders.AsNoTracking().Where(row => row.Id == order && !row.Archived)
                .Select(row => row.AssignedId).SingleOrDefaultAsync(ct) ?? throw new MissingRecord();
        var vehicles = await Vehicles.AsNoTracking().Where(row => row.Active).OrderBy(row => row.Name).ThenBy(row => row.Plate)
            .Select(row => new SecurityFleetChoice(row.Id, row.Name + " · " + row.Plate)).ToArrayAsync(ct);
        var staff = await (from member in Local(db.Memberships).AsNoTracking()
                           join account in db.Accounts.AsNoTracking() on member.AccountId equals account.Id
                           where member.Active && account.Active && (Administrator || account.Id == access.User.Id)
                           orderby account.Name, account.Id
                           select new { account.Id, account.Name, member.Permissions }).ToArrayAsync(ct);
        var orders = VisibleOrders.AsNoTracking().Where(row => !row.Archived && row.AssignedId.HasValue);
        var recent = await orders.OrderByDescending(row => row.Id == order).ThenByDescending(row => row.SequenceNumber).Take(60)
            .Select(row => new { row.Id, row.SequenceNumber, row.Title }).ToArrayAsync(ct);
        return new(vehicles, staff.Where(row => row.Permissions.Contains(Permission.Operations))
            .Select(row => new SecurityFleetChoice(row.Id, row.Name)).ToArray(),
            recent.Select(row => new SecurityFleetChoice(row.Id, RecordCode.Format(row.SequenceNumber, RecordCode.OrderPrefix) + " · " + row.Title)).ToArray(),
            driver);
    }

    public async Task<SecurityFleetOrder> OrderAsync(Guid id, CancellationToken ct)
    {
        var state = await StateAsync(ct);
        var order = await VisibleOrders.AsNoTracking().SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
        var query = VisibleUses.AsNoTracking().Where(row => row.OrderId == id);
        var rows = await DescribeUsesAsync(query, 0, PageSize, ct);
        var total = await query.Where(row => !row.Cancelled && row.FinalOdometer.HasValue)
            .SumAsync(row => (long?)row.FinalOdometer - row.InitialOdometer, ct);
        return new(new(id, RecordCode.Format(order.SequenceNumber, RecordCode.OrderPrefix) + " · " + order.Title), state, rows, total ?? 0,
            state.Available && !order.Archived && order.AssignedId.HasValue);
    }

    public async Task<SecurityFleetUseRow> UseAsync(Guid id, CancellationToken ct)
    {
        Require();
        return (await DescribeUsesAsync(VisibleUses.AsNoTracking().Where(row => row.Id == id), 0, 1, ct)).SingleOrDefault() ?? throw new MissingRecord();
    }

    private async Task<SecurityFleetUseRow[]> DescribeUsesAsync(IQueryable<SecurityFleetUse> query, int skip, int take, CancellationToken ct)
    {
        var list = await (from use in query
                          join car in Vehicles.AsNoTracking() on use.VehicleId equals car.Id
                          join account in db.Accounts.AsNoTracking() on use.DriverId equals account.Id into accounts
                          from driver in accounts.DefaultIfEmpty()
                          join order in VisibleOrders.AsNoTracking() on use.OrderId equals order.Id into orders
                          from order in orders.DefaultIfEmpty()
                          orderby use.Day descending, use.Number descending
                          select new { Use = use, Vehicle = car.Name + " · " + car.Plate, Driver = driver == null ? "Condutor anterior" : driver.Name,
                              OrderNumber = order == null ? (ushort?)null : order.SequenceNumber }).Skip(skip).Take(take).ToArrayAsync(ct);
        return list.Select(row => UseRow(row.Use, row.Vehicle, row.Driver, row.OrderNumber)).ToArray();
    }

    public Task<Guid> SaveUseAsync(Guid? id, SecurityFleetUseInput input, CancellationToken ct)
    {
        Require();
        return WriteAsync(async () =>
        {
            var note = Description(input.Note);
            if (id.HasValue)
            {
                var current = await FindUseAsync(id.Value, ct);
                Version(current.Version, input.Version);
                if (current.Cancelled || current.FinalOdometer.HasValue) throw new InvalidData("Altere somente um uso em aberto.");
                if (input.OrderId != current.OrderId)
                {
                    if (!Administrator) await CheckOrderAsync(current.OrderId, current.DriverId, ct);
                    await CheckOrderAsync(input.OrderId, current.DriverId, ct);
                }
                current.OrderId = input.OrderId;
                current.Note = note;
                current.Version++;
                audit.Log(current.Id, "seguranca.frota_uso_editar");
                return current.Id;
            }

            CheckOperation(input.OperationId);
            var driver = Administrator ? input.DriverId ?? access.User.Id : access.User.Id;
            if (!Administrator && input.DriverId.HasValue && input.DriverId != driver) throw new AccessDenied();
            var day = Date(input.Day, "o uso");
            var initial = Reading(input.InitialOdometer);
            var vehicleId = input.VehicleId ?? throw new InvalidData("Selecione o veículo.");
            var previous = await VisibleUses.AsNoTracking().SingleOrDefaultAsync(row => row.OperationId == input.OperationId, ct);
            if (previous is not null)
            {
                if (previous.DriverId != driver || previous.VehicleId != vehicleId || previous.Day != day || previous.InitialOdometer != initial
                    || previous.OrderId != input.OrderId || previous.Note != note)
                    throw new ConcurrentEdit("O envio já foi usado com outros dados de uso.");
                return previous.Id;
            }
            var vehicle = await FindVehicleAsync(vehicleId, true, ct);
            EnsureActive(vehicle);
            var driverMembership = await Local(db.Memberships).AsNoTracking().SingleOrDefaultAsync(
                row => row.AccountId == driver && row.Active, ct);
            if (driverMembership is null || !driverMembership.Permissions.Contains(Permission.Operations)
                || !await db.Accounts.AnyAsync(row => row.Id == driver && row.Active, ct))
                throw new InvalidData("Selecione um condutor ativo com acesso a Operações nesta filial.");
            await CheckOrderAsync(input.OrderId, driver, ct);
            if (await Uses.AnyAsync(row => !row.Cancelled && row.FinalOdometer == null && (row.VehicleId == vehicle.Id || row.DriverId == driver), ct))
                throw new InvalidData("Encerre o uso em aberto do veículo ou do condutor antes de iniciar outro.");
            SetReading(vehicle, day, initial);
            var use = new SecurityFleetUse { CompanyId = CompanyId, BranchId = BranchId, OperationId = input.OperationId,
                Number = await NextAsync(Uses.Select(row => (int?)row.Number), ct), DriverId = driver, VehicleId = vehicle.Id,
                OrderId = input.OrderId, Day = day, InitialOdometer = initial, Note = note };
            db.SecurityFleetUses.Add(use);
            audit.Log(use.Id, "seguranca.frota_uso_iniciar");
            return use.Id;
        }, ct);
    }

    public Task<Guid> CloseUseAsync(Guid id, SecurityFleetUseClose input, CancellationToken ct)
    {
        Require();
        return WriteAsync(async () =>
        {
            var use = await FindUseAsync(id, ct);
            var day = Date(input.Day, "o encerramento");
            var reading = Reading(input.FinalOdometer);
            if (!use.Cancelled && use.FinalOdometer == reading && use.EndedOn == day) return use.Id;
            Version(use.Version, input.Version);
            if (use.Cancelled || use.FinalOdometer.HasValue) throw new InvalidData("O uso precisa estar em aberto.");
            if (day < use.Day || reading < use.InitialOdometer) throw new InvalidData("Informe data e quilometragem iguais ou posteriores ao início.");
            var vehicle = await FindVehicleAsync(use.VehicleId, true, ct);
            SetReading(vehicle, day, reading);
            use.FinalOdometer = reading;
            use.EndedOn = day;
            use.Version++;
            audit.Log(use.Id, "seguranca.frota_uso_encerrar");
            return use.Id;
        }, ct, available: false);
    }

    public Task<Guid> CancelUseAsync(Guid id, SecurityFleetVoid input, CancellationToken ct)
    {
        Require(true);
        return WriteAsync(async () =>
        {
            var row = await FindUseAsync(id, ct);
            var reason = CompanyService.Text(input.Reason, "Motivo do cancelamento", 300);
            if (row.Cancelled && row.CancellationReason == reason) return row.Id;
            Version(row.Version, input.Version);
            if (row.Cancelled) throw new InvalidData("O uso já está cancelado.");
            row.Cancelled = true;
            row.CancellationReason = reason;
            row.Version++;
            await RefreshReadingAsync(await FindVehicleAsync(row.VehicleId, true, ct), id, null, ct);
            audit.Log(row.Id, "seguranca.frota_uso_cancelar");
            return row.Id;
        }, ct, available: false);
    }

    private async Task<SecurityFleetUse> FindUseAsync(Guid id, CancellationToken ct) =>
        await VisibleUses.SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();

    private async Task CheckOrderAsync(Guid? id, Guid driver, CancellationToken ct)
    {
        if (!id.HasValue) return;
        var order = await VisibleOrders.AsNoTracking().SingleOrDefaultAsync(row => row.Id == id && !row.Archived, ct) ?? throw new MissingRecord();
        if (order.AssignedId != driver) throw new InvalidData("O condutor deve ser o responsável atual da ordem.");
    }

    private static void EnsureActive(SecurityFleetVehicle vehicle)
    {
        if (!vehicle.Active) throw new InvalidData("Selecione um veículo ativo.");
    }

    private static void SetReading(SecurityFleetVehicle vehicle, DateOnly day, int reading)
    {
        if (day < vehicle.LastReadingOn || reading < vehicle.Odometer)
            throw new InvalidData("A data ou a quilometragem informada é anterior à última leitura do veículo.");
        if (vehicle.LastReadingOn != day || vehicle.Odometer != reading)
        {
            vehicle.Odometer = reading;
            vehicle.LastReadingOn = day;
            vehicle.Version++;
        }
    }

    private async Task RefreshReadingAsync(SecurityFleetVehicle vehicle, Guid? excludeUse, Guid? excludeService, CancellationToken ct)
    {
        var uses = Uses.AsNoTracking().Where(row => row.VehicleId == vehicle.Id && row.Id != excludeUse && !row.Cancelled);
        var services = Services.AsNoTracking().Where(row => row.VehicleId == vehicle.Id && row.Id != excludeService && !row.Cancelled)
            .Where(row => row.Kind == Review ? row.CompletedOdometer.HasValue : row.Odometer.HasValue);
        var useReading = await uses.MaxAsync(row => (int?)(row.FinalOdometer ?? row.InitialOdometer), ct);
        var serviceReading = await services.MaxAsync(row => row.Kind == Review ? row.CompletedOdometer : row.Odometer, ct);
        var useDay = await uses.MaxAsync(row => (DateOnly?)(row.EndedOn ?? row.Day), ct);
        var serviceDay = await services.MaxAsync(row => (DateOnly?)(row.CompletedOn ?? row.Day), ct);
        var latest = useDay.HasValue && (!serviceDay.HasValue || useDay > serviceDay) ? useDay : serviceDay;
        var mileage = Math.Max(vehicle.InitialOdometer, Math.Max(useReading ?? 0, serviceReading ?? 0));
        if (latest != vehicle.LastReadingOn || mileage != vehicle.Odometer)
        {
            vehicle.LastReadingOn = latest;
            vehicle.Odometer = mileage;
            vehicle.Version++;
        }
    }
}
