using System.Data;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Infrastructure;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task ClimateAlarmScenariosFollowSamplesAndPreserveTheDiagnosisOnTheAssignedOrder()
    {
        var connection = Environment.GetEnvironmentVariable("TONNI_TEST_BILLING_DATABASE")
            ?? throw new InvalidOperationException("Configure o banco de testes local.");
        var product = Products.Find("climatizacao")!;
        await using var db = new TonniDb((DbContextOptions<TonniDb>)TonniDb.UseTonniMySql(new DbContextOptionsBuilder<TonniDb>(), connection).Options, product);
        var ct = CancellationToken.None;
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        var adminId = (await SignIn(db, "admin")).User.Id;
        var techId = (await SignIn(db, "tecnico")).User.Id;
        var name = "QA cenários clima " + Guid.NewGuid().ToString("N")[..8];
        var company = new Company { Name = name };
        var matrix = new Branch { CompanyId = company.Id, Name = "Matriz fictícia", Headquarters = true };
        var branch = new Branch { CompanyId = company.Id, Name = "Filial fictícia" };
        db.AddRange(company, matrix, branch, Membership(matrix, adminId, Roles.Administrator, Permission.Standard),
            Membership(branch, adminId, Roles.Administrator, [.. Permission.Standard, ClimatePermissions.SettingsDenied]),
            Membership(matrix, techId, Roles.Technician, [Permission.Operations, ClimatePermissions.IoTCustom]));
        await db.SaveChangesAsync(ct);
        var admin = await SignIn(db, "admin", company.Id, matrix.Id);
        var audit = new AccessService(db, admin);
        var clients = new CompanyService(db, admin, audit);
        var identity = Identity(admin);
        var monitor = Monitor(admin);
        var client = await clients.AddClientAsync(new(name, null, "Rua fictícia", "", ""), ct);
        var assets = new ClimateAssets(db, admin, audit, product);
        var place = await assets.SaveAsync("locais", null, new() { ParentId = client, Name = "Local de teste" }, ct);
        var room = await assets.SaveAsync("ambientes", null, new() { ParentId = place, Name = "Sala de teste", Kind = "Escritório" }, ct);
        var firstTime = DateTimeOffset.UtcNow.AddHours(-5);
        var initial = await identity.ReadAlarmOrderSettingsAsync(ct);
        Assert.True(initial.Enabled);
        Assert.True(initial.Options.Outside);
        Assert.False(initial.Options.Target);

        var target = await Sensor("Sensor de meta");
        var targetRule = Rule(target, ClimateAlarmScenarios.Target, 10, 0.5m);
        Assert.Equal(ClimateAlarmScenarios.Target, (await monitor.PreviewRuleAsync(null, targetRule, ct)).Scenario);
        await monitor.SaveRuleAsync(null, targetRule, ct);
        await Read(target, 0, 8);
        await Read(target, 5, 8);
        Assert.Empty(await Open(target));
        await Read(target, 10, 8.5m);
        var disabled = Assert.Single(await Open(target));
        Assert.Null(disabled.Alarm.OrderId);
        Assert.Contains("Cenário desativado", disabled.Alarm.AutomaticOrderDecision);
        Assert.Contains("7,5", disabled.Alarm.ScenarioEvidence);
        await Read(target, 15, 7);
        Assert.Empty(await Open(target));

        var enabled = initial with { Options = new(true, true, true, true, true) };
        await identity.SaveAlarmOrderSettingsAsync(enabled, ct);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => identity.SaveAlarmOrderSettingsAsync(enabled, ct));
        await Read(target, 20, 8);
        await Read(target, 25, 8.2m);
        await Read(target, 30, 8.5m);
        var metAlert = Assert.Single(await Open(target));
        var assigned = Assert.IsType<Guid>(metAlert.Alarm.OrderId);
        Assert.Contains("carga térmica", metAlert.Alarm.OrderDiagnosis);
        Assert.Equal(techId, await db.Orders.Where(row => row.Id == assigned).Select(row => row.AssignedId).SingleAsync(ct));
        var order = await new WorkService(db, admin, audit, product).GetAsync(assigned, false, ct);
        Assert.Equal(new ClimateOrderLocation(place, "Local de teste", room, "Sala de teste"), order.ClimateOpening!.Location);
        Assert.Equal("Corretiva", order.ClimateOpening.Category);
        Assert.Equal(metAlert.Alarm.ScenarioEvidence, order.ClimateOpening.Problem);
        Assert.Equal(metAlert.Alarm.Id, (await monitor.AlarmSourceForOrderAsync(assigned, ct))!.Id);
        Assert.Single((await monitor.ListAlarmsAsync(target, null, null, "aberto", 1, ct, ClimateAlarmScenarios.Target)).Rows);
        Assert.Empty((await monitor.ListAlarmsAsync(target, null, null, "aberto", 1, ct, ClimateAlarmScenarios.Restart)).Rows);

        var restart = await Sensor("Sensor de partida");
        await monitor.SaveRuleAsync(null, Rule(restart, ClimateAlarmScenarios.Restart, 5, 0.5m), ct);
        await Read(restart, 0, 9, true);
        await Read(restart, 5, 9, true);
        await Read(restart, 10, 9, false);
        await Read(restart, 15, 9, true);
        await Read(restart, 20, 9);
        await Read(restart, 25, 9, true);
        Assert.Empty(await Open(restart));
        await Read(restart, 30, 9, false);
        await Read(restart, 35, 9, true);
        var reading = new ClimateReadingInput(Guid.NewGuid(), 9, firstTime.AddMinutes(40), true);
        await monitor.RecordLocalAsync(restart, reading, ct);
        var cycle = Assert.Single(await Open(restart));
        Assert.Contains("Religamento confirmado", cycle.Alarm.ScenarioEvidence);
        Assert.True((await monitor.ReplayTestAsync(cycle.Alarm.Id, ct)).Repeated);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => monitor.RecordLocalAsync(restart, reading with { EquipmentRunning = false }, ct));
        await Read(restart, 45, 7, true);
        await Read(restart, 50, 9, true);
        Assert.Empty(await Open(restart));
        Assert.NotNull((await monitor.ReadAlarmAsync(cycle.Alarm.Id, ct)).Alarm.Ended);

        var warming = await Sensor("Sensor de tendência");
        var trendRule = Rule(warming, ClimateAlarmScenarios.Warming, 15, 1.2m);
        await Assert.ThrowsAsync<InvalidData>(() => monitor.SaveRuleAsync(null, trendRule with { DelayMinutes = 5 }, ct));
        await monitor.SaveRuleAsync(null, trendRule, ct);
        await Read(warming, 0, 6);
        await Read(warming, 5, 6.7m);
        Assert.Empty(await Open(warming));
        await Read(warming, 10, 7.2m);
        var trend = Assert.Single(await Open(warming));
        Assert.Contains("3 leituras consecutivas", trend.Alarm.ScenarioEvidence);
        await Read(warming, 15, 7.8m);
        Assert.Equal(trend.Alarm.Id, Assert.Single(await Open(warming)).Alarm.Id);
        await Read(warming, 20, 7.8m);
        await Read(warming, 25, 8.2m);
        await Read(warming, 45, 8.9m);
        await Read(warming, 50, 9.5m);
        Assert.Empty(await Open(warming));

        var current = await identity.ReadAlarmOrderSettingsAsync(ct);
        await identity.SaveAlarmOrderSettingsAsync(current with { Options = current.Options with { Diagnosis = false } }, ct);
        Assert.Equal(metAlert.Alarm.OrderDiagnosis, (await monitor.AlarmSourceForOrderAsync(assigned, ct))!.Diagnosis);
        var technician = await SignIn(db, "tecnico", company.Id, matrix.Id);
        var forTechnician = await Monitor(technician).AlarmSourceForOrderAsync(assigned, ct);
        Assert.Null(forTechnician!.Id);
        Assert.Equal(metAlert.Alarm.OrderDiagnosis, forTechnician.Diagnosis);
        await Assert.ThrowsAsync<AccessDenied>(() => Identity(technician).SaveAlarmOrderSettingsAsync(enabled, ct));
        var elsewhere = await SignIn(db, "admin", company.Id, branch.Id);
        Assert.Null(await Monitor(elsewhere).AlarmSourceForOrderAsync(assigned, ct));
        await Assert.ThrowsAsync<AccessDenied>(() => Identity(elsewhere).SaveAlarmOrderSettingsAsync(enabled, ct));
        await tx.RollbackAsync(ct);

        Task<Guid> Sensor(string label) => monitor.SaveSensorAsync(null, new()
        {
            Room = room, Name = label, Minimum = 2, Maximum = 12, Setpoint = 7
        }, ct);
        ClimateAlarmRuleInput Rule(Guid sensor, string scenario, int minutes, decimal variation) => new()
        {
            Sensor = sensor, Name = ClimateAlarmScenarios.Label(scenario), Scenario = scenario,
            DelayMinutes = minutes, Variation = variation, AutomaticOrder = true, Assignee = techId
        };
        Task<ClimateReadingReceipt> Read(Guid sensor, int minutes, decimal value, bool? running = null) =>
            monitor.RecordLocalAsync(sensor, new(Guid.NewGuid(), value, firstTime.AddMinutes(minutes), running), ct);
        async Task<IReadOnlyList<ClimateAlarmRow>> Open(Guid sensor) =>
            (await monitor.ListAlarmsAsync(sensor, null, null, "aberto", 1, ct)).Rows;
        ClimateCompanyIdentity Identity(Access actor)
        {
            var log = new AccessService(db, actor);
            return new(db, actor, log, new(db, actor, log), new(db, actor, log, product, new FileVerification(null, 0, false)));
        }
        ClimateMonitoring Monitor(Access actor)
        {
            var log = new AccessService(db, actor);
            return new(db, actor, log, new(db, actor, log, product), product);
        }
        static Membership Membership(Branch unit, Guid actor, string role, string[] permissions) =>
            new() { CompanyId = unit.CompanyId, BranchId = unit.Id, AccountId = actor, Role = role, Permissions = permissions };
    }
}
