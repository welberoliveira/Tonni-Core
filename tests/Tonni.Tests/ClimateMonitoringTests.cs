using System.Data;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task ClimateMonitoringTracksThresholdsAndOpensOnlyOneAssignedOrderPerAlarm()
    {
        var product = Products.Find("climatizacao")!;
        await using var db = Open(product.Slug);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var access = await SignIn(db, "admin");
        var audit = new AccessService(db, access);
        var company = new CompanyService(db, access, audit);
        var work = new WorkService(db, access, audit, product);
        var assets = new ClimateAssets(db, access, audit, product);
        var monitoring = new ClimateMonitoring(db, access, audit, work, product);
        var stamp = Guid.NewGuid().ToString("N")[..8];
        var client = await company.AddClientAsync(new("Teste de monitoramento " + stamp, null, "Local fictício", "", ""), ct);
        var place = await assets.SaveAsync("locais", null, new() { ParentId = client, Name = "Local de teste", Address = "Rua fictícia, 1" }, ct);
        var room = await assets.SaveAsync("ambientes", null, new() { ParentId = place, Name = "Câmara de teste", Kind = "Escritório" }, ct);
        var catalog = await assets.SaveAsync("modelos-equipamentos", null, new() { Name = "Modelo " + stamp, Manufacturer = "Fabricante fictício",
            Kind = "Split", Capacity = 12000 }, ct);
        var equipment = await assets.SaveAsync("equipamentos", null, new() { ParentId = room, ModelId = catalog,
            Code = "Q" + stamp, Serial = stamp, Capacity = 12000 }, ct);
        var input = new ClimateSensorInput { Room = room, Equipment = equipment, Name = "Sensor " + stamp, Minimum = 2, Maximum = 8, Offset = .5m };

        await Assert.ThrowsAsync<InvalidData>(() => monitoring.PreviewSensorAsync(null, input with { Minimum = 9 }, ct));
        Assert.Equal(equipment, (await monitoring.PreviewSensorAsync(null, input, ct)).Equipment);
        var sensor = await monitoring.SaveSensorAsync(null, input, ct);
        Assert.Equal(sensor, Assert.Single((await monitoring.ListSensorsAsync(stamp, ClimateMonitoring.Test, false, 1, ct)).Rows).Sensor.Id);
        await monitoring.SaveSensorAsync(sensor, input with { Version = 1, Name = $"Sonda {stamp}" }, ct);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => monitoring.SaveSensorAsync(sensor, input with { Version = 1 }, ct));
        var ruleInput = new ClimateAlarmRuleInput { Sensor = sensor, Name = "Temperatura fora da faixa", Minimum = 2, Maximum = 8,
            DelayMinutes = 5, AutomaticOrder = true, Assignee = access.User.Id };
        await Assert.ThrowsAsync<InvalidData>(() => monitoring.PreviewRuleAsync(null, ruleInput with { Assignee = Guid.NewGuid() }, ct));
        var rule = await monitoring.SaveRuleAsync(null, ruleInput, ct);
        await monitoring.SaveRuleAsync(rule, ruleInput with { Version = 1, Name = "Temperatura fora da faixa revisada" }, ct);

        var time = DateTimeOffset.UtcNow.AddHours(-2);
        var high1 = new ClimateReadingInput(Guid.NewGuid(), 8.1m, time);
        var high2 = new ClimateReadingInput(Guid.NewGuid(), 9m, time.AddMinutes(5));
        Assert.True((await monitoring.RecordLocalAsync(sensor, high1, ct)).Evaluated);
        Assert.Empty((await monitoring.ListAlarmsAsync(sensor, null, null, null, 1, ct)).Rows);
        var received = await monitoring.RecordLocalAsync(sensor, high2, ct);
        Assert.Equal(received.Id, (await monitoring.RecordLocalAsync(sensor, high2, ct)).Id);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => monitoring.RecordLocalAsync(sensor, high2 with { Temperature = 10 }, ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => monitoring.RecordLocalAsync(sensor, high2 with { Operation = Guid.NewGuid() }, ct));
        await monitoring.RecordLocalAsync(sensor, new(Guid.NewGuid(), 10, time.AddMinutes(6)), ct);
        Assert.False((await monitoring.RecordLocalAsync(sensor, new(Guid.NewGuid(), 5, time.AddMinutes(1)), ct)).Evaluated);
        var report = await monitoring.ReadingsAsync(sensor, time.AddMinutes(2), time.AddMinutes(9), 1, ct);
        Assert.Equal(2, report.Rows.Count);
        Assert.Equal(10.5m, report.Rows[0].Temperature);
        var first = Assert.Single((await monitoring.ListAlarmsAsync(sensor, null, null, "aberto", 1, ct)).Rows);
        Assert.True(first.Alarm.Simulated);
        Assert.Equal(2, first.Alarm.RuleVersion);
        Assert.Equal(9.5m, first.Alarm.Temperature);
        Assert.True(first.MayOpenOrder);
        Assert.Equal(received.Id, (await monitoring.ReplayTestAsync(first.Alarm.Id, ct)).Id);
        var order = await work.GetAsync(first.Alarm.OrderId!.Value, false, ct);
        Assert.StartsWith("Teste de alarme", order.Order.Title);
        Assert.Equal(access.User.Id, order.Order.AssignedId);
        Assert.Equal(client, order.Order.ClientUnitId);
        Assert.Equal(equipment, order.ClimateEquipment!.EquipmentId);
        Assert.Equal(first.Alarm.Id, await monitoring.AlarmForOrderAsync(order.Order.Id, ct));
        await monitoring.AcknowledgeAsync(first.Alarm.Id, first.Alarm.Version, "Conferido", ct);
        await monitoring.RecordLocalAsync(sensor, new(Guid.NewGuid(), 5, time.AddMinutes(7)), ct);

        await monitoring.RecordLocalAsync(sensor, new(Guid.NewGuid(), 0, time.AddMinutes(8)), ct);
        await monitoring.RecordLocalAsync(sensor, new(Guid.NewGuid(), 0, time.AddMinutes(30)), ct);
        Assert.Empty((await monitoring.ListAlarmsAsync(sensor, null, null, "aberto", 1, ct)).Rows);
        await monitoring.RecordLocalAsync(sensor, new(Guid.NewGuid(), 0, time.AddMinutes(35)), ct);
        var second = Assert.Single((await monitoring.ListAlarmsAsync(sensor, null, null, "aberto", 1, ct)).Rows);
        Assert.Equal(ClimateMonitoring.Below, second.Alarm.Direction);
        Assert.NotEqual(first.Alarm.OrderId, second.Alarm.OrderId);
        await monitoring.SaveSensorAsync(sensor, input with { Version = 2, Active = false, Name = $"Sonda {stamp}" }, ct);
        Assert.Equal(2, (await monitoring.ListAlarmsAsync(sensor, null, null, "encerrado", 1, ct)).Rows.Count);
        Assert.Empty((await monitoring.ListSensorsAsync(stamp, null, false, 1, ct)).Rows);
        await Assert.ThrowsAsync<InvalidData>(() => monitoring.RecordLocalAsync(sensor, new(Guid.NewGuid(), 0, time.AddMinutes(36)), ct));

        var gateway = await monitoring.SaveSensorAsync(null, input with { Name = "Gateway " + stamp,
            Connection = ClimateMonitoring.Sitrad, Hardware = "CANAL-1" }, ct);
        await Assert.ThrowsAsync<InvalidData>(() => monitoring.RecordLocalAsync(gateway, high1, ct));
        var live = new ClimateReadingInput(Guid.NewGuid(), 5.2m, DateTimeOffset.UtcNow.AddMinutes(-1));
        await Assert.ThrowsAsync<InvalidData>(() => monitoring.ReceiveGatewayAsync(gateway, access.CompanyId, access.BranchId,
            access.User.Id, "CANAL-2", live, ct));
        Assert.True((await monitoring.ReceiveGatewayAsync(gateway, access.CompanyId, access.BranchId, access.User.Id, "CANAL-1", live, ct)).Evaluated);
        Assert.Equal(ClimateMonitoring.Sitrad, Assert.Single((await monitoring.ReadingsAsync(gateway, null, null, 1, ct)).Rows).Source);
        var otherUnit = access.Units.FirstOrDefault(row => row.Active && row.BranchId != access.BranchId);
        // The gateway resolves only its configured unit, so obtain the full set again before checking the other branch.
        var fullAccess = await SignIn(db, "admin");
        otherUnit ??= fullAccess.Units.First(row => row.Active && row.BranchId != fullAccess.BranchId);
        var other = await SignIn(db, "admin", otherUnit.CompanyId, otherUnit.BranchId);
        var otherAudit = new AccessService(db, other);
        var isolated = new ClimateMonitoring(db, other, otherAudit, new WorkService(db, other, otherAudit, product), product);
        await Assert.ThrowsAsync<MissingRecord>(() => isolated.ReadSensorAsync(sensor, ct));
        await Assert.ThrowsAsync<MissingRecord>(() => isolated.ReadAlarmAsync(second.Alarm.Id, ct));
    }
}
