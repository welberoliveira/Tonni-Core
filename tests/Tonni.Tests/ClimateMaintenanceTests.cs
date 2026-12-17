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
    public async Task ClimateMaintenanceFollowsAgendaVisitEvidenceAndApprovalAcrossRoles()
    {
        var product = Products.Find("climatizacao")!;
        await using var db = Open(product.Slug);
        var ct = CancellationToken.None;
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        var tech = await SignIn(db, "tecnico");
        var admin = await SignIn(db, "admin", tech.CompanyId, tech.BranchId);
        var audit = new AccessService(db, admin);
        var work = new WorkService(db, admin, audit, product);
        var assets = new ClimateAssets(db, admin, audit, product);
        var aftercare = new ClimateAftercare(db, admin, audit, product);
        var verification = new FileVerification(null, 0, requireScanner: false);
        var visits = new ClimateVisitRegistration(db, admin, audit, product, work, verification);
        var plans = new ClimatePlans(db, admin, audit, work, product);
        var agenda = new ClimateAgenda(db, admin, audit, work, plans);
        var approval = new ApprovalPolicies(work, admin, product);
        var stamp = Guid.NewGuid().ToString("N")[..8];
        var client = await new CompanyService(db, admin, audit).AddClientAsync(new("Cliente fictício " + stamp, null, "Rua fictícia", "", ""), ct);
        var place = await assets.SaveAsync("locais", null, new() { ParentId = client, Name = "Local " + stamp, Address = "Rua fictícia, 1" }, ct);
        var room = await assets.SaveAsync("ambientes", null, new() { ParentId = place, Name = "Sala", Kind = "Escritório" }, ct);
        var model = await assets.SaveAsync("modelos-equipamentos", null, new() { Name = "Modelo " + stamp, Manufacturer = "Fabricante fictício",
            Kind = "Split", Capacity = 12000 }, ct);
        var equipment = await assets.SaveAsync("equipamentos", null, new() { ParentId = room, ModelId = model, Code = "QA" + stamp,
            Serial = "Série " + stamp }, ct);
        var today = ClimateAgenda.LocalDay(DateTimeOffset.UtcNow);
        var day = today.AddDays(-6);
        await approval.SaveAsync(null, new("Revisão fictícia " + stamp, "ordens", ApprovalPolicies.BranchAdministrator,
            ApprovalPolicies.Always, null, null, null, (await approval.ReadAsync(ct)).Version), ct);

        var input = new RecordedVisitInput(Guid.NewGuid(), client, equipment, day, new(10, 15), "Corretiva", tech.User.Id, null,
            "Serviço fictício", null, null, null, "21");
        var content = "%PDF-1.4\n%%EOF"u8.ToArray();
        var sheet = new RecordedVisitFile("folha-de-teste.pdf", content, Sheet: true);
        await Assert.ThrowsAsync<InvalidData>(() => visits.SaveAsync(null, input, [sheet with { Sheet = false }], ct));
        var order = await visits.SaveAsync(null, input, [sheet], ct);
        Assert.Equal(order, await visits.SaveAsync(null, input, [sheet], ct));
        var recorded = await visits.DetailAsync(order, ct);
        var file = Assert.Single(recorded.Files);
        Assert.True(file.Sheet);
        var stored = await visits.FileAsync(order, file.Id, ct);
        Assert.Equal("application/pdf", stored.MediaType);
        Assert.Equal(content, stored.Content);
        await Assert.ThrowsAsync<InvalidData>(() => visits.SaveAsync(order, input with { Version = 1 }, [sheet], ct));

        var options = await aftercare.MaintenanceOptionsAsync(ct);
        Assert.Contains(options.Clients, row => row.Id == client);
        Assert.Contains(options.Places, row => row.Id == place);
        Assert.Contains(options.Equipment, row => row.Id == equipment);
        var selection = new ClimateMaintenanceFilter(Search: "QA" + stamp, Client: client, Place: place, Equipment: equipment,
            Origin: ClimateAftercare.SheetSource, Status: ClimateAftercare.Repairs, Start: day, End: day, Size: 10);
        var selected = await aftercare.MaintenanceAsync(selection, ct);
        Assert.Equal(order, Assert.Single(selected.Rows).OrderId);
        Assert.Equal(1, Assert.Single(selected.Counters, item => item.Key == ClimateAftercare.AwaitingReview).Count);
        Assert.Equal(1, Assert.Single(selected.Counters, item => item.Key == ClimateAftercare.Repairs).Count);
        await Assert.ThrowsAsync<InvalidData>(() => aftercare.MaintenanceAsync(selection with { Size = 40 }, ct));

        await SignIn(db, "tecnico", tech.CompanyId, tech.BranchId);
        var techWork = new WorkService(db, tech, new(db, tech), product);
        foreach (var stage in product.Stages.TakeWhile(row => row.Key != "ordens"))
        {
            var instance = await techWork.GetAsync(order, false, ct);
            Assert.Equal(stage.Key, instance.Next?.Key);
            Dictionary<string, string?> values = stage.Key switch
            {
                "contratos" => new() { ["contrato"] = "Visita avulsa", ["frequencia"] = "0" },
                "pmoc" => new() { ["responsavel"] = "Técnico fictício", ["atividade"] = "Revisão e limpeza", ["revisao"] = day.ToString("yyyy-MM-dd") },
                _ => []
            };
            await techWork.AdvanceAsync(order, new(Guid.NewGuid(), instance.Order.Version, stage.Key, values), false, ct);
        }
        await RequestAsync();
        await SignIn(db, "admin", admin.CompanyId, admin.BranchId);
        var pending = await aftercare.MaintenanceAsync(selection with { Status = ClimateAftercare.AwaitingApproval }, ct);
        Assert.Equal(order, Assert.Single(pending.Rows).OrderId);
        await DecideAsync(false, "Folha fictícia precisa de conferência.");
        var returned = await aftercare.MaintenanceAsync(selection with { Status = ClimateAftercare.Refused }, ct);
        Assert.Equal("Folha fictícia precisa de conferência.", Assert.Single(returned.Rows).DecisionNote);
        Assert.False(Assert.Single(returned.Rows).Confirmed);
        await SignIn(db, "tecnico", tech.CompanyId, tech.BranchId);
        await RequestAsync();
        await SignIn(db, "admin", admin.CompanyId, admin.BranchId);
        var outsidePmoc = await work.CreateAsync(new("Ordem sem execução no PMOC " + stamp, client, tech.User.Id, today.AddDays(2)), ct);
        var submitted = await db.WorkApprovals.AsNoTracking().SingleAsync(row => row.OrderId == order && row.Approved == null, ct);
        var otherRequest = new WorkApproval
        {
            CompanyId = submitted.CompanyId, BranchId = submitted.BranchId, OrderId = outsidePmoc, OperationId = Guid.NewGuid(),
            RequesterId = submitted.RequesterId, Requester = submitted.Requester, Requested = submitted.Requested,
            RequestVersion = submitted.RequestVersion, StageIndex = submitted.StageIndex, Stage = submitted.Stage, Title = submitted.Title,
            Rules = submitted.Rules, Values = submitted.Values
        };
        db.WorkApprovals.Add(otherRequest);
        await db.SaveChangesAsync(ct);

        var member = await db.Memberships.SingleAsync(row => row.AccountId == admin.User.Id && row.BranchId == admin.BranchId, ct);
        var original = member.Permissions;
        member.Permissions = [.. original, ClimatePermissions.PmocApprovalDenied];
        await db.SaveChangesAsync(ct);
        var restrictedAdmin = await SignIn(db, "admin", admin.CompanyId, admin.BranchId);
        var restrictedWork = new WorkService(db, restrictedAdmin, new(db, restrictedAdmin), product);
        var blockedApproval = await restrictedWork.GetAsync(order, false, ct);
        var request = Assert.Single(blockedApproval.Approvals!, row => row.Pending);
        Assert.False(request.CanDecide);
        Assert.DoesNotContain(await restrictedWork.ApprovalQueueAsync(0, 100, ct), row => row.Order == order);
        await Assert.ThrowsAsync<AccessDenied>(() =>
            restrictedWork.DecideApprovalAsync(order, request.Id, new(blockedApproval.Order.Version, true, null), ct));

        member.Permissions = [Permission.Operations, Permission.Reports, ClimatePermissions.OrdersCustom, ClimatePermissions.OrdersRead,
            ClimatePermissions.PmocApprovalAllowed, ClimatePermissions.AgendaDenied];
        await db.SaveChangesAsync(ct);
        var reviewer = await SignIn(db, "admin", admin.CompanyId, admin.BranchId);
        var reviewOnly = new WorkService(db, reviewer, new(db, reviewer), product);
        var permittedApproval = await reviewOnly.GetAsync(order, false, ct);
        Assert.True(Assert.Single(permittedApproval.Approvals!, row => row.Pending).CanDecide);
        var queue = await reviewOnly.ApprovalQueueAsync(0, 100, ct);
        Assert.Contains(queue, row => row.Order == order);
        Assert.DoesNotContain(queue, row => row.Order == outsidePmoc);
        var unrelated = await reviewOnly.GetAsync(outsidePmoc, false, ct);
        Assert.False(Assert.Single(unrelated.Approvals!, row => row.Pending).CanDecide);
        await Assert.ThrowsAsync<AccessDenied>(() =>
            reviewOnly.DecideApprovalAsync(outsidePmoc, otherRequest.Id, new(unrelated.Order.Version, true, null), ct));
        await Assert.ThrowsAsync<AccessDenied>(() => reviewOnly.FieldQueueAsync(ct));
        await reviewOnly.DecideApprovalAsync(order, request.Id, new(permittedApproval.Order.Version, true, "Conferência concluída."), ct);
        member.Permissions = original;
        await db.SaveChangesAsync(ct);
        await SignIn(db, "admin", admin.CompanyId, admin.BranchId);
        var confirmed = await aftercare.MaintenanceAsync(selection with { Status = ClimateAftercare.Approved }, ct);
        Assert.True(Assert.Single(confirmed.Rows).Confirmed);
        Assert.Equal(admin.User.Name, Assert.Single(confirmed.Rows).Reviewer);
        var pmoc = new ClimateReport(db, admin, audit, product);
        var report = await pmoc.ReadAsync(ClimateReport.Filter("pmoc", day, day, null, "QA" + stamp, null), null, true, ct);
        Assert.Equal(admin.User.Name, Assert.Single(report.Rows, row => row.OrderId == order).Reviewer);
        Assert.Single(await aftercare.ListAsync(stamp, equipment, day, day, 1, ct));

        var schedule = new ClimateVisitInput(Guid.NewGuid(), null, client, equipment, room, admin.User.Id,
            "Preventiva", day.AddDays(-1), new(15, 20), 30, null);
        var missedVisit = await agenda.SaveAsync(null, schedule, ct);
        var missedOrder = await db.ClimateVisits.Where(row => row.Id == missedVisit).Select(row => row.OrderId).SingleAsync(ct);
        await agenda.CancelAsync(missedVisit, 1, ct);
        var upcoming = await agenda.SaveAsync(null, schedule with { Operation = Guid.NewGuid(), OrderId = missedOrder, Day = today.AddDays(2) }, ct);
        var missed = new ClimateMaintenanceFilter(Client: client, Place: place, Status: ClimateAftercare.NotPerformed);
        Assert.Empty((await aftercare.MaintenanceAsync(missed, ct)).Rows);
        await agenda.CancelAsync(upcoming, 1, ct);
        var cancelled = Assert.Single((await aftercare.MaintenanceAsync(missed, ct)).Rows);
        Assert.Equal(missedOrder, cancelled.OrderId);
        Assert.True(cancelled.ScheduleCancelled);
        Assert.Equal(ClimateAftercare.ScheduleSource, cancelled.Origin);

        await SignIn(db, "tecnico", tech.CompanyId, tech.BranchId);
        var restricted = new ClimateAftercare(db, tech, new(db, tech), product);
        Assert.DoesNotContain((await restricted.MaintenanceAsync(new(Client: client), ct)).Rows, row => row.OrderId == missedOrder);
        var outside = admin.Units.First(row => row.BranchId != admin.BranchId && row.Administrator);
        var other = await SignIn(db, "admin", outside.CompanyId, outside.BranchId);
        var outsideAftercare = new ClimateAftercare(db, other, new(db, other), product);
        Assert.Empty((await outsideAftercare.MaintenanceAsync(selection, ct)).Rows);
        await Assert.ThrowsAsync<MissingRecord>(() => outsideAftercare.DetailAsync(order, ct, maintenance: true));
        await transaction.RollbackAsync(ct);

        async Task RequestAsync()
        {
            var state = await techWork.GetAsync(order, false, ct);
            var result = await techWork.AdvanceAsync(order, new(Guid.NewGuid(), state.Order.Version, "ordens", []), false, ct);
            Assert.True(result.AwaitingApproval);
        }

        async Task DecideAsync(bool approve, string note)
        {
            var state = await work.GetAsync(order, false, ct);
            var request = Assert.Single(state.Approvals!, row => row.Pending);
            Assert.True(request.CanDecide);
            await work.DecideApprovalAsync(order, request.Id, new(state.Order.Version, approve, note), ct);
        }
    }
}
