using System.Data;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [RentalPlanBillingFact]
    public async Task SecurityPmocBindsAReviewedSnapshotToTheMaintenancePlanAndPreservesThePdf()
    {
        await using var db = OpenSecurityPlanAdministration();
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var (admin, technicianId, membershipId) = await FleetCompanyAsync(db);
        var member = await db.Memberships.SingleAsync(row => row.Id == membershipId, ct);
        member.Permissions = [Permission.Operations, Permission.Clients, Permission.Reports];
        await db.SaveChangesAsync(ct);
        admin = await SignIn(db, "admin", admin.CompanyId, admin.BranchId);

        var product = Products.Find("seguranca")!;
        var audit = new AccessService(db, admin);
        var work = new WorkService(db, admin, audit, product);
        var operations = new SecurityOperations(db, admin, audit, work, product);
        var checklists = new SecurityChecklists(db, admin, audit, operations);
        var plans = new SecurityScheduling(db, admin, audit, work, operations, checklists, new(db, admin, audit, operations));
        var pmoc = new SecurityPmoc(db, admin, audit, operations);
        var client = await new CompanyService(db, admin, audit).AddClientAsync(new("Cliente fictício PMOC", null, "Rua de teste", "", ""), ct);
        var site = await operations.SaveSiteAsync(null, new(client, "Unidade de teste", "Rua de teste", null, null, null), ct);
        var system = await operations.SaveSystemAsync(null, new(site, "Sistema técnico", "CFTV", null, null, "IP", null, null), ct);
        var checklist = await checklists.SaveAsync(null, new("Checklist preventivo", "CFTV", "Conferir a unidade?", false, false), ct);
        var source = new MaintenanceInput("Plano preventivo fictício", site, system, checklist, technicianId, 3,
            SecuritySubscriptionRules.Today.AddDays(10), new(9, 0), 60);
        var plan = await plans.SavePlanAsync(null, source, ct);
        var anotherPlan = await plans.SavePlanAsync(null, source with { Name = "Segundo plano preventivo fictício" }, ct);
        var equipment = new SecurityPmocEquipment("Recepção", "AC01", "Split 1", 12000);
        var input = new SecurityPmocInput(1, 0, "Profissional de teste", "CREA-MG fictício", "ART fictícia 001",
            [equipment, new("Recepção", "AC02", "Split 2", 9000), new("Sala técnica", "AC03", "Cassete", 18000)], "Limpar filtros.");
        Assert.False(await pmoc.ShowInPlanAsync(plan, ct));
        await Assert.ThrowsAsync<InvalidData>(() => pmoc.SaveAsync(plan, input, ct));

        var config = await pmoc.SettingsAsync(ct);
        Assert.False(config.Enabled);
        await pmoc.ConfigureAsync(config with { Enabled = true }, ct);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => pmoc.ConfigureAsync(config, ct));
        Assert.True(await pmoc.ShowInPlanAsync(plan, ct));
        await Assert.ThrowsAsync<InvalidData>(() => pmoc.PreviewAsync(plan, ct));
        await Assert.ThrowsAsync<InvalidData>(() => pmoc.SaveAsync(plan, input with { Art = " " }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => pmoc.SaveAsync(plan, input with { Equipment = [equipment, equipment with { Identification = "ac01" }] }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => pmoc.SaveAsync(plan, input with { Equipment = [equipment with { Capacity = 0 }] }, ct));

        await pmoc.SaveAsync(plan, input, ct);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => pmoc.SaveAsync(plan, input, ct));
        var preview = await pmoc.PreviewAsync(plan, ct);
        Assert.Contains("ART: ART fictícia 001", preview.Lines);
        Assert.Contains("Ambiente: Sala técnica", preview.Lines);
        Assert.Contains("Capacidade total: 39.000 BTU/h", preview.Lines);
        await operations.SaveSiteAsync(site, new(client, "Unidade revisada", "Rua de teste", null, null, null, 1), ct);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => pmoc.IssueAsync(plan, preview.Confirmation, ct));
        var reviewed = await pmoc.PreviewAsync(plan, ct);
        var issued = await pmoc.IssueAsync(plan, reviewed.Confirmation, ct);
        Assert.Equal("PM001", issued.Code);
        Assert.Equal(issued.Id, (await pmoc.IssueAsync(plan, reviewed.Confirmation, ct)).Id);
        var document = await pmoc.DownloadAsync(plan, issued.Id, ct);
        Assert.StartsWith("%PDF-", Encoding.Latin1.GetString(document.Content));
        Assert.Contains("Unidade revisada", Encoding.Latin1.GetString(document.Content));
        await Assert.ThrowsAsync<MissingRecord>(() => pmoc.DownloadAsync(anotherPlan, issued.Id, ct));

        await pmoc.SaveAsync(anotherPlan, input with { Art = "ART fictícia 002" }, ct);
        var next = await pmoc.IssueAsync(anotherPlan, (await pmoc.PreviewAsync(anotherPlan, ct)).Confirmation, ct);
        Assert.Equal("PM002", next.Code);

        var otherSystem = await operations.SaveSystemAsync(null, new(site, "Outro sistema", "CFTV", null, null, "IP", null, null), ct);
        await plans.SavePlanAsync(plan, source with { SystemId = otherSystem, Version = 1 }, ct);
        Assert.True((await pmoc.ReadAsync(plan, 1, ct)).ScopeChanged);
        await Assert.ThrowsAsync<InvalidData>(() => pmoc.PreviewAsync(plan, ct));
        await pmoc.SaveAsync(plan, input with { PlanVersion = 2, Version = 1, Art = "ART fictícia revisada" }, ct);
        Assert.False((await pmoc.ReadAsync(plan, 1, ct)).ScopeChanged);
        var revised = await pmoc.IssueAsync(plan, (await pmoc.PreviewAsync(plan, ct)).Confirmation, ct);
        Assert.Equal("PM003", revised.Code);
        Assert.Equal(document.Content, (await pmoc.DownloadAsync(plan, issued.Id, ct)).Content);
        await plans.SetPlanActiveAsync(plan, false, 2, ct);
        await Assert.ThrowsAsync<InvalidData>(() => pmoc.PreviewAsync(plan, ct));
        await pmoc.ConfigureAsync((await pmoc.SettingsAsync(ct)) with { Enabled = false }, ct);
        Assert.True(await pmoc.ShowInPlanAsync(plan, ct));
        Assert.Equal(2, (await pmoc.ReadAsync(plan, 1, ct)).History.Count);
        Assert.Equal(document.Content, (await pmoc.DownloadAsync(plan, issued.Id, ct)).Content);
        Assert.Equal(issued.Id, (await pmoc.IssueAsync(plan, reviewed.Confirmation, ct)).Id);

        var tech = await SignIn(db, "tecnico", admin.CompanyId, admin.BranchId);
        var techAudit = new AccessService(db, tech);
        var techWork = new WorkService(db, tech, techAudit, product);
        var restricted = new SecurityPmoc(db, tech, techAudit, new(db, tech, techAudit, techWork, product));
        await Assert.ThrowsAsync<AccessDenied>(() => restricted.ReadAsync(plan, 1, ct));
        await Assert.ThrowsAsync<AccessDenied>(() => restricted.DownloadAsync(plan, issued.Id, ct));

        await SignIn(db, "admin", admin.CompanyId, admin.BranchId);
        member.Permissions = [Permission.Operations, Permission.Clients];
        await db.SaveChangesAsync(ct);
        var noReports = await SignIn(db, "admin", admin.CompanyId, admin.BranchId);
        var noReportsAudit = new AccessService(db, noReports);
        var noReportsWork = new WorkService(db, noReports, noReportsAudit, product);
        var masked = new SecurityPmoc(db, noReports, noReportsAudit, new(db, noReports, noReportsAudit, noReportsWork, product));
        Assert.Equal(2, (await masked.ReadAsync(plan, 1, ct)).History.Count);
        await Assert.ThrowsAsync<AccessDenied>(() => masked.DownloadAsync(plan, issued.Id, ct));

        var branch = await new CompanyService(db, admin, audit).AddBranchAsync("Outra filial de teste", "Contagem", ct);
        var outside = await SignIn(db, "admin", admin.CompanyId, branch);
        var outsideAudit = new AccessService(db, outside);
        var outsideWork = new WorkService(db, outside, outsideAudit, product);
        var other = new SecurityPmoc(db, outside, outsideAudit, new(db, outside, outsideAudit, outsideWork, product));
        await Assert.ThrowsAsync<MissingRecord>(() => other.ReadAsync(plan, 1, ct));

        await tx.RollbackAsync(ct);
    }
}
