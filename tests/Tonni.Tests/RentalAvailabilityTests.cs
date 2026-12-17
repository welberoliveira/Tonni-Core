using System.Data;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task RentalCalendarAndBookingShareAvailabilityThroughInspectionAndMaintenance()
    {
        var product = Products.Find("locacao")!;
        await using var db = Open(product.Slug);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var admin = await SignIn(db, "admin");
        var audit = new AccessService(db, admin);
        var work = new WorkService(db, admin, audit, product);
        var company = new CompanyService(db, admin, audit);
        var catalog = new CatalogService(db, admin, audit, product);
        var availability = new RentalAvailability(db, admin, product);
        var maintenance = new RentalMaintenanceService(db, admin, audit, work, product);
        var today = RentalAvailability.Today;
        var stamp = Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();
        var codeA = "A-" + stamp;
        var codeB = "B-" + stamp;
        var assetA = await catalog.CreateAsync(new(codeA, "Gerador " + stamp, "Gerador fictício", null, null), ct);
        var assetB = await catalog.CreateAsync(new(codeB, "Gerador " + stamp, "Segundo gerador fictício", null, null), ct);
        var client = (await company.ClientsAsync(null, 0, 1, ct)).First().LocalId;
        var window = new RentalAvailabilityInput(admin.BranchId, stamp, today.AddDays(1), today.AddDays(5), 2);
        Assert.Equal(2, (await availability.ReadAsync(window, ct)).Available);
        await Assert.ThrowsAsync<InvalidData>(() => availability.ReadAsync(window with { Until = window.From }, ct));
        await Assert.ThrowsAsync<AccessDenied>(() => availability.ReadAsync(window with { Branch = Guid.NewGuid() }, ct));

        var first = await PrepareOrderAsync(codeA);
        var second = await PrepareOrderAsync(codeB);
        var competing = await PrepareOrderAsync(codeA);
        await ReserveAsync(first, today.AddDays(1), today.AddDays(3));
        await ReserveAsync(second, today.AddDays(3), today.AddDays(5));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => ReserveAsync(competing, today.AddDays(2), today.AddDays(4)));
        var result = await availability.ReadAsync(window, ct);
        Assert.Equal(0, result.Available);
        Assert.Equal(2, result.Units);
        Assert.All(result.Days, day => Assert.Equal(1, day.Available));
        Assert.Equal(first, Assert.Single(result.Items.Single(item => item.Id == assetA).Blocks).Order);
        Assert.Equal(second, Assert.Single(result.Items.Single(item => item.Id == assetB).Blocks).Order);
        var adjacent = await availability.ReadAsync(window with { Equipment = codeA, From = today.AddDays(3), Quantity = 1 }, ct);
        Assert.Equal(1, adjacent.Available);

        var input = new RentalMaintenanceInput(Guid.NewGuid(), assetA, null, "Ajuste fictício", today, today.AddDays(2), admin.User.Id, "Notas de teste.");
        var maintenanceId = await maintenance.SaveAsync(null, input, ct);
        Assert.Equal(maintenanceId, await maintenance.SaveAsync(null, input, ct));
        Assert.Equal(1, await maintenance.AffectedReservationsAsync(await maintenance.ReadAsync(maintenanceId, ct), ct));
        Assert.Equal(0, (await availability.ReadAsync(window with { Equipment = codeA, From = today.AddDays(20), Until = today.AddDays(22) }, ct)).Available);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => ReserveAsync(competing, today.AddDays(15), today.AddDays(16)));
        await AdvanceAsync(first, "contratos");
        await Assert.ThrowsAsync<ConcurrentEdit>(() => AdvanceAsync(first, "saidas", values => values["data"] = today.AddDays(1).ToString("yyyy-MM-dd")));
        await maintenance.SaveAsync(maintenanceId, input with { Version = 1, Expected = today.AddDays(3) }, ct);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => maintenance.ChangeAsync(maintenanceId, 1, "liberar", "Teste", ct));
        Assert.Equal(today, (await maintenance.PreviewReleaseAsync(maintenanceId, ct)).Ends);
        await maintenance.ChangeAsync(maintenanceId, 2, "liberar", "Reparo conferido.", ct);
        Assert.Equal(1, (await availability.ReadAsync(window with { Equipment = codeA, From = today.AddDays(20), Until = today.AddDays(22) }, ct)).Available);
        var scheduled = await maintenance.SaveAsync(null, input with { Operation = Guid.NewGuid(), Asset = assetB, Starts = today.AddDays(10), Expected = null }, ct);
        Assert.Equal(scheduled, Assert.Single((await maintenance.ListAsync(assetB, stamp, RentalMaintenanceService.Planned, 1, ct)).Rows).Record.Id);
        await maintenance.ChangeAsync(scheduled, 1, "cancelar", "Serviço reagendado.", ct);

        var overdueOrder = await PrepareOrderAsync(codeA);
        await ReserveAsync(overdueOrder, today.AddDays(-4), today.AddDays(-2));
        await AdvanceAsync(overdueOrder, "contratos");
        await AdvanceAsync(overdueOrder, "saidas", values => values["data"] = today.AddDays(-4).ToString("yyyy-MM-dd"));
        var overdueWindow = window with { Equipment = codeA, From = today.AddDays(10), Until = today.AddDays(14), Quantity = 1 };
        Assert.Equal("Prazo vencido · liberação pendente", Assert.Single(Assert.Single((await availability.ReadAsync(overdueWindow, ct)).Items).Blocks).Status);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => ReserveAsync(competing, today.AddDays(10), today.AddDays(12)));
        await AdvanceAsync(overdueOrder, "devolucoes", values => values["data"] = today.ToString("yyyy-MM-dd"));
        await Assert.ThrowsAsync<InvalidData>(() => AdvanceAsync(overdueOrder, "vistorias", values => values["manutencao"] = codeB));
        await AdvanceAsync(overdueOrder, "vistorias", values => { values["condicao"] = "Cabo avariado"; values["manutencao"] = codeA; });
        var report = await work.GetAsync(overdueOrder, false, ct);
        var inspection = Assert.Single(report.History, row => row.Stage == "vistorias");
        var automatic = Assert.Single((await maintenance.ListAsync(assetA, null, null, 1, ct, inspection.Id)).Rows);
        Assert.Equal(overdueOrder, automatic.Record.OrderId);
        Assert.Equal("Cabo avariado", automatic.Record.Notes);
        var inspectionScope = new RentalMaintenanceFilter(assetA, null, RentalMaintenanceService.InProgress, Inspection: inspection.Id, From: today, To: today);
        var authorizedDirectory = await maintenance.DirectoryAsync(inspectionScope, ct);
        Assert.Equal(new(1, 0, 1, 0), authorizedDirectory.Counts);
        Assert.Equal(automatic.Record.Id, Assert.Single(authorizedDirectory.Rows).Record.Id);
        Assert.Equal(automatic.Record.Id, Assert.Single(Assert.Single((await availability.ReadAsync(overdueWindow, ct)).Items).Blocks).Maintenance);

        var membership = await db.Memberships.SingleAsync(row => row.CompanyId == admin.CompanyId && row.BranchId == admin.BranchId
            && row.AccountId == admin.User.Id, ct);
        membership.Role = Roles.Technician;
        membership.Permissions = [Permission.Operations];
        var otherOrder = await db.Orders.SingleAsync(row => row.Id == first, ct);
        otherOrder.AssignedId = null;
        var hiddenOrigin = await db.Orders.SingleAsync(row => row.Id == overdueOrder, ct);
        hiddenOrigin.AssignedId = null;
        await db.SaveChangesAsync(ct);
        var tech = await SignIn(db, "admin", admin.CompanyId, admin.BranchId);
        var techAudit = new AccessService(db, tech);
        var techMaintenance = new RentalMaintenanceService(db, tech, techAudit, new WorkService(db, tech, techAudit, product), product);
        var scope = (await new RentalAvailability(db, tech, product).ReadAsync(window with { Equipment = codeA }, ct)).Items.Single();
        Assert.Null(Assert.Single(scope.Blocks, block => block.Status == "Reservado").Order);
        Assert.Null((await techMaintenance.ReadAsync(automatic.Record.Id, ct)).Record.InspectionId);
        var restrictedDirectory = await techMaintenance.DirectoryAsync(inspectionScope, ct);
        Assert.Equal(new(0, 0, 0, 0), restrictedDirectory.Counts);
        Assert.Empty(restrictedDirectory.Rows);
        await Assert.ThrowsAsync<AccessDenied>(() => techMaintenance.ChangeAsync(automatic.Record.Id, 1, "liberar", "Teste", ct));

        async Task<Guid> PrepareOrderAsync(string code)
        {
            var id = await work.CreateAsync(new("Locação de teste " + stamp, client, admin.User.Id, today.AddDays(6)), ct);
            await AdvanceAsync(id, "acervo", values => values["equipamento"] = code);
            await AdvanceAsync(id, "orcamentos");
            return id;
        }

        Task ReserveAsync(Guid id, DateOnly start, DateOnly end) => AdvanceAsync(id, "reservas", values =>
        {
            values["inicio"] = start.ToString("yyyy-MM-dd");
            values["fim"] = end.ToString("yyyy-MM-dd");
        });

        async Task AdvanceAsync(Guid id, string stage, Action<Dictionary<string, string?>>? change = null)
        {
            var view = await work.GetAsync(id, false, ct);
            Assert.Equal(stage, view.Next?.Key);
            var values = Values(product.Slug, view.Next!);
            change?.Invoke(values);
            await work.AdvanceAsync(id, new(Guid.NewGuid(), view.Order.Version, stage, values), false, ct);
        }
    }
}
