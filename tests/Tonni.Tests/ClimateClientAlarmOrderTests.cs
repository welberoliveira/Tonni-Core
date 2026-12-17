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
    public async Task ClimateClientAlarmOrdersRespectCompanySensorAndClientPolicies()
    {
        var connection = Environment.GetEnvironmentVariable("TONNI_TEST_BILLING_DATABASE")
            ?? throw new InvalidOperationException("Configure o banco de testes local.");
        var product = Products.Find("climatizacao")!;
        await using var db = new TonniDb((DbContextOptions<TonniDb>)TonniDb.UseTonniMySql(new DbContextOptionsBuilder<TonniDb>(), connection).Options, product);
        var ct = CancellationToken.None;
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        var administrator = (await SignIn(db, "admin")).User.Id;
        var technician = (await SignIn(db, "tecnico")).User.Id;
        var name = "QA Alarme do cliente " + Guid.NewGuid().ToString("N")[..8];
        var business = new Company { Name = name };
        var matrix = new Branch { CompanyId = business.Id, Name = "Matriz", Headquarters = true };
        var outside = new Branch { CompanyId = business.Id, Name = "Outra filial" };
        var owner = new Account { Issuer = "teste-alarme-cliente", Subject = Guid.NewGuid().ToString("N"), Name = "Responsável autorizado", Email = "responsavel@example.invalid" };
        var external = new Account { Issuer = "teste-alarme-cliente", Subject = Guid.NewGuid().ToString("N"), Name = "Responsável de outra filial", Email = "externo@example.invalid" };
        var ownMembership = Link(matrix, owner.Id, Roles.Technician, [Permission.Operations]);
        db.AddRange(business, matrix, outside, owner, external, ownMembership,
            Link(matrix, administrator, Roles.Administrator, Permission.Standard), Link(outside, external.Id, Roles.Technician, [Permission.Operations]),
            Link(matrix, technician, Roles.Technician, [Permission.Operations, Permission.Clients, ClimatePermissions.IoTCustom,
                ClimatePermissions.DevicesRead, ClimatePermissions.DevicesConfigure, "clima-conta-propria-instalacao"]));
        await db.SaveChangesAsync(ct);
        var admin = await SignIn(db, "admin", business.Id, matrix.Id);
        var audit = new AccessService(db, admin);
        var company = new CompanyService(db, admin, audit);
        var monitoring = Monitor(admin);
        var identity = new ClimateCompanyIdentity(db, admin, audit, company, new(db, admin, audit, product, new FileVerification(null, 0, false)));
        Assert.True((await identity.ReadAsync(ct)).Service.UseSensorAutomaticOrders);
        var clientInput = new ClientInput(name, null, "Rua fictícia", "", "", ClimateProfile: new(SecurityClientTypes.Individual, null, "Observação fictícia"));
        var client = await company.AddClientAsync(clientInput, ct);
        var supplier = await company.ClientAsync(client, ct);
        Assert.Equal("Observação fictícia", supplier.ClimateProfile?.Notes);
        Assert.Null(supplier.ClimateProfile?.AlarmOrder);

        var assets = new ClimateAssets(db, admin, audit, product);
        var place = await assets.SaveAsync("locais", null, new() { ParentId = client, Name = "Local de teste" }, ct);
        var room = await assets.SaveAsync("ambientes", null, new() { ParentId = place, Name = "Ambiente de teste", Kind = "Escritório" }, ct);
        var sensor = await monitoring.SaveSensorAsync(null, new() { Room = room, Name = "Sensor de teste", Minimum = 2, Maximum = 8 }, ct);
        var rule = new ClimateAlarmRuleInput { Sensor = sensor, Name = "Limites do sensor", Minimum = 2, Maximum = 8,
            AutomaticOrder = true, Assignee = administrator };
        var ruleId = await monitoring.SaveRuleAsync(null, rule, ct);
        var time = DateTimeOffset.UtcNow.AddHours(-1);
        var original = await TriggerAsync(monitoring);
        Assert.Equal("Abertura automática definida na regra do sensor.", original.Alarm.AutomaticOrderDecision);
        Assert.Equal(administrator, await AssignedAsync(original));
        Assert.True((await monitoring.ReplayTestAsync(original.Alarm.Id, ct)).Repeated);
        Assert.Single((await monitoring.ListAlarmsAsync(sensor, null, null, null, 1, ct)).Rows);

        await SetCompanyAsync(false);
        var paused = await TriggerAsync(monitoring);
        Assert.Null(paused.Alarm.OrderId);
        Assert.Contains("desativada na empresa", paused.Alarm.AutomaticOrderDecision);
        var old = await monitoring.ReadAlarmAsync(original.Alarm.Id, ct);
        Assert.Equal(original.Alarm.OrderId, old.Alarm.OrderId);
        Assert.Equal(original.Alarm.AutomaticOrderDecision, old.Alarm.AutomaticOrderDecision);

        await SetCompanyAsync(true);
        await SetClientAsync(new(ClimateAlarmOrderPolicy.No, external.Id));
        var off = await TriggerAsync(monitoring);
        Assert.Null(off.Alarm.OrderId);
        Assert.Null(off.Alarm.OrderIssue);
        Assert.Contains("desativada para o cliente", off.Alarm.AutomaticOrderDecision);
        Assert.NotEqual(Guid.Empty, await monitoring.OpenOrderAsync(off.Alarm.Id, off.Alarm.Version, administrator, ct));

        await Assert.ThrowsAsync<InvalidData>(() => SetClientAsync(new(ClimateAlarmOrderPolicy.Yes)));
        await Assert.ThrowsAsync<InvalidData>(() => SetClientAsync(new(ClimateAlarmOrderPolicy.Yes, external.Id)));
        await SetClientAsync(new(ClimateAlarmOrderPolicy.Yes, owner.Id));
        await SetCompanyAsync(false);
        await monitoring.SaveRuleAsync(ruleId, rule with { Version = 1, AutomaticOrder = false, Assignee = null }, ct);
        var editor = await SignIn(db, "tecnico", business.Id, matrix.Id);
        var ordinaryClientEditor = new CompanyService(db, editor, new(db, editor));
        var before = await ordinaryClientEditor.ClientAsync(client, ct);
        await ordinaryClientEditor.EditClientAsync(client, clientInput with { ClimateProfile = new(SecurityClientTypes.Individual, null, "Observação revisada") },
            before.Version, before.CompanyVersion, ct);
        var updated = await ordinaryClientEditor.ClientAsync(client, ct);
        Assert.Equal(ClimateAlarmOrderPolicy.Yes, updated.ClimateProfile?.AlarmOrder?.Mode);
        Assert.Equal(owner.Id, updated.ClimateProfile?.AlarmOrder?.Assignee);
        await Assert.ThrowsAsync<AccessDenied>(() => ordinaryClientEditor.EditClientAsync(client,
            clientInput with { ClimateProfile = new(SecurityClientTypes.Individual, null, AlarmOrder: new(ClimateAlarmOrderPolicy.No)) },
            updated.Version, updated.CompanyVersion, ct));
        var forced = await TriggerAsync(Monitor(editor));
        Assert.Equal("Abertura automática definida na ficha do cliente.", forced.Alarm.AutomaticOrderDecision);
        Assert.Equal(owner.Id, await AssignedAsync(forced));

        ownMembership.Active = false;
        await db.SaveChangesAsync(ct);
        var unavailable = await TriggerAsync(monitoring);
        Assert.Null(unavailable.Alarm.OrderId);
        Assert.Contains("responsável habilitado", unavailable.Alarm.OrderIssue);
        await SetClientAsync(new(ClimateAlarmOrderPolicy.Inherit));
        Assert.Null((await company.ClientAsync(client, ct)).ClimateProfile?.AlarmOrder);
        var inherited = await TriggerAsync(monitoring);
        Assert.Null(inherited.Alarm.OrderId);
        Assert.Equal("A regra do sensor registra somente o alarme.", inherited.Alarm.AutomaticOrderDecision);
        await tx.RollbackAsync(ct);

        async Task SetClientAsync(ClimateClientAlarmOrderInput policy)
        {
            var current = await company.ClientAsync(client, ct);
            await company.EditClientAsync(client, clientInput with { ClimateProfile = new(SecurityClientTypes.Individual, null, AlarmOrder: policy) },
                current.Version, current.CompanyVersion, ct);
        }
        async Task SetCompanyAsync(bool enabled)
        {
            var settings = (await identity.ReadAsync(ct)).Service;
            await identity.SaveServiceAsync(settings with { UseSensorAutomaticOrders = enabled }, ct);
        }
        async Task<ClimateAlarmRow> TriggerAsync(ClimateMonitoring recorder)
        {
            await recorder.RecordLocalAsync(sensor, new(Guid.NewGuid(), 5, time = time.AddMinutes(1)), ct);
            await recorder.RecordLocalAsync(sensor, new(Guid.NewGuid(), 11, time = time.AddMinutes(1)), ct);
            return Assert.Single((await monitoring.ListAlarmsAsync(sensor, null, null, "aberto", 1, ct)).Rows);
        }
        async Task<Guid?> AssignedAsync(ClimateAlarmRow result) =>
            await db.Orders.IgnoreQueryFilters().Where(order => order.Id == result.Alarm.OrderId).Select(order => order.AssignedId).SingleAsync(ct);
        ClimateMonitoring Monitor(Access actor)
        {
            var log = new AccessService(db, actor);
            return new(db, actor, log, new(db, actor, log, product), product);
        }
        static Membership Link(Branch branch, Guid actor, string role, string[] permissions) =>
            new() { CompanyId = branch.CompanyId, BranchId = branch.Id, AccountId = actor, Role = role, Permissions = permissions };
    }
}
