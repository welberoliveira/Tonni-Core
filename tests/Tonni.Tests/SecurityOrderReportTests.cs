using System.Data;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task SecurityOrderReportUsesOrderDatesAndKeepsEquipmentAndScope()
    {
        var product = Products.Find("seguranca")!;
        await using var db = Open(product.Slug);
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var technician = await SignIn(db, "tecnico");
        var admin = await SignIn(db, "admin", technician.CompanyId, technician.BranchId);
        var audit = new AccessService(db, admin);
        var work = new WorkService(db, admin, audit, product);
        var operations = new SecurityOperations(db, admin, audit, work, product);
        var reports = new SecurityOrderReports(db, admin, audit, new(db, admin, audit, product, operations), product);
        var customers = new CompanyService(db, admin, audit);
        var suffix = Guid.NewGuid().ToString("N");
        var client = await customers.AddClientAsync(new("Cliente fictício de OS " + suffix, null, "Rua de teste", "", ""), ct);
        var secondClient = await customers.AddClientAsync(new("Cliente alternativo " + suffix, null, "Rua de teste", "", ""), ct);
        var site = await operations.SaveSiteAsync(null, new(client, "Portaria", "Rua de teste", null, null, null), ct);
        var system = await operations.SaveSystemAsync(null, new(site, "CFTV", "CFTV", 4, null, "IP", null, null), ct);
        var assets = new SecurityAssets(db, admin, audit, operations);
        var asset = await assets.SaveAsync(null, new(site, system, "Câmera fictícia", null, 1, "IP", null, null, null, null), ct);
        var now = DateTimeOffset.UtcNow;
        var today = SecurityScheduling.LocalDate(now);
        var input = new NewWork("Ordem fictícia com equipamento", client, technician.User.Id, today.AddDays(3),
            SecurityKind: "Garantia", SecurityAssetId: asset);
        await Assert.ThrowsAsync<Tonni.Application.InvalidData>(() => work.CreateAsync(input with { ClientUnit = secondClient }, ct));
        await Assert.ThrowsAsync<Tonni.Application.InvalidData>(() => work.CreateAsync(input with { SecurityKind = "desconhecido" }, ct));
        var manual = await work.CreateAsync(input, ct);
        await work.EditAsync(manual, new(input.Title, client, technician.User.Id, input.Due, 1, "Preditiva", asset, true), ct);
        var legacy = await work.CreateAsync(new("Ordem fictícia avulsa", secondClient, admin.User.Id, input.Due), ct);

        var checklists = new SecurityChecklists(db, admin, audit, operations);
        var schedule = new SecurityScheduling(db, admin, audit, work, operations, checklists, new(db, admin, audit, operations));
        var visit = await schedule.SaveVisitAsync(null, new(site, system, null, technician.User.Id, "Preventiva", today.AddDays(1),
            new TimeOnly(9, 0), 30, "Revisão", AssetId: asset), ct);
        var visitOrder = await schedule.OpenOrderAsync(visit, 1, ct);
        var visitWork = await db.Orders.SingleAsync(row => row.Id == visitOrder, ct);
        var saved = await db.Orders.SingleAsync(row => row.Id == manual, ct);
        var archived = await db.Orders.SingleAsync(row => row.Id == legacy, ct);
        var midnight = new DateTimeOffset(today.ToDateTime(TimeOnly.MinValue), TimeSpan.FromHours(-3));
        saved.Created = midnight.AddMinutes(-4);
        saved.Step = 1;
        visitWork.Closed = now;
        archived.Archived = true;
        db.WorkEvents.AddRange(Checklist(midnight.AddMinutes(-2), true), Checklist(midnight.AddMinutes(2), false));
        await db.SaveChangesAsync(ct);

        var filter = new SecurityOrderFilter(admin.BranchId, today, today, "execucao", "execucao", "Preditiva", technician.User.Id);
        var result = await reports.ReadAsync(filter, false, ct);
        var row = Assert.Single(result.Rows);
        Assert.Equal((manual, asset, midnight.AddMinutes(2)), (row.Id, row.AssetId, row.Started));
        Assert.Equal(1, result.StatusCounts["execucao"]);
        Assert.Equal(4, result.Breakdown.Count);
        Assert.All(result.Breakdown, part => Assert.Equal(1, Assert.Single(part.Groups).Total));
        Assert.Empty((await reports.ReadAsync(filter with { DateBasis = "abertura" }, false, ct)).Rows);

        var period = filter with { From = today.AddDays(-1), DateBasis = "abertura", Status = null, Kind = null, Technician = null };
        var all = await reports.ReadAsync(period, true, ct);
        Assert.Equal(("Preventiva", asset, "concluida"), Classify(Assert.Single(all.Rows, order => order.Id == visitOrder)));
        Assert.Equal((SecurityOrderReports.Unclassified, null, "arquivada"), Classify(Assert.Single(all.Rows, order => order.Id == legacy)));
        await assets.SetActiveAsync(asset, false, 1, ct);
        Assert.Equal(asset, Assert.Single((await reports.ReadAsync(filter, false, ct)).Rows).AssetId);

        var membership = await db.Memberships.SingleAsync(row => row.BranchId == admin.BranchId && row.AccountId == technician.User.Id, ct);
        membership.Permissions = [.. membership.Permissions, Permission.Reports];
        await db.SaveChangesAsync(ct);
        technician = await SignIn(db, "tecnico", admin.CompanyId, admin.BranchId);
        var techAudit = new AccessService(db, technician);
        var techOperations = new SecurityOperations(db, technician, techAudit, new(db, technician, techAudit, product), product);
        var own = new SecurityOrderReports(db, technician, techAudit, new(db, technician, techAudit, product, techOperations), product);
        var assigned = await own.ReadAsync(period, false, ct);
        Assert.Contains(assigned.Rows, order => order.Id == manual);
        Assert.DoesNotContain(assigned.Rows, order => order.Id == legacy);
        Assert.All(assigned.Rows, order => Assert.Equal(technician.User.Id, order.TechnicianId));
        var otherBranch = await db.Memberships.IgnoreQueryFilters().Where(row => row.AccountId == admin.User.Id && row.BranchId != admin.BranchId)
            .Select(row => row.BranchId).FirstAsync(ct);
        await Assert.ThrowsAsync<AccessDenied>(() => own.ReadAsync(period with { Branch = otherBranch }, true, ct));
        await tx.RollbackAsync(ct);

        WorkEvent Checklist(DateTimeOffset created, bool held) => new()
        {
            CompanyId = admin.CompanyId, BranchId = admin.BranchId, OrderId = manual, ActorId = technician.User.Id,
            OperationId = Guid.NewGuid(), Stage = "checklists", Created = created, Held = held
        };
        static (string Kind, Guid? Asset, string Status) Classify(SecurityOrderReportRow order) => (order.Kind, order.AssetId, order.Status);
    }

    [Fact]
    public async Task SecurityVisitTimingPreservesTheOrderRevisionThroughOfflineSyncAndReports()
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
        var agenda = new SecurityScheduling(db, admin, audit, work, operations, checklists, new(db, admin, audit, operations));
        var company = new CompanyService(db, admin, audit);
        var stamp = Guid.NewGuid().ToString("N")[..8];
        var client = await company.AddClientAsync(new("Cliente fictício dos tempos " + stamp, null, "Rua fictícia", "", ""), ct);
        var location = await operations.SaveSiteAsync(null, new(client, "Portaria fictícia", "Rua fictícia", null, null, null), ct);
        var system = await operations.SaveSystemAsync(null, new(location, "CFTV", "CFTV", 4, null, "IP", null, null), ct);
        var today = SecurityScheduling.LocalDate(DateTimeOffset.UtcNow);
        var original = await work.ReadSecurityVisitTimingAsync(ct);
        Assert.Equal(SecurityVisitTiming.Disabled, original.Execution);
        Assert.Equal(SecurityVisitTiming.Disabled, original.Travel);
        var legacy = await work.CreateAsync(new("Ordem anterior à revisão " + stamp, client, technician.User.Id, today.AddDays(4)), ct);
        await Assert.ThrowsAsync<InvalidData>(() => work.SaveSecurityVisitTimingAsync(original with { Travel = "inválido" }, ct));
        await work.SaveSecurityVisitTimingAsync(original with { Execution = SecurityVisitTiming.Required, Travel = SecurityVisitTiming.Optional }, ct);
        var published = await work.ReadSecurityVisitTimingAsync(ct);
        Assert.Equal(original.Version + 1, published.Version);
        await work.SaveSecurityVisitTimingAsync(published, ct);
        Assert.Equal(published, await work.ReadSecurityVisitTimingAsync(ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => work.SaveSecurityVisitTimingAsync(original, ct));
        var visit = await agenda.SaveVisitAsync(null, new(location, system, null, technician.User.Id, "Preventiva", today.AddDays(3),
            new TimeOnly(9, 30), 45, "Visita fictícia"), ct);
        var order = await agenda.OpenOrderAsync(visit, 1, ct);
        var unassigned = await work.CreateAsync(new("Ordem de outro responsável " + stamp, client, admin.User.Id, today.AddDays(4)), ct);
        await work.SaveSecurityVisitTimingAsync(published with { Execution = SecurityVisitTiming.Disabled, Travel = SecurityVisitTiming.Disabled }, ct);
        var later = await work.CreateAsync(new("Ordem após desativação " + stamp, client, technician.User.Id, today.AddDays(4)), ct);

        await SignIn(db, "tecnico", admin.CompanyId, admin.BranchId);
        var field = new WorkService(db, technician, new(db, technician), product);
        await Assert.ThrowsAsync<AccessDenied>(() => field.ReadSecurityVisitTimingAsync(ct));
        foreach (var previous in new[] { legacy, later })
        {
            var oldStage = (await field.GetAsync(previous, false, ct)).StageDefinitions![SecurityVisitTiming.Stage];
            Assert.DoesNotContain(oldStage.Fields, item => item.Key == SecurityVisitTiming.ExecutionKey || item.Key == SecurityVisitTiming.TravelKey);
        }
        await Assert.ThrowsAsync<MissingRecord>(() => field.GetAsync(unassigned, false, ct));

        WorkView current;
        while ((current = await field.GetAsync(order, false, ct)).Next?.Key != SecurityVisitTiming.Stage)
        {
            var stage = Assert.IsType<Stage>(current.Next);
            await field.AdvanceAsync(order, new(Guid.NewGuid(), current.Order.Version, stage.Key, Values(product.Slug, stage)), false, ct);
        }
        Assert.Equal(published.Version, current.Order.WorkflowVersion);
        var timing = current.Next!;
        Assert.True(Assert.Single(timing.Fields, item => item.Key == SecurityVisitTiming.ExecutionKey).Required);
        Assert.False(Assert.Single(timing.Fields, item => item.Key == SecurityVisitTiming.TravelKey).Required);
        var queued = Assert.Single(await field.FieldQueueAsync(ct), row => row.Order.Id == order);
        Assert.Equal(timing.Fields, queued.Next!.Fields);
        var progress = await field.AdvanceAsync(order, new(Guid.NewGuid(), current.Order.Version, timing.Key, [],
            FieldReport: new(FieldReportInput.InProgress, "Em campo")), true, ct);
        Assert.True(progress.Held);
        var values = Values(product.Slug, timing);
        values.Remove(SecurityVisitTiming.ExecutionKey);
        values[SecurityVisitTiming.TravelKey] = "0";
        var input = new WorkAction(Guid.NewGuid(), progress.Version, timing.Key, values, FieldReport: new(FieldReportInput.Completed, null));
        await Assert.ThrowsAsync<InvalidData>(() => field.AdvanceAsync(order, input, true, ct));
        values[SecurityVisitTiming.ExecutionKey] = "1441";
        await Assert.ThrowsAsync<InvalidData>(() => field.AdvanceAsync(order, input, true, ct));
        values[SecurityVisitTiming.ExecutionKey] = "0056";
        var completed = await field.AdvanceAsync(order, input, true, ct);
        Assert.True((await field.AdvanceAsync(order, input, true, ct)).Repeated);
        values[SecurityVisitTiming.ExecutionKey] = "57";
        await Assert.ThrowsAsync<ConcurrentEdit>(() => field.AdvanceAsync(order, input, true, ct));
        var measured = Assert.Single((await field.GetAsync(order, false, ct)).History, row => row.Stage == timing.Key && !row.Held);
        Assert.Equal("56", WorkService.Parse(measured.Values)[SecurityVisitTiming.ExecutionKey]);
        var final = (await field.GetAsync(order, false, ct)).Next!;
        await field.AdvanceAsync(order, new(Guid.NewGuid(), completed.Version, final.Key, Values(product.Slug, final)), false, ct);

        await SignIn(db, "admin", admin.CompanyId, admin.BranchId);
        var documents = new StageDocuments(db, work, new(db, admin, audit, product), admin, audit, product);
        var document = Assert.Single((await documents.ReadAsync(order, SecurityReportDeliveries.Kind, ct)).Options);
        var pdf = await documents.PreviewAsync(order, new(SecurityReportDeliveries.Kind, document.Source!.Value), ct);
        Assert.Contains("56", System.Text.Encoding.Latin1.GetString(pdf));
        var reports = new SecurityOrderReports(db, admin, audit, new(db, admin, audit, product, operations), product);
        var result = await reports.ReadAsync(new(admin.BranchId, today, today, "abertura", null, "Preventiva", technician.User.Id), true, ct);
        var reported = Assert.Single(result.Rows, row => row.Id == order);
        Assert.Equal((45, 56, 0), (reported.PlannedMinutes!.Value, reported.ExecutionMinutes!.Value, reported.TravelMinutes!.Value));
        Assert.True(result.Timing.MeasuredExecution >= 1 && result.Timing.MeasuredTravel >= 1);
        Assert.True(result.Timing.ExecutionMinutes >= 56);
        await transaction.RollbackAsync(ct);
    }
}
