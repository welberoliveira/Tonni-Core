using System.Data;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task ClimateManagementReportsShareDateWindowsFinancialPermissionsAndBranchScope()
    {
        var product = Products.Find("climatizacao")!;
        await using var db = Open(product.Slug);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var technician = await SignIn(db, "tecnico");
        var admin = await SignIn(db, "admin", technician.CompanyId, technician.BranchId);
        var (service, companies, work, _, commercial) = For(admin);
        var fixture = await PrepareJointVisitAsync(db, product, admin, ct);
        var marker = fixture.Unique;
        var today = ClimateAgenda.LocalDay(DateTimeOffset.UtcNow);
        var scope = new ClimateManagementFilter(today.AddDays(-6), today, Search: marker);
        var lateClient = await companies.AddClientAsync(new("Cliente antigo " + marker, null, "", "", ""), ct);
        var neverClient = await companies.AddClientAsync(new("Cliente novo " + marker, null, "", "", ""), ct);
        var thresholdClient = await companies.AddClientAsync(new("Cliente no limite " + marker, null, "", "", ""), ct);

        var quoteInput = new ClimateQuoteInput(Guid.NewGuid(), fixture.Client, null, null, "Orçamento " + marker, null,
            [new("Serviço", "Limpeza fictícia", 1, 100)], 0, 0, today, "Pix", null, null, null,
            ClimateCommercial.WorkOrderDestination, null, null, false);
        async Task<Guid> Quote(string status, int validity, int created = 0)
        {
            var id = await commercial.SaveQuoteAsync(null, quoteInput with { Operation = Guid.NewGuid() }, ct);
            var day = ClimateAgenda.StartOfLocalDay(today.AddDays(created));
            await db.ClimateQuotes.Where(row => row.Id == id).ExecuteUpdateAsync(update => update
                .SetProperty(row => row.Status, status).SetProperty(row => row.Created, day)
                .SetProperty(row => row.ValidUntil, today.AddDays(validity)), ct);
            return id;
        }
        await Quote(ClimateCommercial.Approved, 1);
        await Quote(ClimateCommercial.Converted, 1);
        await Quote(ClimateCommercial.Rejected, 1);
        var draft = await Quote(ClimateCommercial.Draft, -40);
        var near = await Quote(ClimateCommercial.Presented, 7);
        var recentlyExpired = await Quote(ClimateCommercial.Presented, -7);
        await Quote(ClimateCommercial.Presented, 8);
        await Quote(ClimateCommercial.Presented, -8);
        await Quote(ClimateCommercial.Cancelled, 1);
        await Quote(ClimateCommercial.Approved, 1, -7);

        var summary = await service.ReadAsync(ClimateManagementReports.QuoteSummary, scope, false, ct);
        Assert.Equal(9, summary.Total);
        Assert.Equal(900m, Amount(summary, "Valor total"));
        Assert.Equal(66.7m, Amount(summary, "Taxa de aprovação"));
        var open = await service.ReadAsync(ClimateManagementReports.OpenQuotes, scope with { Days = 7 }, false, ct);
        Assert.Equal(new[] { draft, recentlyExpired, near }.Select(id => $"/orcamentos/{id:D}"), open.Rows.Select(row => row.Path));
        var expired = await service.ReadAsync(ClimateManagementReports.OpenQuotes, scope with { Days = 7, Status = "Vencido" }, false, ct);
        Assert.Equal($"/orcamentos/{recentlyExpired:D}", Assert.Single(expired.Rows).Path);

        async Task<Guid> Order(string title, Guid client, Guid? assigned, Guid? asset, int due, int? closed, decimal amount = 0)
        {
            var id = await work.CreateAsync(new(title + " " + marker, client, assigned, today.AddDays(due), asset), ct);
            if (closed is int offset)
            {
                var when = ClimateAgenda.StartOfLocalDay(today.AddDays(offset));
                await db.Orders.Where(row => row.Id == id).ExecuteUpdateAsync(update => update
                    .SetProperty(row => row.Closed, when).SetProperty(row => row.Amount, amount), ct);
            }
            return id;
        }
        var first = await Order("Serviço 1", fixture.Client, technician.User.Id, fixture.Assets[0], -6, -6, 80);
        var last = await Order("Serviço 2", fixture.Client, admin.User.Id, fixture.Assets[0], 0, 0, 120);
        await Order("Serviço antigo", lateClient, admin.User.Id, null, -95, -95);
        await Order("Serviço no limite", thresholdClient, technician.User.Id, null, -90, -90);
        var overdue = await Order("Ordem atrasada", fixture.Client, technician.User.Id, null, -35, null);
        var due = await Order("Ordem hoje", fixture.Client, technician.User.Id, null, 0, null);
        var edge = await Order("Ordem no último dia", fixture.Client, admin.User.Id, null, 7, null);
        await Order("Ordem além da janela", fixture.Client, admin.User.Id, null, 8, null);
        var archived = await Order("Ordem arquivada", fixture.Client, admin.User.Id, null, 0, null);
        await db.Orders.Where(row => row.Id == archived).ExecuteUpdateAsync(update => update.SetProperty(row => row.Archived, true), ct);

        var completed = await service.ReadAsync(ClimateManagementReports.Completed, scope, false, ct);
        Assert.Equal(new[] { last, first }.Select(id => $"/ordens/{id:D}"), completed.Rows.Select(row => row.Path));
        Assert.Equal(200m, Amount(completed, "Valor dos serviços"));
        var backlog = await service.ReadAsync(ClimateManagementReports.Backlog, scope with { Days = 7 }, false, ct);
        Assert.Equal(new[] { overdue, due, edge }.Select(id => $"/ordens/{id:D}"), backlog.Rows.Select(row => row.Path));
        Assert.Equal(1m, Amount(backlog, "Atrasada"));

        var best = Assert.Single((await service.ReadAsync(ClimateManagementReports.Ranking, scope, false, ct)).Rows);
        Assert.Equal($"/clientes/{fixture.Client:D}", best.Path);
        Assert.Equal(2m, best.Cells[2].Number);
        var inactive = await service.ReadAsync(ClimateManagementReports.Inactive, scope with { Days = 90 }, true, ct);
        Assert.Equal(new[] { neverClient, lateClient }.Select(id => $"/clientes/{id:D}"), inactive.Rows.Select(row => row.Path));
        Assert.Null(inactive.Rows[0].Cells[1].Date);
        Assert.Equal(today.AddDays(-95), inactive.Rows[1].Cells[1].Date);

        await db.ClimateEquipment.Where(row => row.Id == fixture.Assets[0]).ExecuteUpdateAsync(update => update.SetProperty(row => row.Refrigerant, "R-410A"), ct);
        var equipmentFilter = scope with { EquipmentType = "Split", Refrigerant = "R-410A", MinimumCapacity = 12000, MaximumCapacity = 12000 };
        var inventory = await service.ReadAsync(ClimateManagementReports.Inventory, equipmentFilter, false, ct);
        var item = Assert.Single(inventory.Rows);
        Assert.Equal($"/equipamentos/{fixture.Assets[0]:D}", item.Path);
        Assert.Equal(12000m, item.Cells[6].Number);
        Assert.Equal(today, item.Cells[7].Date);
        await Assert.ThrowsAsync<InvalidData>(() => service.ReadAsync(ClimateManagementReports.Inventory,
            equipmentFilter with { MinimumCapacity = 15000 }, false, ct));

        var grant = await db.Memberships.SingleAsync(row => row.AccountId == technician.User.Id && row.BranchId == admin.BranchId, ct);
        grant.Permissions = [Permission.Operations, Permission.Reports, Permission.Clients];
        await db.SaveChangesAsync(ct);
        var person = For(await SignIn(db, "tecnico", admin.CompanyId, admin.BranchId)).Reports;
        var own = await person.ReadAsync(ClimateManagementReports.Completed, scope, true, ct);
        Assert.Equal($"/ordens/{first:D}", Assert.Single(own.Rows).Path);
        Assert.DoesNotContain(own.Columns, column => column.Kind == ClimateManagementReports.Money);
        Assert.DoesNotContain(own.Metrics, metric => metric.Kind == ClimateManagementReports.Money);
        Assert.Equal(today.AddDays(-6), Assert.Single((await person.ReadAsync(ClimateManagementReports.Inventory, equipmentFilter, false, ct)).Rows).Cells[7].Date);
        await Assert.ThrowsAsync<AccessDenied>(() => person.ReadAsync(ClimateManagementReports.QuoteSummary, scope, true, ct));
        await Assert.ThrowsAsync<AccessDenied>(() => person.ReadAsync(ClimateManagementReports.Inactive, scope, false, ct));

        var otherBranch = admin.Units.First(unit => unit.BranchId != admin.BranchId && unit.Administrator && unit.Can(Permission.Reports));
        var outside = For(await SignIn(db, "admin", otherBranch.CompanyId, otherBranch.BranchId)).Reports;
        Assert.Empty((await outside.ReadAsync(ClimateManagementReports.Completed, scope, false, ct)).Rows);
        Assert.Empty((await outside.ReadAsync(ClimateManagementReports.Inventory, equipmentFilter, false, ct)).Rows);
        await transaction.RollbackAsync(ct);

        static decimal? Amount(ClimateManagementResult report, string label) =>
            Assert.Single(report.Metrics, metric => metric.Label == label).Value;

        (ClimateManagementReports Reports, CompanyService Company, WorkService Work, ClimateAssets Assets, ClimateCommercial Commercial) For(Access unit)
        {
            var audit = new AccessService(db, unit);
            var work = new WorkService(db, unit, audit, product);
            var companies = new CompanyService(db, unit, audit);
            var assets = new ClimateAssets(db, unit, audit, product);
            var plans = new ClimatePlans(db, unit, audit, work, product);
            return (new(db, unit, audit, work, companies, assets), companies, work, assets, new(db, unit, audit, product, work, plans, companies));
        }
    }
}
