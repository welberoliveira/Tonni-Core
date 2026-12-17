using System.Data;
using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Infrastructure;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task ClimateCommunicationDetectsControllerAndBoardSeparatelyAndReopensAfterRecovery()
    {
        var product = Products.Find("climatizacao")!;
        await using var db = Open(product.Slug);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var admin = await SignIn(db, "admin");
        var origin = admin.Unit;
        var foreign = admin.Units.First(unit => unit.BranchId != origin.BranchId && unit.Active);
        var audit = new AccessService(db, admin);
        var monitor = new ClimateMonitoring(db, admin, audit, new WorkService(db, admin, audit, product), product);
        var fixture = await PrepareJointVisitAsync(db, product, admin, ct);
        var local = (await monitor.TargetsAsync(ct)).Single(row => row.Equipment == fixture.Assets[0]);
        var hardware = "QA-CONT-" + fixture.Unique;
        var sensor = await monitor.SaveSensorAsync(null, new()
        {
            Name = "Sensor " + fixture.Unique, Room = local.Room, Equipment = local.Equipment, Hardware = hardware,
            Connection = ClimateMonitoring.Controller, SampleMinutes = 5, Minimum = 2, Maximum = 8
        }, ct);
        var board = await monitor.SaveBoardAsync(null, new(sensor, "Modelo fictício", fixture.Unique, true, 0), ct);
        var key = (await monitor.ChangeBoardKeyAsync(board, 1, true, ct))!;
        var digest = SHA256.HashData(Encoding.UTF8.GetBytes(key));
        var controller = await Rule(ClimateAlarmScenarios.ControllerLost, 5);
        var communication = await Rule(ClimateAlarmScenarios.BoardLost, 10);
        var start = DateTimeOffset.UtcNow.AddHours(-1);
        foreach (var rule in await db.ClimateAlarmRules.Where(row => row.SensorId == sensor).ToListAsync(ct))
            rule.MonitorFrom = start;
        var device = await db.ClimateBoards.SingleAsync(row => row.Id == board, ct);
        device.ProvisionedAt = start;
        device.LastContactAt = start;
        await db.SaveChangesAsync(ct);

        var company = new ClimateCompanyIdentity(db, admin, audit, new(db, admin, audit),
            new(db, admin, audit, product, new FileVerification(null, 0, false)));
        var current = await company.ReadAlarmOrderSettingsAsync(ct);
        await company.SaveAlarmOrderSettingsAsync(current with
        {
            Enabled = true, Options = current.Options with { ControllerLost = true, BoardLost = true, Diagnosis = true }
        }, ct);

        Assert.False(await Poll(controller, start.AddMinutes(4)));
        Assert.False(await Poll(communication, start.AddMinutes(6)));
        Assert.True(await Poll(controller, start.AddMinutes(6)));
        Assert.False(await Poll(controller, start.AddMinutes(7)));
        var first = Assert.Single(await OpenAlarms(ClimateAlarmScenarios.ControllerLost));
        Assert.Null(first.Alarm.ReadingId);
        Assert.Null(first.Alarm.Temperature);
        Assert.NotNull(first.Alarm.OrderId);
        Assert.Contains("cabeamento", first.Alarm.OrderDiagnosis);

        Assert.True(await Poll(controller, start.AddMinutes(11)));
        Assert.Empty(await OpenAlarms(ClimateAlarmScenarios.ControllerLost));
        Assert.Contains("placa está interrompido", (await monitor.ReadAlarmAsync(first.Alarm.Id, ct)).Alarm.EndReason);
        Assert.True(await Poll(communication, start.AddMinutes(11)));
        Assert.False(await Poll(communication, start.AddMinutes(12)));
        var lostBoard = Assert.Single(await OpenAlarms(ClimateAlarmScenarios.BoardLost));
        Assert.Null(lostBoard.Alarm.Temperature);
        Assert.Contains("conexão dela com a rede", lostBoard.Alarm.OrderDiagnosis);

        await Assert.ThrowsAsync<ClimateGatewayKeyRejected>(() => monitor.ReceiveBoardContactAsync(sensor, origin.CompanyId,
            origin.BranchId, admin.User.Id, new byte[32], ct));
        await monitor.ReceiveBoardContactAsync(sensor, origin.CompanyId, origin.BranchId, admin.User.Id, digest, ct);
        Assert.Empty((await monitor.ReadingsAsync(sensor, null, null, 1, ct)).Rows);
        var restored = DateTimeOffset.UtcNow;
        Assert.True(await Poll(communication, restored));
        Assert.Empty(await OpenAlarms(ClimateAlarmScenarios.BoardLost));
        Assert.Equal("O contato da placa voltou.", (await monitor.ReadAlarmAsync(lostBoard.Alarm.Id, ct)).Alarm.EndReason);
        Assert.True(await Poll(controller, restored));
        var noMeasurement = Assert.Single(await OpenAlarms(ClimateAlarmScenarios.ControllerLost));
        Assert.NotEqual(first.Alarm.Id, noMeasurement.Alarm.Id);
        await monitor.ReceiveGatewayAsync(sensor, origin.CompanyId, origin.BranchId, admin.User.Id, hardware,
            new(Guid.NewGuid(), 5, restored), ct, digest, registeredBoard: true);
        Assert.True(await Poll(controller, restored.AddMinutes(1)));
        Assert.Equal("O controlador voltou a enviar medições.", (await monitor.ReadAlarmAsync(noMeasurement.Alarm.Id, ct)).Alarm.EndReason);
        Assert.True(await Poll(communication, restored.AddMinutes(11)));
        var next = Assert.Single(await OpenAlarms(ClimateAlarmScenarios.BoardLost));
        Assert.NotEqual(lostBoard.Alarm.OrderId, next.Alarm.OrderId);
        Assert.False(await Poll(communication, restored.AddMinutes(12)));

        var outsider = await SignIn(db, "admin", foreign.CompanyId, foreign.BranchId);
        var otherAudit = new AccessService(db, outsider);
        var other = new ClimateMonitoring(db, outsider, otherAudit, new WorkService(db, outsider, otherAudit, product), product);
        await Assert.ThrowsAsync<MissingRecord>(() => other.ReadAlarmAsync(next.Alarm.Id, ct));
        await transaction.RollbackAsync(ct);

        Task<Guid> Rule(string scenario, int threshold) => monitor.SaveRuleAsync(null, new()
        {
            Sensor = sensor, Scenario = scenario, Name = ClimateAlarmScenarios.Label(scenario), DelayMinutes = threshold,
            AutomaticOrder = true, Assignee = admin.User.Id
        }, ct);
        Task<bool> Poll(Guid rule, DateTimeOffset at) =>
            monitor.CheckCommunicationAsync(origin.CompanyId, origin.BranchId, sensor, rule, admin.User.Id, at, ct);
        async Task<IReadOnlyList<ClimateAlarmRow>> OpenAlarms(string scenario) =>
            (await monitor.ListAlarmsAsync(sensor, null, null, "aberto", 1, ct, scenario)).Rows;
    }
}
