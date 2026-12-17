using System.Data;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task SecurityOrderExecutionRecordsAnExplicitStartWithoutCompletingTheWorkflow()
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
        var scheduling = new SecurityScheduling(db, admin, audit, work, operations, new(db, admin, audit, operations),
            new(db, admin, audit, operations));
        var reports = new SecurityOrderReports(db, admin, audit, new(db, admin, audit, product, operations), product);
        var marker = "Cliente início fictício " + Guid.NewGuid().ToString("N")[..8];
        var client = await new CompanyService(db, admin, audit).AddClientAsync(new(marker, null, "Rua fictícia", "", ""), ct);
        var site = await operations.SaveSiteAsync(null, new(client, "Portaria fictícia", "Rua fictícia", null, null, null), ct);
        var day = SecurityScheduling.LocalDate(DateTimeOffset.UtcNow);
        var appointmentDay = day.AddDays(10);
        var plan = new SecurityOrderPlanningInput(day.ToDateTime(new(9, 0)), 45, null,
            new(appointmentDay.ToDateTime(new(19, 20)), site));
        var input = new NewWork("Ordem em execução", client, technician.User.Id, appointmentDay, SecurityKind: "Corretiva",
            SecurityPlanning: plan, SecurityInitialStatus: SecurityOrderExecution.InProgress);
        await Assert.ThrowsAsync<InvalidData>(() => work.CreateAsync(input with { SecurityKind = null }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => work.CreateAsync(input with { SecurityInitialStatus = "concluida" }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => work.CreateAsync(input with { Assigned = null, SecurityPlanning = null }, ct));
        Assert.Empty((await work.SecurityOrderDirectoryAsync(new(marker), 0, 25, ct)).Rows);

        var startedAtOpening = await work.CreateAsync(input, ct);
        var opened = await work.GetAsync(startedAtOpening, false, ct);
        Assert.Equal(opened.Order.Created, opened.Order.SecurityExecutionStartedAt);
        Assert.Equal(SecurityOrderExecution.InProgress, SecurityOrderExecution.StatusOf(opened.Order));
        Assert.Equal(0, opened.Order.Step);
        Assert.Equal("unidades", opened.Next?.Key);
        Assert.Empty(opened.History);
        Assert.Equal("Em atendimento", (await scheduling.VisitAsync(opened.VisitId!.Value, ct)).Status);
        await Assert.ThrowsAsync<InvalidData>(() => work.SetArchivedAsync(startedAtOpening, true, opened.Order.Version, ct));

        var pendingPlan = plan with { Appointment = plan.Appointment! with { Starts = appointmentDay.ToDateTime(new(21, 20)) } };
        var pendingInput = input with { Title = "Ordem pendente", SecurityPlanning = pendingPlan, SecurityInitialStatus = SecurityOrderExecution.Pending };
        var pending = await work.CreateAsync(pendingInput, ct);
        var pendingView = await work.GetAsync(pending, false, ct);
        Assert.Null(pendingView.Order.SecurityExecutionStartedAt);
        Assert.Equal("Agendada", (await scheduling.VisitAsync(pendingView.VisitId!.Value, ct)).Status);
        var other = await work.CreateAsync(pendingInput with { Title = "Ordem de outro técnico", Assigned = admin.User.Id, SecurityPlanning = null }, ct);
        var unassigned = await work.CreateAsync(pendingInput with { Title = "Ordem sem atribuição", Assigned = null, SecurityPlanning = null }, ct);
        await Assert.ThrowsAsync<InvalidData>(() => work.StartSecurityOrderAsync(unassigned, 1, ct));
        var archived = await work.CreateAsync(pendingInput with { Title = "Ordem arquivada", SecurityPlanning = null }, ct);
        await work.SetArchivedAsync(archived, true, 1, ct);
        await Assert.ThrowsAsync<InvalidData>(() => work.StartSecurityOrderAsync(archived, 2, ct));

        technician = await SignIn(db, "tecnico", admin.CompanyId, admin.BranchId);
        var field = new WorkService(db, technician, new AccessService(db, technician), product);
        await Assert.ThrowsAsync<MissingRecord>(() => field.StartSecurityOrderAsync(other, 1, ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => field.StartSecurityOrderAsync(pending, pendingView.Order.Version - 1, ct));
        await field.StartSecurityOrderAsync(pending, pendingView.Order.Version, ct);
        await field.StartSecurityOrderAsync(pending, pendingView.Order.Version, ct);
        var current = await field.GetAsync(pending, false, ct);
        var firstStart = Assert.IsType<DateTimeOffset>(current.Order.SecurityExecutionStartedAt);
        Assert.Equal(pendingView.Order.Version + 1, current.Order.Version);
        Assert.Equal(pendingView.Order.Step, current.Order.Step);
        Assert.Equal(pendingView.Next?.Key, current.Next?.Key);
        Assert.Empty(current.History);
        var stage = current.Next!;
        await field.AdvanceAsync(pending, new(Guid.NewGuid(), current.Order.Version, stage.Key, Values(product.Slug, stage)), false, ct);
        var advanced = await field.GetAsync(pending, false, ct);
        Assert.Equal(firstStart, advanced.Order.SecurityExecutionStartedAt);
        Assert.Single(advanced.History);

        await SignIn(db, "admin", technician.CompanyId, technician.BranchId);
        var auditRecords = await db.Audit.AsNoTracking()
            .Where(row => (row.EntityId == pending || row.EntityId == startedAtOpening) && row.Action == "seguranca.ordem_iniciar_execucao")
            .ToListAsync(ct);
        Assert.Equal(2, auditRecords.Count);
        Assert.Equal(technician.User.Id, Assert.Single(auditRecords, row => row.EntityId == pending).ActorId);
        Assert.Equal(admin.User.Id, Assert.Single(auditRecords, row => row.EntityId == startedAtOpening).ActorId);
        Assert.Equal("Em atendimento", (await scheduling.VisitAsync(pendingView.VisitId.Value, ct)).Status);
        var directory = await work.SecurityOrderDirectoryAsync(new(marker, "execucao"), 0, 25, ct);
        Assert.Equal(2, directory.Rows.Count);
        Assert.Equal(firstStart, Assert.Single(directory.Rows, row => row.Id == pending).ExecutionStartedAt);
        var report = await reports.ReadAsync(new(admin.BranchId, day, day, "abertura", "execucao", null, null), false, ct);
        var reported = Assert.Single(report.Rows, row => row.Id == pending);
        Assert.Equal(firstStart, reported.ExecutionStartedAt);
        Assert.Null(reported.Started);
        var checklistReport = await reports.ReadAsync(new(admin.BranchId, day, day, "execucao", null, null, null), false, ct);
        Assert.DoesNotContain(checklistReport.Rows, row => row.Id == pending || row.Id == startedAtOpening);

        var legacy = await work.CreateAsync(input with { Title = "Ordem anterior ao campo", SecurityInitialStatus = null, SecurityKind = null,
            SecurityPlanning = null }, ct);
        var legacyView = await work.GetAsync(legacy, false, ct);
        Assert.Null(legacyView.Order.SecurityExecutionStartedAt);
        Assert.Equal(SecurityOrderExecution.Pending, SecurityOrderExecution.StatusOf(legacyView.Order));
        await transaction.RollbackAsync(ct);
    }
}
