using System.Data;
using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task ClimateBoardLinksEquipmentAndAcceptsOnlyCurrentCredentialWithinBranch()
    {
        var product = Products.Find("climatizacao")!;
        await using var db = Open(product.Slug);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var admin = await SignIn(db, "admin");
        var other = admin.Units.First(unit => unit.Active && unit.BranchId != admin.BranchId);
        var audit = new AccessService(db, admin);
        var monitoring = new ClimateMonitoring(db, admin, audit, new WorkService(db, admin, audit, product), product);
        var fixture = await PrepareJointVisitAsync(db, product, admin, ct);
        var target = (await monitoring.TargetsAsync(ct)).Single(row => row.Equipment == fixture.Assets[0]);
        var hardware = $"PL-{fixture.Unique}";
        var sensorInput = new ClimateSensorInput { Name = $"Sensor {fixture.Unique}", Room = target.Room, Equipment = target.Equipment,
            Hardware = hardware, Connection = ClimateMonitoring.Controller, Minimum = 2, Maximum = 8 };
        var sensor = await monitoring.SaveSensorAsync(null, sensorInput, ct);
        var testSensor = await monitoring.SaveSensorAsync(null, sensorInput with { Name = $"Local {fixture.Unique}", Connection = ClimateMonitoring.Test }, ct);
        var input = new ClimateBoardInput(sensor, $"Modelo {fixture.Unique}", $"Série {fixture.Unique}", true, 0);

        Assert.Contains(await monitoring.BoardSensorsAsync(ct), row => row.Id == sensor);
        Assert.DoesNotContain(await monitoring.BoardSensorsAsync(ct), row => row.Id == testSensor);
        await Assert.ThrowsAsync<InvalidData>(() => monitoring.SaveBoardAsync(null, input with { Sensor = testSensor }, ct));
        var id = await monitoring.SaveBoardAsync(null, input, ct);
        Assert.Equal(id, await monitoring.BoardBySensorAsync(sensor, ct));
        Assert.DoesNotContain(await monitoring.BoardSensorsAsync(ct), row => row.Id == sensor);
        await Assert.ThrowsAsync<InvalidData>(() => monitoring.SaveBoardAsync(null, input, ct));
        await Assert.ThrowsAsync<InvalidData>(() => monitoring.SaveSensorAsync(sensor, sensorInput with { Hardware = "Outra placa", Version = 1 }, ct));

        var initial = await monitoring.ReadBoardAsync(id, ct);
        Assert.Equal(target.Equipment, initial.EquipmentId);
        Assert.Equal("Sem credencial", initial.Communication);
        var byClient = await monitoring.ListBoardsAsync(fixture.Unique, input.Model, initial.ClientId, 2, 10, ct);
        Assert.Equal(1, byClient.Page);
        Assert.Equal(10, byClient.Size);
        Assert.Equal(1, byClient.Total);
        Assert.Equal(id, Assert.Single(byClient.Rows).Id);
        Assert.Equal(0, (await monitoring.ListBoardsAsync(hardware, null, Guid.NewGuid(), 1, 25, ct)).Total);
        Assert.Contains(input.Model!, (await monitoring.BoardFiltersAsync(ct)).Models);
        Assert.Contains((await monitoring.BoardFiltersAsync(ct)).Clients, row => row.Id == initial.ClientId);
        await monitoring.SaveBoardAsync(id, input with { Model = $"Revisado {fixture.Unique}", Version = initial.Version }, ct);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => monitoring.ChangeBoardKeyAsync(id, initial.Version, true, ct));

        var current = await monitoring.ReadBoardAsync(id, ct);
        var key = Assert.IsType<string>(await monitoring.ChangeBoardKeyAsync(id, current.Version, true, ct));
        var digest = SHA256.HashData(Encoding.UTF8.GetBytes(key));
        var boardGateway = Assert.IsType<ClimateGatewayBoard>(await monitoring.FindBoardGatewayAsync(sensor, ct));
        Assert.True(boardGateway.Accepts(digest));
        Assert.NotEqual(key, boardGateway.Hash);
        Assert.Equal("Aguardando primeira leitura", (await monitoring.ReadBoardAsync(id, ct)).Communication);

        var reading = new ClimateReadingInput(Guid.NewGuid(), 5, DateTimeOffset.UtcNow.AddSeconds(-2));
        Task<ClimateReadingReceipt> Send(byte[]? presented, bool registered = true, string firmware = "1.4", int signal = -65) =>
            monitoring.ReceiveGatewayAsync(sensor, admin.CompanyId, admin.BranchId, admin.User.Id, hardware, reading, ct,
                presented, registered, firmware, signal);

        await Assert.ThrowsAsync<ClimateGatewayKeyRejected>(() => Send(null, false));
        await Assert.ThrowsAsync<ClimateGatewayKeyRejected>(() => Send(new byte[32]));
        await Assert.ThrowsAsync<InvalidData>(() => Send(digest, signal: 5));
        var received = await Send(digest);
        Assert.True(received.Evaluated);
        Assert.True((await Send(digest, firmware: "2.0", signal: -40)).Repeated);
        var connected = await monitoring.ReadBoardAsync(id, ct);
        Assert.Equal("Comunicando", connected.Communication);
        Assert.Equal("1.4", connected.Firmware);
        Assert.Equal(-65, connected.SignalDbm);
        Assert.NotNull(connected.LastContactAt);
        Assert.Equal(received.Id, Assert.Single((await monitoring.ReadingsAsync(sensor, null, null, 1, ct)).Rows).Id);

        var rotated = Assert.IsType<string>(await monitoring.ChangeBoardKeyAsync(id, connected.Version, true, ct));
        Assert.NotEqual(key, rotated);
        await Assert.ThrowsAsync<ClimateGatewayKeyRejected>(() => Send(digest));
        var updated = await monitoring.ReadBoardAsync(id, ct);
        Assert.Equal("Aguardando primeira leitura", updated.Communication);
        await monitoring.ChangeBoardKeyAsync(id, updated.Version, false, ct);
        Assert.False(Assert.IsType<ClimateGatewayBoard>(await monitoring.FindBoardGatewayAsync(sensor, ct))
            .Accepts(SHA256.HashData(Encoding.UTF8.GetBytes(rotated))));

        var technician = await SignIn(db, "tecnico", admin.CompanyId, admin.BranchId);
        var technicianAudit = new AccessService(db, technician);
        var technicianMonitor = new ClimateMonitoring(db, technician, technicianAudit, new WorkService(db, technician, technicianAudit, product), product);
        await Assert.ThrowsAsync<AccessDenied>(() => technicianMonitor.ChangeBoardKeyAsync(id, updated.Version + 1, true, ct));
        var outside = await SignIn(db, "admin", other.CompanyId, other.BranchId);
        var outsideAudit = new AccessService(db, outside);
        var isolated = new ClimateMonitoring(db, outside, outsideAudit, new WorkService(db, outside, outsideAudit, product), product);
        await Assert.ThrowsAsync<MissingRecord>(() => isolated.ReadBoardAsync(id, ct));
        Assert.Empty((await isolated.ListBoardsAsync(hardware, null, null, 1, 25, ct)).Rows);
        await transaction.RollbackAsync(ct);
    }
}
