using System.Data;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task SecurityOrderEquipmentPreservesTheAnchorAndAppliesTheAssignedTechnicianPolicy()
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
        var assets = new SecurityAssets(db, admin, audit, operations);
        var reports = new SecurityOrderReports(db, admin, audit, new(db, admin, audit, product, operations), product);
        var config = await work.ReadSecurityEquipmentConfigurationAsync(ct);
        await work.SaveSecurityEquipmentConfigurationAsync(config with { TechnicianChanges = true }, ct);
        var allowed = await work.ReadSecurityEquipmentConfigurationAsync(ct);
        var stamp = Guid.NewGuid().ToString("N")[..8];
        var company = new CompanyService(db, admin, audit);
        var client = await company.AddClientAsync(new("Cliente fictício equipamento " + stamp, null, "Rua de teste", "", ""), ct);
        var other = await company.AddClientAsync(new("Outro cliente de teste " + stamp, null, "Rua de teste", "", ""), ct);
        var site = await operations.SaveSiteAsync(null, new(client, "Entrada fictícia", "Rua de teste", null, null, null), ct);
        var otherSite = await operations.SaveSiteAsync(null, new(client, "Segunda unidade fictícia", "Rua de teste", null, null, null), ct);
        var foreignSite = await operations.SaveSiteAsync(null, new(other, "Unidade de outro cliente", "Rua de teste", null, null, null), ct);
        var system = await operations.SaveSystemAsync(null, new(site, "CFTV A", "CFTV", 5, null, "IP", null, null), ct);
        var otherSystem = await operations.SaveSystemAsync(null, new(otherSite, "CFTV B", "CFTV", 5, null, "IP", null, null), ct);
        var foreignSystem = await operations.SaveSystemAsync(null, new(foreignSite, "CFTV C", "CFTV", 5, null, "IP", null, null), ct);
        var principal = await assets.SaveAsync(null, new(site, system, "Central principal", null, 8, null, null, null, null, null), ct);
        var device = new SecurityAssetInput(site, system, "Câmera adicional " + stamp, "FICTICIO-" + stamp, 1, null, null, null, null, null);
        var camera = await assets.SaveAsync(null, device, ct);
        var second = await assets.SaveAsync(null, device with { Name = "Sensor de verificação", Serial = null }, ct);
        var wrongSite = await assets.SaveAsync(null, device with { SiteId = otherSite, SystemId = otherSystem, Serial = null }, ct);
        var wrongClient = await assets.SaveAsync(null, device with { SiteId = foreignSite, SystemId = foreignSystem, Serial = null }, ct);
        var dd = SecurityScheduling.LocalDate(DateTimeOffset.UtcNow);
        var due = dd.AddDays(11);
        var planning = new SecurityOrderPlanningInput(EstimatedMinutes: 30,
            Appointment: new(due.ToDateTime(new TimeOnly(15, 20)), site, system));
        var input = new NewWork("Ordem com dois equipamentos " + stamp, client, technician.User.Id, due,
            SecurityAssetId: principal, SecurityPlanning: planning, SecurityAdditionalAssets: [camera]);
        await Assert.ThrowsAsync<InvalidData>(() => work.CreateAsync(input with { SecurityAdditionalAssets = [wrongSite] }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => work.CreateAsync(input with { SecurityAdditionalAssets = [wrongClient] }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => work.CreateAsync(input with { SecurityAdditionalAssets = [principal] }, ct));
        db.ChangeTracker.Clear();
        var id = await work.CreateAsync(input, ct);
        var opened = await work.GetAsync(id, false, ct);
        Assert.Equal(principal, opened.SecurityEquipment!.Primary!.Id);
        Assert.Equal(site, opened.SecurityEquipment.SiteId);
        Assert.Equal(camera, Assert.Single(opened.SecurityEquipment.Additional).Id);
        Assert.Equal(allowed.Version, opened.Order.WorkflowVersion);
        await work.SaveSecurityEquipmentConfigurationAsync(allowed with { TechnicianChanges = false }, ct);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => work.SaveSecurityEquipmentConfigurationAsync(allowed, ct));
        var locked = await work.CreateAsync(new("Ordem para política restrita " + stamp, client, technician.User.Id, due,
            SecurityAdditionalAssets: [camera]), ct);

        await assets.SaveAsync(camera, device with { Name = "Etiqueta renomeada " + stamp, Version = 1 }, ct);
        await assets.SetActiveAsync(camera, false, 2, ct);
        var report = await reports.ReadAsync(new(admin.BranchId, dd, dd, "abertura", null, null, technician.User.Id), false, ct);
        var listed = Assert.Single(report.Rows, row => row.Id == id);
        Assert.Contains(device.Name, listed.Equipment);
        Assert.Contains(report.Breakdown.Single(row => row.Name == "Por equipamento").Groups, group => group.Id == camera && group.Total == 2);
        await SignIn(db, "tecnico", admin.CompanyId, admin.BranchId);
        var techAudit = new AccessService(db, technician);
        var field = new WorkService(db, technician, techAudit, product);
        var noEdit = await field.GetAsync(locked, false, ct);
        Assert.False(noEdit.SecurityEquipment!.CanEdit);
        await Assert.ThrowsAsync<AccessDenied>(() => field.ReadSecurityEquipmentConfigurationAsync(ct));
        await Assert.ThrowsAsync<AccessDenied>(() => field.EditAsync(locked, new(noEdit.Order.Title, client, technician.User.Id, due,
            noEdit.Order.Version, SecurityAdditionalAssets: []), ct));
        var oldDetail = await field.GetAsync(id, false, ct);
        Assert.True(oldDetail.SecurityEquipment!.CanEdit);
        var changed = new EditWork(input.Title, client, technician.User.Id, due, oldDetail.Order.Version, SecurityAdditionalAssets: [camera, second]);
        await field.EditAsync(id, changed, ct);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => field.EditAsync(id, changed, ct));
        oldDetail = await field.GetAsync(id, false, ct);
        await field.EditAsync(id, changed with { Version = oldDetail.Order.Version, SecurityAdditionalAssets = [camera] }, ct);
        Assert.NotNull((await db.SecurityOrderAssets.AsNoTracking().SingleAsync(row => row.OrderId == id && row.AssetId == second, ct)).RemovedAt);

        var detail = await field.GetAsync(id, false, ct);
        while (detail.Next?.Key != "checklists")
        {
            var next = Assert.IsType<Stage>(detail.Next);
            await field.AdvanceAsync(id, new(Guid.NewGuid(), detail.Order.Version, next.Key, Values(product.Slug, next)), false, ct);
            detail = await field.GetAsync(id, false, ct);
        }
        var inField = Assert.Single(await field.FieldQueueAsync(ct), row => row.Order.Id == id);
        Assert.Equal(device.Name, Assert.Single(inField.SecurityEquipment!.Additional).Name);
        var result = await field.AdvanceAsync(id, new(Guid.NewGuid(), detail.Order.Version, "checklists", Values(product.Slug, detail.Next!),
            FieldReport: new(FieldReportInput.Completed, null)), true, ct);
        await Assert.ThrowsAsync<InvalidData>(() => field.EditAsync(id, changed with { Version = result.Version, SecurityAdditionalAssets = [] }, ct));
        await field.AdvanceAsync(id, new(Guid.NewGuid(), result.Version, "relatorio-visita", new() { ["conclusao"] = "Teste concluído" }), false, ct);
        var documents = new StageDocuments(db, field, new(db, technician, techAudit, product), technician, techAudit, product);
        var choice = Assert.Single((await documents.ReadAsync(id, SecurityReportDeliveries.Kind, ct)).Options);
        var pdf = Encoding.Latin1.GetString(await documents.PreviewAsync(id, new(SecurityReportDeliveries.Kind, choice.Source!.Value), ct));
        Assert.Contains("Equipamento principal:", pdf);
        Assert.Contains(device.Name, pdf);
        Assert.DoesNotContain("Sensor de verificação", pdf);
        await transaction.RollbackAsync(ct);
    }
}
