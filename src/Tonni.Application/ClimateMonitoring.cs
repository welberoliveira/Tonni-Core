using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record ClimateSensorInput
{
    public string? Name { get; init; }
    public Guid Room { get; init; }
    public Guid? Equipment { get; init; }
    public string Connection { get; init; } = ClimateMonitoring.Test;
    public string? Hardware { get; init; }
    public string Unit { get; init; } = "°C";
    public decimal? Setpoint { get; init; }
    public decimal? Minimum { get; init; }
    public decimal? Maximum { get; init; }
    public decimal Offset { get; init; }
    public int Precision { get; init; } = 1;
    public int SampleMinutes { get; init; } = 5;
    public bool Active { get; init; } = true;
    public int Version { get; init; }
}

public sealed record ClimateAlarmRuleInput
{
    public Guid Sensor { get; init; }
    public string? Name { get; init; }
    public decimal? Minimum { get; init; }
    public decimal? Maximum { get; init; }
    public int DelayMinutes { get; init; }
    public string? Scenario { get; init; }
    public decimal? Variation { get; init; }
    public bool AutomaticOrder { get; init; }
    public Guid? Assignee { get; init; }
    public bool Active { get; init; } = true;
    public int Version { get; init; }
}

public sealed record ClimateReadingInput(Guid Operation, decimal? Temperature, DateTimeOffset? Measured, bool? EquipmentRunning = null);
public sealed record ClimateReadingReceipt(Guid Id, bool Evaluated, bool Repeated);
public sealed class ClimateSensorRow
{
    public required ClimateSensor Sensor { get; init; }
    public required string Client { get; init; }
    public required string Place { get; init; }
    public required string Room { get; init; }
    public string? Asset { get; init; }
    public decimal? Temperature { get; init; }
    public DateTimeOffset? Measured { get; init; }
    public int ActiveAlarms { get; init; }
    public string Status(DateTimeOffset now) => !Sensor.Active ? "Inativo" : ActiveAlarms > 0 ? "Em alerta"
        : Measured is null ? "Sem leitura" : now - Measured > TimeSpan.FromMinutes(3 * Sensor.SampleMinutes) ? "Leitura atrasada"
        : Temperature < Sensor.Minimum || Temperature > Sensor.Maximum ? "Fora da faixa" : "Na faixa";
}
public sealed record ClimateSensorTarget(Guid Room, Guid? Equipment, string Label);
public sealed class ClimateAlarmRow
{
    public required ClimateAlarm Alarm { get; init; }
    public Guid SensorId { get; init; }
    public required string Sensor { get; init; }
    public required string Room { get; init; }
    public ushort? OrderSequence { get; init; }
    public bool MayOpenOrder => OrderSequence.HasValue;
    public string? OrderNumber => OrderSequence is ushort number ? RecordCode.Format(number, RecordCode.OrderPrefix) : null;
}
public sealed record ClimateMonitoringPage<T>(IReadOnlyList<T> Rows, bool More);
public sealed record ClimateRulePreview(string Sensor, string Unit, decimal Minimum, decimal Maximum, int DelayMinutes, bool AutomaticOrder, string? Assignee,
    string Scenario, decimal? Variation);

public sealed partial class ClimateMonitoring(TonniDb db, Access access, AccessService audit, WorkService work, Product product)
{
    public const string Test = "Fonte de teste";
    public const string Manual = "Registro manual";
    public const string Sitrad = "Sitrad";
    public const string Controller = "Controlador";
    public const string Above = "Acima";
    public const string Below = "Abaixo";
    public const int PageSize = 25;
    public static readonly string[] Connections = [Test, Manual, Sitrad, Controller];
    public static readonly int[] Intervals = [1, 5, 10, 15, 30, 60];
    public static bool IsGateway(string connection) => connection is Sitrad or Controller;
    public bool May(string action) => product.Slug == "climatizacao" && access.Current is { } unit && ClimatePermissions.CanMonitor(unit, action);
    public bool MayRetireModule => May(ClimatePermissions.ModulesRead) && May(ClimatePermissions.DevicesRetire);
    public bool MayOpenAlarmOrder => product.Slug == "climatizacao" && access.Current is { } unit
        && ClimatePermissions.CanConfigureAlarmOrders(unit);

    private IQueryable<T> Scope<T>(IQueryable<T> rows) where T : class, IBranchRecord =>
        rows.Where(row => row.CompanyId == access.CompanyId && row.BranchId == access.BranchId);

    private void Require(string action)
    {
        if (product.Slug != "climatizacao") throw new MissingRecord();
        if (!May(action)) throw new AccessDenied();
    }

