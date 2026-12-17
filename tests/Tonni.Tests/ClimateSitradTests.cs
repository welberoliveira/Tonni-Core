using System.Data;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task ClimateSitradProtectsCredentialsAndRecordsScopedReadingsForTheBoundPoint()
    {
        var product = Products.Find("climatizacao")!;
        await using var db = Open(product.Slug);
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var admin = await SignIn(db, "admin");
        var otherUnit = admin.Units.First(unit => unit.Active && unit.BranchId != admin.BranchId);
        var audit = new AccessService(db, admin);
        var protection = new EphemeralDataProtectionProvider();
        var service = new ClimateSitradConnections(db, admin, audit, protection);
        var monitoring = new ClimateMonitoring(db, admin, audit, new(db, admin, audit, product), product);
        var customer = await PrepareJointVisitAsync(db, product, admin, ct);
        var assets = new ClimateAssets(db, admin, audit, product);
        var equipment = await assets.GetAsync("equipamentos", customer.Assets[0], ct);
        var sensor = await monitoring.SaveSensorAsync(null, new()
        {
            Name = "Sonda " + customer.Unique, Room = equipment.Form.ParentId!.Value, Equipment = equipment.Id,
            Connection = ClimateMonitoring.Sitrad, Hardware = "SITRAD-7-A", Minimum = 2, Maximum = 8, SampleMinutes = 1
        }, ct);

        var input = new ClimateSitradInput("Conexão " + customer.Unique, customer.Client, "https://sitrad.example:8002",
            "leitor-ficticio", "senha de demonstração", new string('b', 64));
        await Assert.ThrowsAsync<InvalidData>(() => service.SaveAsync(null, input with { Server = "http://sitrad.example" }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => service.SaveAsync(null, input with { Password = null }, ct));
        var id = await service.SaveAsync(null, input, ct);
        var connection = Assert.Single((await service.ListAsync(customer.Unique, false, 1, ct)).Rows);
        Assert.Equal("https://sitrad.example:8002/api/v1/", connection.Server);
        Assert.Equal(id, connection.Id);
        Assert.DoesNotContain(input.Password!, JsonSerializer.Serialize(await service.ReadAsync(id, ct)));
        Assert.DoesNotContain(input.Password!, (await db.ClimateSitradConnections.AsNoTracking().SingleAsync(row => row.Id == id, ct)).ProtectedPassword);
        Assert.Equal(sensor, Assert.Single(await service.SensorsAsync(id, ct)).Id);
        var point = new ClimateSitradPointInput(sensor, 7, "A");
        await service.SavePointAsync(id, null, point, ct);
        var originalPoint = Assert.Single((await service.ReadAsync(id, ct)).Points);
        await service.RemovePointAsync(id, sensor, originalPoint.Version, ct);
        await service.SavePointAsync(id, null, point, ct);
        await Assert.ThrowsAsync<InvalidData>(() => monitoring.SaveBoardAsync(null, new(sensor, "Controlador fictício", "123", true, 0), ct));

        var key = Assert.IsType<string>(await service.ChangeKeyAsync(id, connection.Version, true, ct));
        var digest = SHA256.HashData(Encoding.UTF8.GetBytes(key));
        await Assert.ThrowsAsync<ClimateGatewayKeyRejected>(() => service.CollectorConfigurationAsync(id, new byte[32], ct));
        var protectedRow = await db.ClimateSitradConnections.AsNoTracking().SingleAsync(row => row.Id == id, ct);
        Assert.Equal(Convert.ToHexString(digest), protectedRow.CollectorKeyHash);
        var config = await service.CollectorConfigurationAsync(id, digest, ct);
        Assert.Equal(input.Password, config.Password);
        Assert.Equal(new SitradCollectorPoint(sensor, 7, "A", "°C", 1), Assert.Single(config.Points));

        var controllerRule = await monitoring.SaveRuleAsync(null, new()
        {
            Sensor = sensor, Scenario = ClimateAlarmScenarios.ControllerLost, Name = "Sem medição no Sitrad", DelayMinutes = 1
        }, ct);
        var scope = admin.Unit;
        var policy = await db.ClimateAlarmRules.SingleAsync(row => row.Id == controllerRule, ct);
        policy.MonitorFrom = DateTimeOffset.UtcNow.AddMinutes(-5);
        await db.SaveChangesAsync(ct);
        Assert.False(await monitoring.CheckCommunicationAsync(scope.CompanyId, scope.BranchId, sensor, controllerRule,
            admin.User.Id, DateTimeOffset.UtcNow, ct));
        await Assert.ThrowsAsync<ClimateGatewayKeyRejected>(() => service.ReceiveCollectorContactAsync(id, new byte[32], ct));
        await service.ReceiveCollectorContactAsync(id, digest, ct);
        Assert.True(await monitoring.CheckCommunicationAsync(scope.CompanyId, scope.BranchId, sensor, controllerRule,
            admin.User.Id, DateTimeOffset.UtcNow, ct));
        var communication = Assert.Single((await monitoring.ListAlarmsAsync(sensor, null, null, "aberto", 1, ct,
            ClimateAlarmScenarios.ControllerLost)).Rows);
        Assert.Null(communication.Alarm.Temperature);
        Assert.Null(communication.Alarm.OrderId);

        var rule = new ClimateAlarmRuleInput { Sensor = sensor, Name = "Limite do Sitrad", Minimum = 2, Maximum = 8, DelayMinutes = 0,
            AutomaticOrder = true, Assignee = admin.User.Id };
        await monitoring.SaveRuleAsync(null, rule, ct);
        var now = DateTimeOffset.UtcNow;
        var reading = new ClimateReadingInput(Guid.NewGuid(), 14.2m, now);
        await Assert.ThrowsAsync<MissingRecord>(() => service.ReceiveAsync(id, Guid.NewGuid(), digest, reading, monitoring, ct));
        await Assert.ThrowsAsync<ClimateGatewayKeyRejected>(() => monitoring.ReceiveGatewayAsync(sensor, admin.CompanyId, admin.BranchId,
            admin.User.Id, "SITRAD-7-A", reading, ct));
        var receipt = await service.ReceiveAsync(id, sensor, digest, reading, monitoring, ct);
        Assert.True(receipt.Evaluated);
        Assert.True((await service.ReceiveAsync(id, sensor, digest, reading, monitoring, ct)).Repeated);
        Assert.Equal(14.2m, Assert.Single((await monitoring.ReadingsAsync(sensor, null, null, 1, ct)).Rows).Temperature);
        Assert.True(await monitoring.CheckCommunicationAsync(scope.CompanyId, scope.BranchId, sensor, controllerRule,
            admin.User.Id, DateTimeOffset.UtcNow, ct));
        Assert.NotNull((await monitoring.ReadAlarmAsync(communication.Alarm.Id, ct)).Alarm.Ended);
        var alarm = Assert.Single((await monitoring.ListAlarmsAsync(sensor, null, null, "aberto", 1, ct)).Rows);
        Assert.NotNull(alarm.Alarm.OrderId);
        Assert.False(alarm.Alarm.Simulated);
        await Assert.ThrowsAsync<InvalidData>(() => service.RemovePointAsync(id, sensor, originalPoint.Version, ct));
        await Assert.ThrowsAsync<InvalidData>(() => service.SavePointAsync(id, sensor, point with { Channel = "B", Version = originalPoint.Version }, ct));
        var updated = (await service.ReadAsync(id, ct)).Connection;
        await service.SaveAsync(id, input with { Version = updated.Version, Password = "senha substituída" }, ct);
        await Assert.ThrowsAsync<ClimateGatewayKeyRejected>(() => service.ReceiveAsync(id, sensor, digest, reading, monitoring, ct));
        var outside = await SignIn(db, "admin", otherUnit.CompanyId, otherUnit.BranchId);
        var isolated = new ClimateSitradConnections(db, outside, new(db, outside), protection);
        await Assert.ThrowsAsync<MissingRecord>(() => isolated.ReadAsync(id, ct));
        var tech = await SignIn(db, "tecnico");
        await Assert.ThrowsAsync<AccessDenied>(() => new ClimateSitradConnections(db, tech, new(db, tech), protection)
            .ListAsync(null, false, 1, ct));
        await tx.RollbackAsync(ct);
    }
}
