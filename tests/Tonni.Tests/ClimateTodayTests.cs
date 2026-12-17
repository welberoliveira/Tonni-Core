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
    public async Task ClimateTodayUsesSaoPauloDateAndKeepsTodayOrdersAndOverdueWorkScoped()
    {
        var product = Products.Find("climatizacao")!;
        await using var db = Open(product.Slug);
        var ct = CancellationToken.None;
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        var technician = await SignIn(db, "tecnico");
        var admin = await SignIn(db, "admin", technician.CompanyId, technician.BranchId);
        var fixture = await PrepareJointVisitAsync(db, product, admin, ct);
        var audit = new AccessService(db, admin);
        var work = new WorkService(db, admin, audit, product);
        var plans = new ClimatePlans(db, admin, audit, work, product);
        var agenda = new ClimateAgenda(db, admin, audit, work, plans);
        var verifier = new FileVerification(null, 0, requireScanner: false);
        var jointVisits = new ClimateServiceVisits(db, admin, audit, product, work, plans, agenda,
            new(db, admin, audit, product, work, verifier), verifier);
        var now = new DateTimeOffset(2070, 8, 13, 2, 45, 0, TimeSpan.Zero);
        var clock = new ClimateTodayTestClock(now);
        var day = new DateOnly(2070, 8, 12);
        var joined = await work.CreateAsync(new("Ordem com visita conjunta", fixture.Client, technician.User.Id, day.AddDays(1), fixture.Assets[0]), ct);
        var group = await jointVisits.SaveAsync(null, new(Guid.NewGuid(), fixture.Client, fixture.Place, technician.User.Id,
            day, new(8, 30), 60, [joined], null, null), ct);
        var booked = await work.CreateAsync(new("Ordem com agenda técnica", fixture.Client, technician.User.Id, day.AddDays(1), fixture.Assets[1]), ct);
        var appointment = await agenda.SaveAsync(null, new(Guid.NewGuid(), booked, fixture.Client, fixture.Assets[1], null,
            technician.User.Id, "Preventiva", day, new(10, 30), 45, null), ct);
        var unassigned = await work.CreateAsync(new("Ordem sem técnico", fixture.Client, null, day), ct);
        var future = await work.CreateAsync(new("Ordem com prazo amanhã", fixture.Client, technician.User.Id, day.AddDays(1)), ct);
        var noLongerPending = await work.CreateAsync(new("Ordem pendente de revisão financeira", fixture.Client, technician.User.Id, day.AddDays(-1)), ct);
        db.WorkEvents.Add(new WorkEvent
        {
            CompanyId = admin.CompanyId, BranchId = admin.BranchId, ActorId = technician.User.Id, OrderId = noLongerPending,
            OperationId = Guid.NewGuid(), ResultVersion = 2, Stage = "ordens", Created = now
        });
        await db.SaveChangesAsync(ct);

        var overdueIds = new List<Guid>();
        for (var index = 0; index < ClimateToday.OrderPageSize + 1; index++)
            overdueIds.Add(await work.CreateAsync(new($"Pendência fictícia {index}", fixture.Client, technician.User.Id,
                new DateOnly(2001, 1, 1).AddDays(index)), ct));
        var waiting = db.Orders.AsNoTracking().Single(row => row.Id == overdueIds[0]);
        db.WorkEvents.Add(new WorkEvent
        {
            CompanyId = admin.CompanyId, BranchId = admin.BranchId, ActorId = technician.User.Id, OrderId = waiting.Id,
            OperationId = Guid.NewGuid(), ResultVersion = 2, Stage = "ordens", Held = true, Created = now
        });
        await db.SaveChangesAsync(ct);

        var today = new ClimateToday(db, product, admin, work, plans, new(db, admin, audit, work, product), clock);
        var overview = await today.ReadAsync(1, 1, ct);
        Assert.Equal(day, overview.Day);
        var ordered = overview.Today.Rows.Where(row => row.Id == joined || row.Id == booked || row.Id == unassigned).ToArray();
        Assert.Equal(new[] { joined, booked, unassigned }, ordered.Select(row => row.Id).ToArray());
        Assert.Equal($"/agenda/visitas/{group:D}", ordered[0].AppointmentPath);
        Assert.Equal(new TimeOnly(8, 30), ClimateAgenda.LocalTime(ordered[0].Starts!.Value));
        Assert.Equal($"/agenda/{appointment:D}", ordered[1].AppointmentPath);
        Assert.Null(ordered[2].Starts);
        Assert.DoesNotContain(overview.Today.Rows, row => row.Id == future);
        Assert.Equal(new DateOnly(2001, 1, 1), Assert.Single(overview.Pending.Rows, row => row.Id == waiting.Id).Day);
        var historicClock = new ClimateTodayTestClock(new DateTimeOffset(2001, 1, 1, 15, 0, 0, TimeSpan.Zero));
        var historic = new ClimateToday(db, product, admin, work, plans, new(db, admin, audit, work, product), historicClock);
        var historicDay = new DateOnly(2001, 1, 1);
        Assert.Contains((await historic.ReadAsync(1, 1, ct)).Today.Rows, row => row.Id == waiting.Id);
        var report = await new ClimateReport(db, admin, audit, product).ReadAsync(
            ClimateReport.Filter("carteira", historicDay, historicDay, null, null, null), null, true, ct);
        Assert.Equal(historicDay, Assert.Single(report.Rows, row => row.OrderId == waiting.Id).Due);
        Assert.DoesNotContain(overview.Pending.Rows, row => row.Id == noLongerPending || row.Id == future);
        Assert.True(overview.Pending.Total >= overdueIds.Count);
        var second = await today.ReadAsync(1, 2, ct);
        Assert.Contains(second.Pending.Rows, row => row.Id == overdueIds[^1]);
        Assert.Equal(overview.Today.Rows.Select(row => row.Id), second.Today.Rows.Select(row => row.Id));
        await Assert.ThrowsAsync<InvalidData>(() => today.ReadAsync(1, 0, ct));

        await SignIn(db, "tecnico", technician.CompanyId, technician.BranchId);
        var fieldAudit = new AccessService(db, technician);
        var fieldWork = new WorkService(db, technician, fieldAudit, product);
        var fieldToday = new ClimateToday(db, product, technician, fieldWork, new(db, technician, fieldAudit, fieldWork, product),
            new(db, technician, fieldAudit, fieldWork, product), clock);
        var assigned = await fieldToday.ReadAsync(1, 1, ct);
        Assert.Contains(assigned.Today.Rows, row => row.Id == joined);
        Assert.DoesNotContain(assigned.Today.Rows, row => row.Id == unassigned);

        var otherUnit = admin.Units.First(row => row.BranchId != admin.BranchId && row.Administrator);
        var other = await SignIn(db, "admin", otherUnit.CompanyId, otherUnit.BranchId);
        var otherAudit = new AccessService(db, other);
        var otherWork = new WorkService(db, other, otherAudit, product);
        var otherToday = new ClimateToday(db, product, other, otherWork, new(db, other, otherAudit, otherWork, product),
            new(db, other, otherAudit, otherWork, product), clock);
        var outside = await otherToday.ReadAsync(1, 1, ct);
        Assert.DoesNotContain(outside.Today.Rows, row => row.Id == joined || row.Id == booked || row.Id == unassigned);
        Assert.DoesNotContain(outside.Pending.Rows, row => overdueIds.Contains(row.Id));
        await tx.RollbackAsync(ct);
    }

    [Fact]
    public async Task ClimateTodayAttentionUsesOpenOperationalAlarmsAndAuthorizedOverdueRoutines()
    {
        var product = Products.Find("climatizacao")!;
        await using var db = Open(product.Slug);
        var ct = CancellationToken.None;
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        var technician = await SignIn(db, "tecnico");
        var admin = await SignIn(db, "admin", technician.CompanyId, technician.BranchId);
        var fixture = await PrepareJointVisitAsync(db, product, admin, ct);
        var audit = new AccessService(db, admin);
        var work = new WorkService(db, admin, audit, product);
        var plans = new ClimatePlans(db, admin, audit, work, product);
        var monitoring = new ClimateMonitoring(db, admin, audit, work, product);
        var now = DateTimeOffset.UtcNow;
        var clock = new ClimateTodayTestClock(now);
        var day = ClimateAgenda.LocalDay(now);
        var data = await new ClimateAssets(db, admin, audit, product).SnapshotAsync(fixture.Assets[0], ct);
        var monitor = new ClimateSensorInput { Room = data.RoomId, Equipment = data.EquipmentId,
            Name = "Sonda " + fixture.Unique, Connection = ClimateMonitoring.Manual, Minimum = 2, Maximum = 8 };
        var manual = await monitoring.SaveSensorAsync(null, monitor, ct);
        var simulated = await monitoring.SaveSensorAsync(null, monitor with { Name = "Simulação " + fixture.Unique, Connection = ClimateMonitoring.Test }, ct);
        foreach (var sensor in new[] { manual, simulated })
        {
            await monitoring.SaveRuleAsync(null, new() { Sensor = sensor, Name = "Temperatura " + fixture.Unique,
                Minimum = 2, Maximum = 8, DelayMinutes = 0 }, ct);
            await monitoring.RecordLocalAsync(sensor, new(Guid.NewGuid(), 10, now.AddMinutes(-3)), ct);
        }
        var manualAlarm = Assert.Single((await monitoring.ListAlarmsAsync(manual, null, null, "aberto", 1, ct)).Rows);
        var simulatedAlarm = Assert.Single((await monitoring.ListAlarmsAsync(simulated, null, null, "aberto", 1, ct)).Rows);
        var routine = await plans.SaveRoutineAsync(null, new(Guid.NewGuid(), fixture.Assets[0], null, technician.User.Id,
            "Rotina fictícia " + fixture.Unique, "Limpeza", day.AddDays(-4), 1), ct);
        var otherRoutine = await plans.SaveRoutineAsync(null, new(Guid.NewGuid(), fixture.Assets[1], null, admin.User.Id,
            "Rotina de outro técnico " + fixture.Unique, "Inspeção", day.AddDays(-3), 1), ct);
        var dueToday = await plans.SaveRoutineAsync(null, new(Guid.NewGuid(), fixture.Assets[2], null, technician.User.Id,
            "Rotina vence hoje " + fixture.Unique, "Limpeza", day, 1), ct);
        var today = new ClimateToday(db, product, admin, work, plans, monitoring, clock);
        var before = await today.ReadAsync(1, 1, ct);
        Assert.Contains(before.Alarms, row => row.Id == manualAlarm.Alarm.Id);
        Assert.DoesNotContain(before.Alarms, row => row.Id == simulatedAlarm.Alarm.Id);
        Assert.Contains(before.Routines, row => row.Id == routine);
        Assert.Contains(before.Routines, row => row.Id == otherRoutine);
        Assert.DoesNotContain(before.Routines, row => row.Id == dueToday);
        await monitoring.RecordLocalAsync(manual, new(Guid.NewGuid(), 6, now.AddMinutes(-1)), ct);
        var after = await today.ReadAsync(1, 1, ct);
        Assert.Equal(before.AlarmCount - 1, after.AlarmCount);
        Assert.DoesNotContain(after.Alarms, row => row.Id == manualAlarm.Alarm.Id);

        await SignIn(db, "tecnico", technician.CompanyId, technician.BranchId);
        var fieldAudit = new AccessService(db, technician);
        var fieldWork = new WorkService(db, technician, fieldAudit, product);
        var field = new ClimateToday(db, product, technician, fieldWork, new(db, technician, fieldAudit, fieldWork, product),
            new(db, technician, fieldAudit, fieldWork, product), clock);
        var fieldView = await field.ReadAsync(1, 1, ct);
        Assert.Contains(fieldView.Routines, row => row.Id == routine);
        Assert.DoesNotContain(fieldView.Routines, row => row.Id == otherRoutine);
        await tx.RollbackAsync(ct);
    }

    private sealed class ClimateTodayTestClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
