using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed partial class ClimateMonitoring
{
    public async Task<ClimateReadingReceipt> RecordLocalAsync(Guid id, ClimateReadingInput input, CancellationToken ct)
    {
        Require(ClimatePermissions.DevicesConfigure);
        var sensor = await LockSensorAsync(id, ct);
        if (IsGateway(sensor.Connection)) throw new InvalidData("Este sensor recebe leituras pela conexão externa configurada.");
        return await RecordAsync(sensor, input, ct);
    }

    public async Task<ClimateReadingReceipt> ReceiveGatewayAsync(Guid id, Guid company, Guid branch, Guid actor, string? hardware,
        ClimateReadingInput input, CancellationToken ct, byte[]? credential = null, bool registeredBoard = false,
        string? firmware = null, int? signalDbm = null)
    {
        var (sensor, board) = await AuthorizeGatewayAsync(id, company, branch, actor, credential, registeredBoard, ct);
        if (!IsGateway(sensor.Connection) || !string.Equals(hardware, sensor.Hardware, StringComparison.Ordinal) || !input.Measured.HasValue)
            throw new InvalidData("Confira a origem, o identificador da placa e o horário da leitura.");
        if (board is not null)
        {
            firmware = CompanyService.Text(firmware, "Versão do firmware", 80, required: false);
            if (signalDbm is < -200 or > 0) throw new InvalidData("Confira a intensidade do sinal em dBm.");
        }

        var receipt = await RecordAsync(sensor, input, ct);
        if (board is not null && !receipt.Repeated)
        {
            board.LastContactAt = DateTimeOffset.UtcNow;
            if (!string.IsNullOrEmpty(firmware)) board.Firmware = firmware;
            if (signalDbm.HasValue) board.SignalDbm = signalDbm;
            await db.SaveChangesAsync(ct);
        }
        return receipt;
    }

    public async Task ReceiveBoardContactAsync(Guid id, Guid company, Guid branch, Guid actor, byte[] credential, CancellationToken ct)
    {
        var (_, board) = await AuthorizeGatewayAsync(id, company, branch, actor, credential, registeredBoard: true, ct);
        board!.LastContactAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);
    }

    private async Task<(ClimateSensor Sensor, ClimateBoard? Board)> AuthorizeGatewayAsync(Guid id, Guid company, Guid branch,
        Guid actor, byte[]? credential, bool registeredBoard, CancellationToken ct)
    {
        if (product.Slug != "climatizacao") throw new MissingRecord();
        if (!await DbScope.LockActiveBranchAsync(db, company, branch, ct, shared: true)) throw new AccessDenied();
        await audit.ResolveBranchAutomationAsync(actor, company, branch, ct);
        var sensor = await LockSensorAsync(id, ct);
        if (await Scope(db.ClimateSitradPoints).AnyAsync(row => row.SensorId == id, ct)) throw new ClimateGatewayKeyRejected();
        var board = await Scope(db.ClimateBoards).SingleOrDefaultAsync(row => row.SensorId == id, ct);
        if (registeredBoard != (board is not null) || board is not null && (board.OwnerId != actor
            || !new ClimateGatewayBoard(company, branch, board.OwnerId, board.KeyHash, board.Active && sensor.Active).Accepts(credential)))
            throw new ClimateGatewayKeyRejected();
        return (sensor, board);
    }

    internal async Task<ClimateReadingReceipt> ReceiveSitradAsync(Guid connection, Guid id, ClimateReadingInput input, CancellationToken ct)
    {
        var sensor = await LockSensorAsync(id, ct);
        if (sensor.Connection != Sitrad || !await Scope(db.ClimateSitradPoints)
            .AnyAsync(point => point.SensorId == id && point.ConnectionId == connection, ct)) throw new MissingRecord();
        if (!input.Measured.HasValue) throw new InvalidData("Informe o instante da leitura do Sitrad.");
        return await RecordAsync(sensor, input, ct);
    }

    public async Task<ClimateReadingReceipt> ReplayTestAsync(Guid alarm, CancellationToken ct)
    {
        Require(ClimatePermissions.DevicesConfigure);
        var row = await ReadAlarmAsync(alarm, ct);
        if (!row.Alarm.Simulated || row.Alarm.ReadingId is null) throw new InvalidData("A repetição é reservada à fonte de teste.");
        var reading = await Scope(db.ClimateReadings).AsNoTracking().SingleAsync(item => item.Id == row.Alarm.ReadingId, ct);
        return await RecordLocalAsync(row.SensorId, new(reading.OperationId, reading.Raw, reading.Measured, reading.EquipmentRunning), ct);
    }

    private async Task<ClimateReadingReceipt> RecordAsync(ClimateSensor sensor, ClimateReadingInput input, CancellationToken ct)
    {
        if (input.Operation == Guid.Empty) throw new InvalidData("Informe um identificador único da operação.");
        if (input.Temperature is not decimal temperature) throw new InvalidData("Digite a temperatura medida.");
        var raw = Temperature(temperature, sensor.Unit);
        var now = DateTimeOffset.UtcNow;
        var timestamp = (input.Measured ?? now).ToUniversalTime();
        var measured = new DateTimeOffset(timestamp.Ticks - timestamp.Ticks % TimeSpan.TicksPerSecond, TimeSpan.Zero);
        var records = Scope(db.ClimateReadings).AsNoTracking().Where(row => row.SensorId == sensor.Id);
        var prior = await records.SingleOrDefaultAsync(row => row.OperationId == input.Operation, ct);
        if (prior is not null)
        {
            if (prior.Raw != raw || input.Measured.HasValue && prior.Measured != measured || prior.EquipmentRunning != input.EquipmentRunning)
                throw new ConcurrentEdit("O identificador da operação pertence a uma leitura com outros dados.");
            return new(prior.Id, prior.Evaluated, true);
        }
        if (!sensor.Active) throw new InvalidData("Ative o sensor antes de registrar uma leitura.");
        if (measured > now.AddMinutes(2) || measured < now.AddYears(-5)) throw new InvalidData("Informe um horário de leitura válido.");
        if (await records.AnyAsync(row => row.Measured == measured, ct))
            throw new ConcurrentEdit("O sensor já tem outra leitura nesse horário.");
        var last = sensor.LastEvaluated;
        var evaluated = (!last.HasValue || measured > last)
            && (sensor.Connection == Test || measured >= now.AddMinutes(-Math.Max(10, 3 * sensor.SampleMinutes)));
        var reading = new ClimateReading { CompanyId = sensor.CompanyId, BranchId = sensor.BranchId, SensorId = sensor.Id,
            OperationId = input.Operation, ActorId = access.User.Id, Measured = measured, Received = now, Raw = raw,
            Temperature = decimal.Round(Temperature(raw + sensor.Offset, sensor.Unit), sensor.Precision, MidpointRounding.AwayFromZero),
            Source = sensor.Connection, Evaluated = evaluated, EquipmentRunning = input.EquipmentRunning };
        db.ClimateReadings.Add(reading);
        if (evaluated)
        {
            sensor.LastEvaluated = measured;
            await EvaluateAsync(sensor, reading, last, ct);
        }
        await db.SaveChangesAsync(ct);
        return new(reading.Id, evaluated, false);
    }
}
