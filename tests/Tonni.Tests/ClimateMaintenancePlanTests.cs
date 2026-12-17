using System.Data;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task ClimateMaintenancePlanKeepsRevisionsAndFiltersSuggestionsByEquipmentTypeAndBranch()
    {
        var product = Products.Find("climatizacao")!;
        await using var db = Open(product.Slug);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var admin = await SignIn(db, "admin");
        var audit = new AccessService(db, admin);
        var site = await PrepareJointVisitAsync(db, product, admin, ct);
        var assets = new ClimateAssets(db, admin, audit, product);
        var type = await assets.SaveAsync("tipos-equipamentos", null, new() { Name = "Classe de teste " + site.Unique }, ct);
        var alternateType = await assets.SaveAsync("tipos-equipamentos", null, new() { Name = "Classe auxiliar " + site.Unique }, ct);
        var model = await assets.SaveAsync("modelos-equipamentos", null, new() { Name = "Modelo específico " + site.Unique, Manufacturer = "Fictício",
            EquipmentTypeId = type, Capacity = 12000 }, ct);
        var room = await db.ClimateEquipment.Where(row => row.Id == site.Assets[0]).Select(row => row.RoomId).SingleAsync(ct);
        var equipment = await assets.SaveAsync("equipamentos", null, new() { ParentId = room, ModelId = model, Code = "PM" + site.Unique,
            Serial = "Série " + site.Unique }, ct);
        var work = new WorkService(db, admin, audit, product);
        var schedules = new ClimatePlans(db, admin, audit, work, product);
        var plans = new ClimateMaintenancePlans(db, admin, audit, product, schedules);
        var activity = new ClimateMaintenanceItem("Conferir filtro", "Filtro", "Inspeção", null, null,
            ClimateMaintenancePlans.Internal, ClimateMaintenancePlans.Notify, false);
        var draft = new ClimateMaintenanceInput(Guid.NewGuid(), 0, "Plano específico " + site.Unique, "Mensal", "Revisão original", true, [type], [activity]);
        await Assert.ThrowsAsync<InvalidData>(() => plans.SaveAsync(null, draft with { Types = [Guid.NewGuid()] }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => plans.SaveAsync(null, draft with { Items = [activity with { UsageHours = 3, Frequency = "Mensal" }] }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => plans.SaveAsync(null, draft with { Items = [activity with { Performer = "O cliente",
            OnDue = ClimateMaintenancePlans.OpenOrder }] }, ct));
        var broad = await plans.SaveAsync(null, draft with { Operation = Guid.NewGuid(), Name = "Plano vários tipos " + site.Unique, Types = [type, alternateType] }, ct);
        var id = await plans.SaveAsync(null, draft, ct);
        Assert.Equal(id, await plans.SaveAsync(null, draft, ct));
        Assert.Equal(id, (await plans.SuggestedAsync(equipment, ct))!.Id);
        var list = await plans.ListAsync(new(site.Unique, ClimateMaintenancePlans.Active, type, Size: 10, Equipment: equipment), ct);
        Assert.Equal(new[] { id, broad }, list.Rows.Select(row => row.Id));
        Assert.Equal(2, list.Total);
        var original = await plans.GetAsync(id, null, ct);
        Assert.Matches("^PM[0-9]+$", original.Code);
        await plans.SaveAsync(id, draft with { Version = original.Version, Notes = "Segunda revisão", Frequency = "Semanal" }, ct);
        var newer = await plans.GetAsync(id, null, ct);
        Assert.Equal(2, newer.Revision);
        Assert.Equal("Mensal", (await plans.GetAsync(id, 1, ct)).Frequency);
        Assert.Equal(new[] { 2, 1 }, (await plans.HistoryAsync(id, ct)).Select(row => row.Revision));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => plans.SetActiveAsync(id, original.Version, false, ct));
        await plans.SetActiveAsync(id, newer.Version, false, ct);
        Assert.Equal(broad, (await plans.SuggestedAsync(equipment, ct))!.Id);
        Assert.Equal(1, (await plans.ListAsync(new(site.Unique, ClimateMaintenancePlans.Inactive, type), ct)).Total);
        var inactive = await plans.GetAsync(id, null, ct);
        await plans.SetActiveAsync(id, inactive.Version, true, ct);
        Assert.Equal(id, (await plans.SuggestedAsync(equipment, ct))!.Id);
        var alternate = await db.Memberships.AsNoTracking()
            .FirstAsync(row => row.AccountId == admin.User.Id && row.BranchId != admin.BranchId && row.Active, ct);
        var branch = await SignIn(db, "admin", alternate.CompanyId, alternate.BranchId);
        var otherAudit = new AccessService(db, branch);
        var other = new ClimateMaintenancePlans(db, branch, otherAudit, product,
            new(db, branch, otherAudit, new(db, branch, otherAudit, product), product));
        await Assert.ThrowsAsync<MissingRecord>(() => other.GetAsync(id, null, ct));
        await Assert.ThrowsAsync<MissingRecord>(() => other.SuggestedAsync(equipment, ct));
        var tech = await SignIn(db, "tecnico", admin.CompanyId, admin.BranchId);
        var techAudit = new AccessService(db, tech);
        var restricted = new ClimateMaintenancePlans(db, tech, techAudit, product,
            new(db, tech, techAudit, new(db, tech, techAudit, product), product));
        await Assert.ThrowsAsync<AccessDenied>(() => restricted.SaveAsync(null, draft, ct));
        await transaction.RollbackAsync(ct);
    }

    [Fact]
    public async Task ClimateMaintenancePlanTurnsCalendarAndHourItemsIntoOrdersWithTheAppliedChecklist()
    {
        var product = Products.Find("climatizacao")!;
        await using var db = Open(product.Slug);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var admin = await SignIn(db, "admin");
        var audit = new AccessService(db, admin);
        var fixture = await PrepareJointVisitAsync(db, product, admin, ct);
        var work = new WorkService(db, admin, audit, product);
        var schedules = new ClimatePlans(db, admin, audit, work, product);
        var plans = new ClimateMaintenancePlans(db, admin, audit, product, schedules);
        var automation = new ClimateAutomation(db, audit, schedules, product);
        var equipment = fixture.Assets[0];
        var today = ClimatePortal.Today;
        var weekly = new ClimateMaintenanceItem("Verificar condensador", "Condensador", "Inspeção", "Semanal", null,
            ClimateMaintenancePlans.Internal, ClimateMaintenancePlans.Notify, false);
        var meter = weekly with { Description = "Limpar a serpentina", Component = "Serpentina", Frequency = null, UsageHours = 10,
            OnDue = ClimateMaintenancePlans.OpenOrder };
        var always = weekly with { Description = "Confirmar vazamentos", Component = "", Frequency = null, Always = true };
        var definition = new ClimateMaintenanceInput(Guid.NewGuid(), 0, "Plano misto " + fixture.Unique, "Mensal", "Notas do plano",
            true, [], [weekly, meter, always]);
        var plan = await plans.SaveAsync(null, definition, ct);
        var initial = await plans.GetAsync(plan, null, ct);
        var request = new ClimateMaintenanceApplyInput(Guid.NewGuid(), initial.Revision, equipment, admin.User.Id, null, today);
        var todayPanel = new ClimateToday(db, product, admin, work, schedules, new(db, admin, audit, work, product));
        var originalReminderCount = (await todayPanel.ReadAsync(1, 1, ct)).RoutineCount;
        await Assert.ThrowsAsync<InvalidData>(() => plans.ApplyAsync(plan, request, ct));
        var reading = new ClimateMeterInput(Guid.NewGuid(), 100.25m);
        Assert.Equal(reading.Operation, await plans.ReadMeterAsync(equipment, reading, ct));
        Assert.Equal(reading.Operation, await plans.ReadMeterAsync(equipment, reading, ct));
        await Assert.ThrowsAsync<InvalidData>(() => plans.ReadMeterAsync(equipment, new(Guid.NewGuid(), 100m), ct));
        var application = await plans.ApplyAsync(plan, request, ct);
        Assert.Equal(application, await plans.ApplyAsync(plan, request, ct));
        await Assert.ThrowsAsync<InvalidData>(() => plans.ApplyAsync(plan, request with { Operation = Guid.NewGuid() }, ct));
        var applied = Assert.Single(await plans.AssignmentsAsync(plan, equipment, ct));
        Assert.Equal(2, applied.Routines.Count);
        var waiting = Assert.Single(applied.Routines, row => row.AwaitingMeter);
        var calendar = Assert.Single(applied.Routines, row => !row.AwaitingMeter);
        var usage = await schedules.RoutineAsync(waiting.Id, ct);
        Assert.Equal(110.25m, usage.MeterTarget);
        await Assert.ThrowsAsync<InvalidData>(() => schedules.GenerateAsync(waiting.Id, Guid.NewGuid(), usage.Version, ct));

        Assert.Equal(originalReminderCount + 1, (await todayPanel.ReadAsync(1, 1, ct)).RoutineCount);
        var pmoc = new ClimateReport(db, admin, audit, product);
        var window = ClimateReport.Filter("pmoc", today, today.AddDays(15), null, "Q" + fixture.Unique + "0", null);
        var calendarForecast = (await pmoc.ReadAsync(window, null, false, ct)).Rows;
        Assert.Equal(new[] { today, today.AddDays(7), today.AddDays(14) },
            calendarForecast.Where(row => row.Title == calendar.Name).Select(row => row.Due).Order());
        Assert.DoesNotContain(calendarForecast, row => row.Title == waiting.Name);
        var weeklyOperation = Guid.NewGuid();
        var order = await schedules.GenerateAsync(calendar.Id, weeklyOperation, 1, ct);
        Assert.Equal(order, await schedules.GenerateAsync(calendar.Id, weeklyOperation, 1, ct));
        Assert.Equal(today.AddDays(7), (await schedules.RoutineAsync(calendar.Id, ct)).NextDay);
        var prepared = await work.GetAsync(order, false, ct);
        var checklist = Assert.IsType<ClimateProcedureSpec>(prepared.ClimateProcedure);
        var calendarItems = Assert.Single(checklist.Sections).Steps;
        Assert.Contains("Verificar condensador · Condensador", calendarItems);
        Assert.Contains("Confirmar vazamentos", calendarItems);
        Assert.DoesNotContain(calendarItems, item => item.Contains("Serpentina"));

        await plans.ReadMeterAsync(equipment, new(Guid.NewGuid(), 110.24m), ct);
        Assert.True((await schedules.RoutineAsync(waiting.Id, ct)).AwaitingMeter);
        await plans.ReadMeterAsync(equipment, new(Guid.NewGuid(), 110.25m), ct);
        Assert.False((await schedules.RoutineAsync(waiting.Id, ct)).AwaitingMeter);
        var meterForecast = (await pmoc.ReadAsync(window, null, false, ct)).Rows;
        Assert.Equal(today, Assert.Single(meterForecast, row => row.Title == waiting.Name).Due);
        var scheduled = await db.ClimateRoutines.AsNoTracking().Where(row => row.Id == waiting.Id).Select(row => row.AutomationJobId).SingleAsync(ct);
        Assert.NotNull(scheduled);
        var job = await db.Jobs.AsNoTracking().SingleAsync(row => row.Id == scheduled, ct);
        var usageOrder = Assert.IsType<Guid>(await automation.ProcessAsync(job, ct));
        Assert.Equal(usageOrder, await automation.ProcessAsync(job, ct));
        var afterHours = await schedules.RoutineAsync(waiting.Id, ct);
        Assert.True(afterHours.AwaitingMeter);
        Assert.Equal(120.25m, afterHours.MeterTarget);
        var hoursWork = await work.GetAsync(usageOrder, false, ct);
        Assert.Contains("Limpar a serpentina · Serpentina", Assert.Single(hoursWork.ClimateProcedure!.Sections).Steps);
        Assert.Equal(10, hoursWork.ClimateRoutine!.UsageIntervalHours);
        Assert.Equal(3, (await plans.MeterAsync(equipment, ct)).Count);

        await plans.SaveAsync(plan, definition with { Version = initial.Version, Name = "Plano revisado " + fixture.Unique,
            Items = [weekly with { Description = "Nova verificação" }] }, ct);
        var changed = await plans.GetAsync(plan, null, ct);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => plans.ApplyAsync(plan, request with { Operation = Guid.NewGuid(), ReplaceCurrent = true }, ct));
        var newApplication = await plans.ApplyAsync(plan, request with { Operation = Guid.NewGuid(), Revision = changed.Revision, ReplaceCurrent = true }, ct);
        var assignments = await plans.AssignmentsAsync(plan, equipment, ct);
        Assert.Equal(newApplication, Assert.Single(assignments, row => row.Active).Id);
        Assert.All(Assert.Single(assignments, row => !row.Active).Routines, row => Assert.False(row.Active));
        Assert.Contains("Verificar condensador · Condensador", Assert.Single((await work.GetAsync(order, false, ct)).ClimateProcedure!.Sections).Steps);
        await transaction.RollbackAsync(ct);
    }
}
