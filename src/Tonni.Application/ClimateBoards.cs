using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record ClimateBoardInput(Guid Sensor, string? Model, string? Serial, bool Active, int Version);
public sealed record ClimateBoardChoice(Guid Id, string Label);
public sealed record ClimateBoardOptions(IReadOnlyList<ClimateBoardChoice> Clients, IReadOnlyList<string> Models);
public sealed record ClimateBoardPage(IReadOnlyList<ClimateBoardView> Rows, int Total, int Page, int Size)
{
    public bool More => Total > Page * Size;
}
public sealed class ClimateBoardView
{
    public Guid Id { get; init; }
    public Guid SensorId { get; init; }
    public required string Sensor { get; init; }
    public Guid ClientId { get; init; }
    public required string Client { get; init; }
    public required string Place { get; init; }
    public required string Room { get; init; }
    public Guid EquipmentId { get; init; }
    public required string Equipment { get; init; }
    public required string Hardware { get; init; }
    public required string Model { get; init; }
    public required string Serial { get; init; }
    public required string Connection { get; init; }
    public bool Active { get; init; }
    public bool SensorActive { get; init; }
    public int SampleMinutes { get; init; }
    public DateTimeOffset CreatedAt { get; init; }
    public bool HasKey { get; init; }
    public DateTimeOffset? ProvisionedAt { get; init; }
    public DateTimeOffset? LastContactAt { get; init; }
    public string? Firmware { get; init; }
    public int? SignalDbm { get; init; }
    public int Version { get; init; }

    public string Communication => !Active || !SensorActive ? "Inativa"
        : !HasKey ? "Sem credencial"
        : LastContactAt is not DateTimeOffset contact || contact < ProvisionedAt ? "Aguardando primeira leitura"
        : contact < DateTimeOffset.UtcNow.AddMinutes(-Math.Max(10, 3 * SampleMinutes)) ? "Sem comunicação recente" : "Comunicando";
}

public sealed class ClimateGatewayKeyRejected : Exception;

public sealed record ClimateGatewayBoard(Guid Company, Guid Branch, Guid? Owner, [property: JsonIgnore] string? Hash, bool Active)
{
    public bool Accepts(byte[]? digest) => Active && Owner.HasValue && digest is { Length: 32 }
        && Hash is { Length: 64 } hash && CryptographicOperations.FixedTimeEquals(Convert.FromHexString(hash), digest);
}

public sealed partial class ClimateMonitoring
{
    public static readonly int[] BoardPageSizes = [10, 25, 30, 50, 100];

    private IQueryable<ClimateBoardView> Boards() =>
        from board in Scope(db.ClimateBoards).AsNoTracking()
        join sensor in Scope(db.ClimateSensors).AsNoTracking() on board.SensorId equals sensor.Id
        join room in Scope(db.ClimateRooms).AsNoTracking() on sensor.RoomId equals room.Id
        join place in Scope(db.ClimatePlaces).AsNoTracking() on room.PlaceId equals place.Id
        join unit in Scope(db.ClientUnits).AsNoTracking() on place.ClientUnitId equals unit.Id
        join client in db.Clients.AsNoTracking() on unit.ClientId equals client.Id
        join equipment in Scope(db.Catalog).AsNoTracking() on sensor.EquipmentId equals (Guid?)equipment.Id
        select new ClimateBoardView
        {
            Id = board.Id, SensorId = sensor.Id, Sensor = sensor.Name, ClientId = client.Id, Client = client.Name,
            Place = place.Name, Room = room.Name, EquipmentId = equipment.Id, Equipment = equipment.Code + " · " + equipment.Name,
            Hardware = board.Hardware, Model = board.Model, Serial = board.Serial, Connection = sensor.Connection,
            Active = board.Active, SensorActive = sensor.Active, SampleMinutes = sensor.SampleMinutes, CreatedAt = board.CreatedAt,
            HasKey = board.KeyHash != null, ProvisionedAt = board.ProvisionedAt, LastContactAt = board.LastContactAt,
            Firmware = board.Firmware, SignalDbm = board.SignalDbm, Version = board.Version
        };