    private async Task<ClimateSensor> LockSensorAsync(Guid id, CancellationToken ct)
    {
        if (!await DbScope.LockActiveBranchAsync(db, access.CompanyId, access.BranchId, ct, shared: true)) throw new MissingRecord();
        var sql = $"SELECT * FROM `{db.Table("sensor_clima")}` WHERE company_id = {{0}} AND branch_id = {{1}} AND id = {{2}} FOR UPDATE";
        return (await db.ClimateSensors.FromSqlRaw(sql, access.CompanyId.ToString(), access.BranchId.ToString(), id.ToString())
            .IgnoreQueryFilters().ToListAsync(ct)).SingleOrDefault() ?? throw new MissingRecord();
    }

    private IQueryable<ClimateSensorRow> Sensors()
    {
        var readings = Scope(db.ClimateReadings).AsNoTracking();
        var alarms = Scope(db.ClimateAlarms).AsNoTracking();
        var rules = Scope(db.ClimateAlarmRules).AsNoTracking();
        var showAlarms = May(ClimatePermissions.AlarmsRead);
        return from sensor in Scope(db.ClimateSensors).AsNoTracking()
               join room in Scope(db.ClimateRooms).AsNoTracking() on sensor.RoomId equals room.Id
               join place in Scope(db.ClimatePlaces).AsNoTracking() on room.PlaceId equals place.Id
               join unit in Scope(db.ClientUnits).AsNoTracking() on place.ClientUnitId equals unit.Id
               join client in db.Clients.AsNoTracking() on unit.ClientId equals client.Id
               select new ClimateSensorRow
               {
                   Sensor = sensor, Client = client.Name, Place = place.Name, Room = room.Name,
                   Asset = Scope(db.Catalog).Where(row => row.Id == sensor.EquipmentId).Select(row => row.Code).FirstOrDefault(),
                   Temperature = readings.Where(row => row.SensorId == sensor.Id).OrderByDescending(row => row.Measured)
                       .Select(row => (decimal?)row.Temperature).FirstOrDefault(),
                   Measured = readings.Where(row => row.SensorId == sensor.Id).OrderByDescending(row => row.Measured)
                       .Select(row => (DateTimeOffset?)row.Measured).FirstOrDefault(),
                   ActiveAlarms = showAlarms ? (from rule in rules join alarm in alarms on rule.Id equals alarm.RuleId
                       where rule.SensorId == sensor.Id && alarm.Ended == null select alarm.Id).Count() : 0
               };
    }

