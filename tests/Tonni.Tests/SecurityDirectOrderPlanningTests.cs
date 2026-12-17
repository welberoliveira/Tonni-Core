using System.Data;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task SecurityDirectOrderPlanningSharesTheAgendaAndKeepsTheSelectedChecklist()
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
        var reports = new SecurityOrderReports(db, admin, audit, new(db, admin, audit, product, operations), product);
        var company = new CompanyService(db, admin, audit);
        var marker = Guid.NewGuid().ToString("N")[..8];
        var client = await company.AddClientAsync(new("Cliente fictício avulso " + marker, null, "Rua fictícia", "", ""), ct);
        var other = await company.AddClientAsync(new("Outro cliente fictício " + marker, null, "Rua fictícia", "", ""), ct);
        var site = await operations.SaveSiteAsync(null, new(client, "Portaria", "Rua fictícia", null, null, null), ct);
        var wrongSite = await operations.SaveSiteAsync(null, new(other, "Outra portaria", "Rua fictícia", null, null, null), ct);
        var system = await operations.SaveSystemAsync(null, new(site, "CFTV fictício", "CFTV", 4, null, "IP", null, null), ct);
        var checklist = new SecurityChecklistInput("Checklist fictício " + marker, "CFTV", "Câmera ligada?", false, false);
        var template = await checklists.SaveAsync(null, checklist, ct);
        var today = SecurityScheduling.LocalDate(DateTimeOffset.UtcNow);
        var day = today.AddDays(6);
        var request = today.AddDays(-1).ToDateTime(new TimeOnly(15, 40));
        var appointment = new SecurityOrderAppointmentInput(day.ToDateTime(new TimeOnly(9, 30)), site, system, template);
        var plan = new SecurityOrderPlanningInput(request, 45, "Nota reservada da ordem", appointment);
        var open = new NewWork("Atendimento avulso " + marker, client, technician.User.Id, day,
            SecurityKind: "Preditiva", SecurityPlanning: plan);
        await Assert.ThrowsAsync<InvalidData>(() => work.CreateAsync(open with { Assigned = null }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => work.CreateAsync(open with
        {
            SecurityPlanning = plan with { Appointment = appointment with { SiteId = wrongSite } }
        }, ct));
        var id = await work.CreateAsync(open, ct);
        var detail = await work.GetAsync(id, false, ct);
        var visit = Assert.IsType<SecurityOrderAppointment>(detail.SecurityAppointment);
        Assert.Equal("Nota reservada da ordem", detail.Order.SecurityInternalNotes);
        Assert.Equal(request, SecurityScheduling.LocalDateTime(detail.Order.SecurityRequestedAt!.Value));
        Assert.Equal(1, detail.Checklist!.Revision);
        var booked = Assert.Single(await scheduling.VisitsAsync(day, day, site, technician.User.Id, null, "Agendada", 0, 25, ct), row => row.Visit.Id == visit.Id);
        Assert.Equal(id, booked.Visit.OrderId);
        Assert.True(booked.Visit.DirectOrder);
        Assert.Empty(await db.WorkEvents.AsNoTracking().Where(row => row.OrderId == id).ToArrayAsync(ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => scheduling.SaveVisitAsync(null,
            new(site, system, null, technician.User.Id, "Corretiva", day, new(10, 0), 30, null), ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => work.CreateAsync(open with { Title = "Ordem conflitante " + marker }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => work.SetArchivedAsync(id, true, detail.Order.Version, ct));

        await checklists.SaveAsync(template, checklist with { Questions = "Pergunta da revisão seguinte", Version = 1 }, ct);
        var revised = plan with { Appointment = appointment with { Starts = day.ToDateTime(new TimeOnly(8, 20)) }, EstimatedMinutes = 30 };
        var edit = new EditWork(open.Title, client, technician.User.Id, day, detail.Order.Version, SecurityPlanning: revised);
        await work.EditAsync(id, edit, ct);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => work.EditAsync(id, edit, ct));
        var after = await work.GetAsync(id, false, ct);
        Assert.Equal(visit.Id, after.VisitId);
        Assert.Equal(1, after.Checklist!.Revision);
        Assert.Equal(new TimeOnly(8, 20), SecurityScheduling.LocalTime(after.SecurityAppointment!.Starts));
        var search = new SecurityOrderFilter(admin.BranchId, day, day, "agendamento", null, "Preditiva", technician.User.Id);
        var found = Assert.Single((await reports.ReadAsync(search, true, ct)).Rows, row => row.Id == id);
        Assert.Equal(30, found.PlannedMinutes);
        Assert.Equal(after.SecurityAppointment.Starts, found.Scheduled);
        var requested = search with { DateBasis = "solicitacao", From = today.AddDays(-1), To = today.AddDays(-1) };
        Assert.Contains((await reports.ReadAsync(requested, false, ct)).Rows, row => row.Id == id);

        await work.EditAsync(id, edit with { Version = after.Order.Version, SecurityPlanning = revised with { Appointment = null, CancelAppointment = true } }, ct);
        var cancelled = await work.GetAsync(id, false, ct);
        Assert.NotNull(cancelled.SecurityAppointment!.Cancelled);
        Assert.Null(cancelled.Checklist);
        Assert.DoesNotContain((await reports.ReadAsync(search, false, ct)).Rows, row => row.Id == id);
        Assert.Equal(30, Assert.Single((await reports.ReadAsync(requested, false, ct)).Rows, row => row.Id == id).PlannedMinutes);
        await work.SetArchivedAsync(id, true, cancelled.Order.Version, ct);
        Assert.True((await work.GetAsync(id, false, ct)).Order.Archived);
        await transaction.RollbackAsync(ct);
    }
}
