using System.Data;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task SecurityAssetRegistrationKeepsItsSerialAndInstallationScoped()
    {
        var product = Products.Find("seguranca")!;
        await using var db = Open(product.Slug);
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var admin = await SignIn(db, "admin");
        var audit = new AccessService(db, admin);
        var operations = new SecurityOperations(db, admin, audit, new(db, admin, audit, product), product);
        var assets = new SecurityAssets(db, admin, audit, operations);
        var client = await new CompanyService(db, admin, audit).AddClientAsync(
            new("Cliente fictício de equipamentos " + Guid.NewGuid().ToString("N"), null, "Rua de teste", "", ""), ct);
        var site = await operations.SaveSiteAsync(null, new(client, "Unidade da câmera", "Rua de teste", null, null, null), ct);
        var warranty = SecurityScheduling.LocalDate(DateTimeOffset.UtcNow).AddDays(90);
        var system = await operations.SaveSystemAsync(null, new(site, "CFTV principal", "CFTV", 8, null, "IP", warranty, null), ct);
        Assert.Equal(warranty, (await operations.SystemAsync(system, ct)).System.WarrantyUntil);
        var unrelated = await operations.SaveSystemAsync(null, new(site, "CFTV secundário", "CFTV", 4, null, "IP", null, null), ct);
        var serial = "NVR-" + Guid.NewGuid().ToString("N");
        var input = new SecurityAssetInput(site, system, "Gravador da entrada", serial, 8, "IP", "Rack 1",
            "4 TB", "15 dias", warranty);
        var id = await assets.SaveAsync(null, input, ct);
        var saved = await assets.DetailAsync(id, ct);
        Assert.Equal((ushort?)saved.Asset.SequenceNumber, RecordCode.Parse(saved.Asset.Number, "EQ"));
        Assert.Equal(input.WarrantyUntil, saved.Asset.WarrantyUntil);
        Assert.Equal(id, Assert.Single(await assets.ListAsync(serial, site, system, false, 0, 10, ct)).Asset.Id);
        await Assert.ThrowsAsync<Tonni.Application.InvalidData>(() => operations.SetSystemActiveAsync(system, false, 1, ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => assets.SaveAsync(null, input with { SystemId = unrelated, Serial = serial.ToUpperInvariant() }, ct));
        await Assert.ThrowsAsync<Tonni.Application.InvalidData>(() => assets.SaveAsync(id, input with { SystemId = unrelated, Version = 1 }, ct));
        await assets.SaveAsync(id, input with { Channels = 16, Version = 1 }, ct);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => assets.SaveAsync(id, input with { Version = 1 }, ct));
        await Assert.ThrowsAsync<Tonni.Application.InvalidData>(() => operations.SaveOccurrenceAsync(null,
            new(site, unrelated, "Falha de imagem", "Normal", null, "Ocorrência fictícia", AssetId: id), ct));
        var occurrence = await operations.SaveOccurrenceAsync(null,
            new(site, system, "Falha de imagem", "Normal", null, "Ocorrência fictícia", AssetId: id), ct);
        await Assert.ThrowsAsync<MySql.Data.MySqlClient.MySqlException>(() => db.Database.ExecuteSqlInterpolatedAsync(
            $"UPDATE seguranca_ocorrencia SET system_id = {unrelated.ToString("D")} WHERE id = {occurrence.ToString("D")}", ct));
        await Assert.ThrowsAsync<MySql.Data.MySqlClient.MySqlException>(() => db.Database.ExecuteSqlInterpolatedAsync(
            $"UPDATE seguranca_ocorrencia SET system_id = NULL WHERE id = {occurrence.ToString("D")}", ct));
        Assert.Equal(id, (await operations.OccurrenceAsync(occurrence, ct)).Occurrence.AssetId);
        await assets.SetActiveAsync(id, false, 2, ct);
        Assert.Empty(await assets.ListAsync(serial, site, system, false, 0, 10, ct));
        Assert.Equal(id, Assert.Single(await assets.ListAsync(serial, site, system, true, 0, 10, ct)).Asset.Id);
        await assets.SetActiveAsync(id, true, 3, ct);
        Assert.Equal(16, (await assets.DetailAsync(id, ct)).Asset.Channels);
        var otherMembership = await db.Memberships.IgnoreQueryFilters()
            .FirstAsync(row => row.AccountId == admin.User.Id && row.Active && row.CompanyId != admin.CompanyId, ct);
        var other = await SignIn(db, "admin", otherMembership.CompanyId, otherMembership.BranchId);
        var otherAudit = new AccessService(db, other);
        var otherOperations = new SecurityOperations(db, other, otherAudit, new(db, other, otherAudit, product), product);
        var otherAssets = new SecurityAssets(db, other, otherAudit, otherOperations);
        await Assert.ThrowsAsync<MissingRecord>(() => otherAssets.DetailAsync(id, ct));
        Assert.Empty(await otherAssets.ListAsync(serial, null, null, false, 0, 10, ct));
        await tx.RollbackAsync(ct);
    }

    [Fact]
    public async Task SecurityTimelineCombinesOccurrencesAndVisitsInTheAuthorizedScope()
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
        var assets = new SecurityAssets(db, admin, audit, operations);
        var checklists = new SecurityChecklists(db, admin, audit, operations);
        var scheduling = new SecurityScheduling(db, admin, audit, work, operations, checklists,
            new(db, admin, audit, operations));
        var timeline = new SecurityAnalytics(db, admin, audit, product, operations);
        var today = SecurityScheduling.LocalDate(DateTimeOffset.UtcNow);
        var started = today.AddDays(-1);

        var client = await new CompanyService(db, admin, audit).AddClientAsync(
            new("Cliente fictício para histórico " + Guid.NewGuid().ToString("N"), null, "Rua de teste", "", ""), ct);
        var site = await operations.SaveSiteAsync(null, new(client, "Unidade fictícia de manutenção", "Rua de teste", null, null, null), ct);
        var system = await operations.SaveSystemAsync(null, new(site, "CFTV da entrada", "CFTV", 4, null, "IP", null, null), ct);
        var otherSystem = await operations.SaveSystemAsync(null, new(site, "CFTV do depósito", "CFTV", 4, null, "IP", null, null), ct);
        var input = new SecurityAssetInput(site, system, "Câmera da entrada", "CAM-" + Guid.NewGuid().ToString("N"),
            1, "IP", null, null, null, null);
        var camera = await assets.SaveAsync(null, input, ct);
        var second = await assets.SaveAsync(null, input with { Name = "Câmera do pátio", Serial = null }, ct);
        var occurrence = await operations.SaveOccurrenceAsync(null,
            new(site, system, "Falha de imagem", "Normal", null, "Imagem indisponível", AssetId: camera), ct);
        var session = new VisitInput(site, system, null, technician.User.Id, "Preventiva", started, new TimeOnly(8, 0), 30, "Limpeza", AssetId: camera);
        var checklist = await checklists.SaveAsync(null, new("Limpeza e teste de imagem", "CFTV", "As câmeras passaram no teste?", false, false), ct);
        var plan = await scheduling.SavePlanAsync(null, new("Revisão da entrada", site, system, checklist, technician.User.Id, 1,
            session.Date, session.StartTime, session.Duration, AssetId: camera), ct);
        var completed = await scheduling.GenerateAsync(plan, 1, ct);
        var plannedVisit = await scheduling.VisitAsync(completed, ct);
        Assert.Equal(plan, plannedVisit.Visit.PlanId);
        Assert.Equal(checklist, plannedVisit.ChecklistId);
        Assert.Equal(camera, plannedVisit.Visit.AssetId);
        var order = await scheduling.OpenOrderAsync(completed, 1, ct);
        var equipmentStage = Assert.Single((await work.GetAsync(order, false, ct)).History, eventRow => eventRow.Stage == "equipamentos");
        using (var values = System.Text.Json.JsonDocument.Parse(equipmentStage.Values))
            Assert.Contains(input.Serial!, values.RootElement.GetProperty("equipamento").GetString());
        var orderRow = await db.Orders.SingleAsync(row => row.Id == order, ct);
        orderRow.Closed = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);
        var cancelled = await scheduling.SaveVisitAsync(null, session with { StartTime = new TimeOnly(9, 0) }, ct);
        await scheduling.CancelAsync(cancelled, 1, ct);
        var otherVisit = await scheduling.SaveVisitAsync(null, session with { SystemId = otherSystem, AssetId = null, StartTime = new TimeOnly(10, 0) }, ct);
        var adminVisit = await scheduling.SaveVisitAsync(null, session with { AssetId = second, TechnicianId = admin.User.Id, StartTime = new TimeOnly(11, 0) }, ct);

        var all = await timeline.HistoryAsync(site, system, started, today, 0, 30, ct, "todos");
        Assert.Equal(6, all.Count);
        Assert.Equal(all.OrderByDescending(row => row.Date), all);
        Assert.Equal(all.Skip(1).Take(2), await timeline.HistoryAsync(site, system, started, today, 1, 2, ct, "todos"));
        var lastCompleted = Assert.Single(all, row => row.VisitId == completed && row.Action == "Visita concluída");
        Assert.Equal((order, "Preventiva", "Concluída"), (lastCompleted.OrderId!.Value, lastCompleted.VisitKind, lastCompleted.Status));
        Assert.Equal("Cancelada", Assert.Single(all, row => row.VisitId == cancelled && row.Action == "Visita cancelada").Status);
        Assert.DoesNotContain(all, row => row.VisitId == otherVisit);
        var serialHistory = await timeline.HistoryAsync(null, null, started, today, 0, 30, ct, asset: camera);
        Assert.Equal(5, serialHistory.Count);
        Assert.All(serialHistory, row => Assert.Equal((camera, input.Serial), (row.AssetId!.Value, row.AssetSerial)));
        Assert.DoesNotContain(serialHistory, row => row.VisitId == adminVisit);
        var onlyVisits = await timeline.HistoryAsync(site, system, today, today, 0, 30, ct, "visitas");
        Assert.Equal(2, onlyVisits.Count);
        Assert.DoesNotContain(onlyVisits, row => row.OccurrenceId.HasValue);
        Assert.Equal(occurrence, Assert.Single(await timeline.HistoryAsync(site, system, started, today, 0, 30, ct)).OccurrenceId);
        await Assert.ThrowsAsync<Tonni.Application.InvalidData>(() => timeline.HistoryAsync(site, system, started, today, 0, 30, ct, "invalido"));
        await assets.SetActiveAsync(camera, false, 1, ct);
        await Assert.ThrowsAsync<Tonni.Application.InvalidData>(() => scheduling.GenerateAsync(plan, 2, ct));
        Assert.Equal(serialHistory, await timeline.HistoryAsync(null, null, started, today, 0, 30, ct, asset: camera));

        var externalMembership = await db.Memberships.IgnoreQueryFilters()
            .FirstAsync(row => row.AccountId == admin.User.Id && row.Active && row.BranchId != admin.BranchId, ct);
        var outside = await SignIn(db, "admin", externalMembership.CompanyId, externalMembership.BranchId);
        Assert.Empty(await Analytics(outside).HistoryAsync(site, system, started, today, 0, 30, ct, "todos"));

        technician = await SignIn(db, "tecnico", admin.CompanyId, admin.BranchId);
        var assigned = await Analytics(technician).HistoryAsync(site, system, started, today, 0, 30, ct, "todos");
        Assert.Equal(4, assigned.Count);
        Assert.DoesNotContain(assigned, row => row.VisitId == adminVisit || row.OccurrenceId.HasValue);
        await SignIn(db, "admin", admin.CompanyId, admin.BranchId);
        orderRow.AssignedId = admin.User.Id;
        await db.SaveChangesAsync(ct);
        technician = await SignIn(db, "tecnico", admin.CompanyId, admin.BranchId);
        Assert.DoesNotContain(await Analytics(technician).HistoryAsync(site, system, started, today, 0, 30, ct, "visitas"),
            row => row.VisitId == completed || row.OrderId.HasValue);
        await tx.RollbackAsync(ct);

        SecurityAnalytics Analytics(Access person)
        {
            var identity = new AccessService(db, person);
            return new(db, person, identity, product, new(db, person, identity, new(db, person, identity, product), product));
        }
    }
}