    public async Task<ClimateMonitoringPage<ClimateSensorRow>> ListSensorsAsync(string? search, string? connection, bool includeInactive,
        int page, CancellationToken ct, Guid? equipment = null, Guid? room = null)
    {
        Require(ClimatePermissions.DevicesRead);
        // Keep filtering on source columns so the same SQL applies to the dashboard and the sensor directory.
        var candidates = Scope(db.ClimateSensors).AsNoTracking();
        if (equipment.HasValue) candidates = candidates.Where(row => row.EquipmentId == equipment);
        if (room.HasValue) candidates = candidates.Where(row => row.RoomId == room);
        if (!includeInactive) candidates = candidates.Where(row => row.Active);
        if (Connections.Contains(connection)) candidates = candidates.Where(row => row.Connection == connection);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var q = search.Trim();
            candidates = candidates.Where(row => row.Name.Contains(q) || row.Hardware.Contains(q)
                || Scope(db.ClimateRooms).Any(location => location.Id == row.RoomId && location.Name.Contains(q)));
        }
        var rows = await (from sensor in candidates join view in Sensors() on sensor.Id equals view.Sensor.Id
                          orderby sensor.Name, sensor.Id select view)
            .Skip(Offset(page)).Take(PageSize + 1).ToListAsync(ct);
        return new(rows.Take(PageSize).ToArray(), rows.Count > PageSize);
    }

    public async Task<ClimateSensorRow> ReadSensorAsync(Guid id, CancellationToken ct)
    {
        Require(ClimatePermissions.DevicesRead);
        return await SensorAsync(id, ct);
    }

    public async Task<ClimateSensorRow> ReadAlarmSensorAsync(Guid id, CancellationToken ct)
    {
        Require(ClimatePermissions.AlarmsRead);
        return await SensorAsync(id, ct);
    }

    private async Task<ClimateSensorRow> SensorAsync(Guid id, CancellationToken ct) =>
        await Sensors().SingleOrDefaultAsync(view => view.Sensor.Id == id, ct) ?? throw new MissingRecord();

    public async Task<IReadOnlyList<ClimateSensorTarget>> TargetsAsync(CancellationToken ct)
    {
        Require(ClimatePermissions.DevicesConfigure);
        var rooms = from room in Scope(db.ClimateRooms).AsNoTracking()
                    join place in Scope(db.ClimatePlaces).AsNoTracking() on room.PlaceId equals place.Id
                    join unit in Scope(db.ClientUnits).AsNoTracking() on place.ClientUnitId equals unit.Id
                    join client in db.Clients on unit.ClientId equals client.Id
                    where room.Active && place.Active && unit.Active
                    orderby client.Name, place.Name, room.Name
                    select new { room.Id, Label = client.Name + " · " + place.Name + " · " + room.Name };
        var targets = (await rooms.ToListAsync(ct)).Select(row => new ClimateSensorTarget(row.Id, null, row.Label)).ToList();
        var devices = await (from equipment in Scope(db.ClimateEquipment).AsNoTracking()
                             join catalog in Scope(db.Catalog).AsNoTracking() on equipment.Id equals catalog.Id
                             where catalog.Active orderby catalog.Code select new { equipment.Id, equipment.RoomId, catalog.Code, catalog.Name }).ToListAsync(ct);
        var roomLabels = targets.ToDictionary(row => row.Room, row => row.Label);
        targets.AddRange(devices.Where(row => roomLabels.ContainsKey(row.RoomId))
            .Select(row => new ClimateSensorTarget(row.RoomId, row.Id, row.Code + " · " + row.Name + " · " + roomLabels[row.RoomId])));
        return targets;
    }

    public async Task<ClimateSensorInput> PreviewSensorAsync(Guid? id, ClimateSensorInput input, CancellationToken ct)
    {
        Require(ClimatePermissions.DevicesConfigure);
        var previous = id is Guid key ? (await ReadSensorAsync(key, ct)).Sensor : null;
        if (previous is not null && input.Version != previous.Version) throw new ConcurrentEdit();
        if (previous is not null && previous.Active != input.Active) Require(ClimatePermissions.DevicesRetire);
        var changed = previous is null || (previous.RoomId, previous.EquipmentId) != (input.Room, input.Equipment);
        if (changed && !(await TargetsAsync(ct)).Any(row => row.Room == input.Room && row.Equipment == input.Equipment))
            throw new InvalidData("Escolha um ambiente ativo e, se informado, um equipamento desse ambiente.");
        var hardware = CompanyService.Text(input.Hardware, "Referência de hardware", 100, required: false);
        if (!Connections.Contains(input.Connection) || IsGateway(input.Connection) && string.IsNullOrWhiteSpace(hardware))
            throw new InvalidData("Escolha uma conexão e informe a referência de hardware para fontes externas.");
        if (input.Unit is not ("°C" or "°F") || !Intervals.Contains(input.SampleMinutes) || input.Precision is < 0 or > 3 || Math.Abs(input.Offset) > 50)
            throw new InvalidData("Confira a unidade, a precisão, a calibração e o intervalo de leitura.");
        if (previous is not null && (changed || (previous.Connection, previous.Hardware, previous.Unit) != (input.Connection, hardware, input.Unit))
            && (await Scope(db.ClimateReadings).AnyAsync(row => row.SensorId == previous.Id, ct)
                || await Scope(db.ClimateAlarmRules).AnyAsync(row => row.SensorId == previous.Id, ct)
                || await Scope(db.ClimateBoards).AnyAsync(row => row.SensorId == previous.Id, ct)
                || await Scope(db.ClimateSitradPoints).AnyAsync(row => row.SensorId == previous.Id, ct)))
            throw new InvalidData("O sensor já possui histórico, regras, placa ou ponto Sitrad vinculado. Cadastre outro sensor para trocar a origem, o local ou a unidade.");
        var (minimum, maximum) = Range(input.Minimum, input.Maximum, input.Unit);
        return input with { Name = CompanyService.Text(input.Name, "Nome do sensor", 120), Hardware = hardware,
            Minimum = minimum, Maximum = maximum, Offset = decimal.Round(input.Offset, 3),
            Setpoint = input.Setpoint is decimal setpoint ? Temperature(setpoint, input.Unit) : null };
    }

    public async Task<Guid> SaveSensorAsync(Guid? id, ClimateSensorInput input, CancellationToken ct)
    {
        Require(ClimatePermissions.DevicesConfigure);
        var sensor = id is Guid key ? await LockSensorAsync(key, ct) : new ClimateSensor { CompanyId = access.CompanyId, BranchId = access.BranchId };
        if (id is null && !await DbScope.LockActiveBranchAsync(db, access.CompanyId, access.BranchId, ct, shared: true)) throw new MissingRecord();
        var checkedInput = await PreviewSensorAsync(id, input, ct);
        if (id is null) db.ClimateSensors.Add(sensor);
        else
        {
            if (sensor.Active != checkedInput.Active || sensor.Offset != checkedInput.Offset || sensor.Precision != checkedInput.Precision
                || sensor.SampleMinutes != checkedInput.SampleMinutes || sensor.Setpoint != checkedInput.Setpoint)
            {
                await ResetSensorRulesAsync(sensor.Id, "Configuração do sensor alterada", ct);
            }
            sensor.Version++;
        }
        sensor.Name = checkedInput.Name!;
        sensor.RoomId = checkedInput.Room;
        sensor.EquipmentId = checkedInput.Equipment;
        sensor.Connection = checkedInput.Connection;
        sensor.Hardware = checkedInput.Hardware!;
        sensor.Unit = checkedInput.Unit;
        sensor.Minimum = checkedInput.Minimum!.Value;
        sensor.Maximum = checkedInput.Maximum!.Value;
        sensor.Setpoint = checkedInput.Setpoint;
        sensor.Offset = checkedInput.Offset;
        sensor.Precision = checkedInput.Precision;
        sensor.SampleMinutes = checkedInput.SampleMinutes;
        sensor.Active = checkedInput.Active;
        audit.Log(sensor.Id, id is null ? "clima.sensor_cadastrar" : "clima.sensor_editar");
        await db.SaveChangesAsync(ct);
        return sensor.Id;
    }

    public async Task SetSensorActiveAsync(Guid id, bool active, int version, CancellationToken ct)
    {
        Require(ClimatePermissions.DevicesRetire);
        var sensor = await LockSensorAsync(id, ct);
        if (sensor.Version != version) throw new ConcurrentEdit();
        if (sensor.Active == active) return;
        await ResetSensorRulesAsync(id, active ? "Sensor reativado" : "Sensor desativado", ct);
        sensor.Active = active;
        sensor.Version++;
        audit.Log(id, active ? "clima.sensor_reativar" : "clima.sensor_desativar");
        await db.SaveChangesAsync(ct);
    }

    private async Task ResetSensorRulesAsync(Guid sensor, string reason, CancellationToken ct)
    {
        var rules = await Scope(db.ClimateAlarmRules).Where(row => row.SensorId == sensor && row.Active).ToListAsync(ct);
        var now = DateTimeOffset.UtcNow;
        foreach (var rule in rules)
        {
            await ResetAsync(rule, now, reason, ct);
            if (ClimateAlarmScenarios.IsCommunication(rule.Scenario)) rule.MonitorFrom = now;
        }
    }

    public async Task<ClimateMonitoringPage<ClimateReading>> ReadingsAsync(Guid sensor, DateTimeOffset? from, DateTimeOffset? until, int page, CancellationToken ct)
    {
        await ReadSensorAsync(sensor, ct);
        var rows = Scope(db.ClimateReadings).AsNoTracking().Where(row => row.SensorId == sensor);
        if (from is DateTimeOffset first) rows = rows.Where(row => row.Measured >= first);
        if (until is DateTimeOffset end) rows = rows.Where(row => row.Measured < end);
        var result = await rows.OrderByDescending(row => row.Measured).Skip(Offset(page)).Take(PageSize + 1).ToListAsync(ct);
        return new(result.Take(PageSize).ToArray(), result.Count > PageSize);
    }

    internal static (decimal Minimum, decimal Maximum) Range(decimal? minimum, decimal? maximum, string unit)
    {
        if (!minimum.HasValue || !maximum.HasValue) throw new InvalidData("Informe os dois limites da faixa.");
        var low = Temperature(minimum.Value, unit);
        var high = Temperature(maximum.Value, unit);
        if (low >= high) throw new InvalidData("O limite inferior deve ser menor que o superior.");
        return (low, high);
    }

    private static decimal Temperature(decimal value, string unit)
    {
        if (value < (unit == "°F" ? -459.67m : -273.15m) || value > 2000)
            throw new InvalidData("Informe uma temperatura válida para a unidade do sensor.");
        return decimal.Round(value, 3);
    }

    private static int Offset(int page) => (Math.Clamp(page, 1, 10000) - 1) * PageSize;
    public static DateTimeOffset BrazilTime(DateTimeOffset value) => value.ToOffset(TimeSpan.FromHours(-3));
    public static string InputDate(DateTimeOffset value) => BrazilTime(value).ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture);
}