    public async Task<ClimateBoardPage> ListBoardsAsync(string? search, string? model, Guid? client, int page, int size, CancellationToken ct)
    {
        Require(ClimatePermissions.ModulesRead);
        var rows = Boards();
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            rows = rows.Where(row => row.Hardware.Contains(term) || row.Model.Contains(term) || row.Serial.Contains(term));
        }
        if (!string.IsNullOrEmpty(model)) rows = rows.Where(row => row.Model == model);
        if (client.HasValue) rows = rows.Where(row => row.ClientId == client);
        var total = await rows.CountAsync(ct);
        size = BoardPageSizes.Contains(size) ? size : 25;
        page = Math.Clamp(page, 1, Math.Max(1, (total - 1) / size + 1));
        var result = await rows.OrderBy(row => row.Hardware).ThenBy(row => row.Id).Skip((page - 1) * size).Take(size).ToListAsync(ct);
        return new(result, total, page, size);
    }

    public async Task<ClimateBoardOptions> BoardFiltersAsync(CancellationToken ct)
    {
        Require(ClimatePermissions.ModulesRead);
        var boards = Boards();
        var clients = await boards.Select(row => new { row.ClientId, row.Client }).Distinct()
            .OrderBy(row => row.Client).ThenBy(row => row.ClientId).ToListAsync(ct);
        var models = await boards.Select(row => row.Model).Distinct().OrderBy(row => row).ToListAsync(ct);
        return new(clients.Select(row => new ClimateBoardChoice(row.ClientId, row.Client)).ToArray(), models);
    }

    public async Task<ClimateBoardView> ReadBoardAsync(Guid id, CancellationToken ct)
    {
        Require(ClimatePermissions.ModulesRead);
        return await Boards().SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
    }

    public async Task<Guid?> BoardBySensorAsync(Guid sensor, CancellationToken ct)
    {
        Require(ClimatePermissions.ModulesRead);
        return await Scope(db.ClimateBoards).Where(row => row.SensorId == sensor).Select(row => (Guid?)row.Id).SingleOrDefaultAsync(ct);
    }

    public async Task<IReadOnlyList<ClimateBoardChoice>> BoardSensorsAsync(CancellationToken ct)
    {
        Require(ClimatePermissions.ModulesPair);
        return await (from sensor in Scope(db.ClimateSensors)
                      join item in Scope(db.Catalog) on sensor.EquipmentId equals (Guid?)item.Id
                      where sensor.Active && item.Active && (sensor.Connection == Sitrad || sensor.Connection == Controller)
                          && !Scope(db.ClimateBoards).Any(board => board.SensorId == sensor.Id || board.Hardware == sensor.Hardware)
                          && !Scope(db.ClimateSitradPoints).Any(point => point.SensorId == sensor.Id)
                      orderby sensor.Name, sensor.Id
                      select new ClimateBoardChoice(sensor.Id, sensor.Name + " · " + sensor.Hardware + " · " + item.Code + " · " + item.Name))
            .ToListAsync(ct);
    }

    public async Task<Guid> SaveBoardAsync(Guid? id, ClimateBoardInput input, CancellationToken ct)
    {
        Require(id.HasValue ? ClimatePermissions.ModulesConfigure : ClimatePermissions.ModulesPair);
        var model = CompanyService.Text(input.Model, "Modelo", 120);
        var serial = CompanyService.Text(input.Serial, "Número de série", 100);
        ClimateBoard board;
        if (id is Guid existing)
        {
            (board, _) = await LockBoardAsync(existing, input.Version, ct);
            if (board.Active != input.Active) Require(ClimatePermissions.DevicesRetire);
            if (board.SensorId != input.Sensor) throw new InvalidData("O vínculo do sensor é definido na instalação.");
            board.Version++;
        }
        else
        {
            var sensor = await LockSensorAsync(input.Sensor, ct);
            if (!sensor.Active || !IsGateway(sensor.Connection) || string.IsNullOrWhiteSpace(sensor.Hardware) || !sensor.EquipmentId.HasValue
                || !await Scope(db.Catalog).AnyAsync(item => item.Id == sensor.EquipmentId && item.Active, ct))
                throw new InvalidData("Selecione um sensor externo ativo vinculado a um equipamento ativo.");
            if (await Scope(db.ClimateSitradPoints).AnyAsync(row => row.SensorId == sensor.Id, ct))
                throw new InvalidData("Este sensor recebe dados por uma conexão Sitrad já vinculada.");
            if (await Scope(db.ClimateBoards).AnyAsync(row => row.SensorId == sensor.Id || row.Hardware == sensor.Hardware, ct))
                throw new InvalidData("O sensor ou identificador já está vinculado a uma placa desta filial.");
            board = new() { CompanyId = sensor.CompanyId, BranchId = sensor.BranchId, SensorId = sensor.Id,
                Hardware = sensor.Hardware, CreatedAt = DateTimeOffset.UtcNow };
        }
        if (await Scope(db.ClimateBoards).AnyAsync(row => row.Id != board.Id && row.Serial == serial, ct))
            throw new InvalidData("Este número de série já foi cadastrado na filial.");
        board.Model = model;
        board.Serial = serial;
        board.Active = input.Active;
        if (!board.Active) ClearBoardKey(board);
        if (!id.HasValue) db.ClimateBoards.Add(board);
        audit.Log(board.Id, id.HasValue ? "clima.placa_editar" : "clima.placa_cadastrar");
        await db.SaveChangesAsync(ct);
        return board.Id;
    }

    public async Task<string?> ChangeBoardKeyAsync(Guid id, int version, bool issue, CancellationToken ct)
    {
        if (issue) Require(ClimatePermissions.ModulesPair);
        else RequireModuleRetirement();
        var (board, sensor) = await LockBoardAsync(id, version, ct);
        if (issue && (!board.Active || !sensor.Active))
            throw new InvalidData("Ative a placa e o sensor antes de gerar uma credencial.");
        string? key = null;
        if (issue)
        {
            key = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
            board.KeyHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key)));
            board.OwnerId = access.User.Id;
            board.ProvisionedAt = DateTimeOffset.UtcNow;
        }
        else ClearBoardKey(board);
        board.Version++;
        audit.Log(id, issue ? "clima.placa_credencial_emitir" : "clima.placa_credencial_revogar");
        await db.SaveChangesAsync(ct);
        return key;
    }

    public async Task SetBoardActiveAsync(Guid id, bool active, int version, CancellationToken ct)
    {
        RequireModuleRetirement();
        var (board, _) = await LockBoardAsync(id, version, ct);
        if (board.Active == active) return;
        board.Active = active;
        if (!active) ClearBoardKey(board);
        board.Version++;
        audit.Log(id, active ? "clima.placa_reativar" : "clima.placa_desativar");
        await db.SaveChangesAsync(ct);
    }

    private void RequireModuleRetirement()
    {
        Require(ClimatePermissions.ModulesRead);
        Require(ClimatePermissions.DevicesRetire);
    }

    private static void ClearBoardKey(ClimateBoard board)
    {
        board.OwnerId = null;
        board.KeyHash = null;
    }

    private async Task<(ClimateBoard Board, ClimateSensor Sensor)> LockBoardAsync(Guid id, int version, CancellationToken ct)
    {
        var sensorId = await Scope(db.ClimateBoards).Where(row => row.Id == id).Select(row => (Guid?)row.SensorId)
            .SingleOrDefaultAsync(ct) ?? throw new MissingRecord();
        var sensor = await LockSensorAsync(sensorId, ct);
        var board = await Scope(db.ClimateBoards).SingleAsync(row => row.Id == id, ct);
        if (board.Version != version) throw new ConcurrentEdit();
        return (board, sensor);
    }

    public Task<ClimateGatewayBoard?> FindBoardGatewayAsync(Guid sensor, CancellationToken ct)
    {
        if (product.Slug != "climatizacao") throw new MissingRecord();
        return db.ClimateBoards.IgnoreQueryFilters().AsNoTracking().Where(row => row.SensorId == sensor)
            .Select(row => new ClimateGatewayBoard(row.CompanyId, row.BranchId, row.OwnerId, row.KeyHash, row.Active)).SingleOrDefaultAsync(ct);
    }
}
