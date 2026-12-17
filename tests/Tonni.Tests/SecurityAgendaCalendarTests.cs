using System.Data;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task SecurityAgendaCalendarKeepsUnassignedVisitsPrivateUntilAssignment()
    {
        var product = Products.Find("seguranca")!;
        await using var db = Open(product.Slug);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var technician = await SignIn(db, "tecnico");
        var admin = await SignIn(db, "admin", technician.CompanyId, technician.BranchId);
        var audit = new AccessService(db, admin);
        var work = new WorkService(db, admin, audit, product);
        var operations = new SecurityOperations(db, admin, audit, work, product);
        var checklists = new SecurityChecklists(db, admin, audit, operations);
        var scheduling = new SecurityScheduling(db, admin, audit, work, operations, checklists, new(db, admin, audit, operations));
        var technicianAudit = new AccessService(db, technician);
        var technicianWork = new WorkService(db, technician, technicianAudit, product);
        var technicianOperations = new SecurityOperations(db, technician, technicianAudit, technicianWork, product);
        var technicianScheduling = new SecurityScheduling(db, technician, technicianAudit, technicianWork, technicianOperations,
            new(db, technician, technicianAudit, technicianOperations), new(db, technician, technicianAudit, technicianOperations));
        var client = await new CompanyService(db, admin, audit).AddClientAsync(
            new("Cliente fictício da agenda " + Guid.NewGuid().ToString("N")[..8], null, "Rua fictícia", "", ""), ct);
        var site = await operations.SaveSiteAsync(null, new(client, "Portaria", "Rua fictícia", null, null, null), ct);
        var system = await operations.SaveSystemAsync(null, new(site, "CFTV fictício", "CFTV", 4, null, "IP", null, null), ct);
        var day = new DateOnly(2071, 5, 19);
        var nextDay = day.AddDays(1);
        var draft = new VisitInput(site, system, null, null, "Corretiva", day, new(23, 30), 60, null);
        var pending = await scheduling.SaveVisitAsync(null, draft, ct);
        Assert.Null((await scheduling.VisitAsync(pending, ct)).Visit.TechnicianId);

        var assigned = await scheduling.SaveVisitAsync(null,
            draft with { TechnicianId = technician.User.Id, StartTime = new(23, 0) }, ct);
        var visits = await scheduling.CalendarVisitsAsync(day, day, site, null, null, null, ct);
        Assert.Equal(new[] { assigned, pending }, visits.Select(row => row.Visit.Id));
        Assert.Equal(pending, Assert.Single(await scheduling.CalendarVisitsAsync(nextDay, nextDay, site, null, null, null, ct)).Visit.Id);
        Assert.Equal(pending, Assert.Single(await scheduling.VisitsAsync(day, nextDay, site, null, null, "Agendada", 0, 28, ct, true)).Visit.Id);
        Assert.Equal(assigned, Assert.Single(await scheduling.VisitsAsync(day, nextDay, site, technician.User.Id, null, null, 0, 28, ct)).Visit.Id);
        Assert.Empty(await scheduling.CalendarVisitsAsync(day, nextDay, site, null, null, "Cancelada", ct, true));
        await Assert.ThrowsAsync<InvalidData>(() => scheduling.VisitsAsync(day, day, site, technician.User.Id, null, null, 0, 28, ct, true));
        Assert.Equal(assigned, Assert.Single(await technicianScheduling.CalendarVisitsAsync(day, nextDay, site, null, null, null, ct)).Visit.Id);
        await Assert.ThrowsAsync<AccessDenied>(() => technicianScheduling.CalendarVisitsAsync(day, nextDay, site, null, null, null, ct, true));
        await Assert.ThrowsAsync<MissingRecord>(() => technicianScheduling.VisitAsync(pending, ct));
        await Assert.ThrowsAsync<InvalidData>(() => scheduling.OpenOrderAsync(pending, 1, ct));
        Assert.Null((await scheduling.VisitAsync(pending, ct)).Visit.OrderId);

        await Assert.ThrowsAsync<ConcurrentEdit>(() => scheduling.SaveVisitAsync(pending, draft with
        {
            TechnicianId = technician.User.Id, Version = 1
        }, ct));
        await scheduling.SaveVisitAsync(pending, draft with
        {
            TechnicianId = technician.User.Id, Version = 1, Date = nextDay, StartTime = new(0, 0)
        }, ct);
        Assert.Empty(await scheduling.VisitsAsync(day, nextDay, site, null, null, null, 0, 28, ct, true));
        Assert.Equal(pending, (await technicianScheduling.VisitAsync(pending, ct)).Visit.Id);
        var order = await scheduling.OpenOrderAsync(pending, 2, ct);
        Assert.Equal(technician.User.Id, (await db.Orders.AsNoTracking().SingleAsync(row => row.Id == order, ct)).AssignedId);
        Assert.Equal(order, await scheduling.OpenOrderAsync(pending, 2, ct));

        var checklist = await checklists.SaveAsync(null, new("Checklist da agenda", "CFTV", "Câmera ligada?", false, false), ct);
        var plan = await scheduling.SavePlanAsync(null, new("Plano da agenda", site, system, checklist, technician.User.Id,
            1, nextDay, new(9, 0), 30), ct);
        var plannedVisit = await scheduling.GenerateAsync(plan, 1, ct);
        await Assert.ThrowsAsync<InvalidData>(() => scheduling.SaveVisitAsync(plannedVisit, new(site, system, checklist, null,
            "Preventiva", nextDay, new(9, 0), 30, null, Version: 1), ct));
        Assert.Equal(technician.User.Id, (await scheduling.VisitAsync(plannedVisit, ct)).Visit.TechnicianId);
        await transaction.RollbackAsync(ct);
    }
}
