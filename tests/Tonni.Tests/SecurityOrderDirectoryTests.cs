using System.Data;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task SecurityOrderDirectoryUsesScheduledDatesIndependentlyOfSortAndKeepsWorkInScope()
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
        var company = new CompanyService(db, admin, audit);
        var marker = "Cliente fictício carteira " + Guid.NewGuid().ToString("N")[..8];
        var client = await company.AddClientAsync(new(marker, null, "Rua de teste", "", ""), ct);
        var site = await operations.SaveSiteAsync(null, new(client, "Portaria fictícia", "Rua de teste", null, null, null), ct);
        var system = await operations.SaveSystemAsync(null, new(site, "CFTV fictício", "CFTV", 5, null, "IP", null, null), ct);
        var camera = await assets.SaveAsync(null, new(site, system, "Câmera teste da carteira", null, 1, null, null, null, null, null), ct);
        var sensor = await assets.SaveAsync(null, new(site, system, "Sensor teste da carteira", null, 1, null, null, null, null, null), ct);
        var day = SecurityScheduling.LocalDate(DateTimeOffset.UtcNow);
        var withinWeek = day.AddDays(day.DayOfWeek == DayOfWeek.Sunday ? -1 : 1);
        var outsideWeek = day.AddDays(8);
        var from = day.AddDays(-4);
        var due = day.AddDays(10);
        SecurityOrderPlanningInput Schedule(DateOnly dayOfVisit, TimeOnly time, int requestDay) =>
            new(from.AddDays(requestDay).ToDateTime(new TimeOnly(11, 30)), 15, "Nota interna da carteira",
                new(dayOfVisit.ToDateTime(time), site, system));

        var first = await work.CreateAsync(new NewWork("Visita atribuída", client, technician.User.Id, due, SecurityKind: "Corretiva",
            SecurityAssetId: camera, SecurityPlanning: Schedule(day, new(22, 17), 3), SecurityAdditionalAssets: [sensor]), ct);
        var second = await work.CreateAsync(new NewWork("Outra ordem atribuída", client, admin.User.Id, due, SecurityKind: "Garantia",
            SecurityPlanning: Schedule(day, new(23, 17), 2)), ct);
        var week = await work.CreateAsync(new NewWork("Visita da semana", client, technician.User.Id, due, SecurityKind: "Preditiva",
            SecurityPlanning: Schedule(withinWeek, new(22, 17), 1)), ct);
        var cancelledInput = Schedule(day, new(1, 17), 1);
        var cancelled = await work.CreateAsync(new NewWork("Compromisso cancelado", client, technician.User.Id, due, SecurityKind: "Preventiva",
            SecurityPlanning: cancelledInput), ct);
        await work.EditAsync(cancelled, new EditWork("Compromisso cancelado", client, technician.User.Id, due, 1,
            SecurityPlanning: cancelledInput with { Appointment = null, CancelAppointment = true }), ct);
        var later = await work.CreateAsync(new NewWork("Visita futura", client, technician.User.Id, due, SecurityKind: "Preditiva",
            SecurityPlanning: Schedule(outsideWeek, new(22, 17), 0)), ct);
        var archived = await work.CreateAsync(new("Ordem arquivada", client, null, due), ct);
        await work.SetArchivedAsync(archived, true, 1, ct);

        var inProgress = await db.Orders.SingleAsync(row => row.Id == first, ct);
        inProgress.Step = 1;
        var completed = await db.Orders.SingleAsync(row => row.Id == second, ct);
        completed.Closed = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);

        var today = new SecurityOrderDirectoryFilter(marker, Period: "hoje");
        var requestSorted = await work.SecurityOrderDirectoryAsync(today, 0, 25, ct);
        Assert.Equal(new[] { first, second }, requestSorted.Rows.Select(row => row.Id));
        Assert.Equal(new[] { "execucao", "concluida" }, requestSorted.Rows.Select(row => row.Status));
        Assert.Equal(1, requestSorted.StatusCounts["execucao"]);
        Assert.Equal(1, requestSorted.StatusCounts["concluida"]);
        Assert.Equal(0, requestSorted.StatusCounts["pendente"]);
        var itemList = requestSorted.Rows[0].Items;
        Assert.Equal(2, itemList.Length);
        Assert.EndsWith("Câmera teste da carteira", itemList[0]);
        Assert.EndsWith("Sensor teste da carteira", itemList[1]);

        var scheduledSorted = await work.SecurityOrderDirectoryAsync(today with { Sort = "agendamento" }, 0, 25, ct);
        Assert.Equal(new[] { second, first }, scheduledSorted.Rows.Select(row => row.Id));
        var numberSorted = await work.SecurityOrderDirectoryAsync(today with { Sort = "numero" }, 0, 1, ct);
        Assert.Equal(second, Assert.Single(numberSorted.Rows).Id);
        Assert.True(numberSorted.HasNext);
        var next = await work.SecurityOrderDirectoryAsync(today with { Sort = "numero" }, 1, 1, ct);
        Assert.Equal(first, Assert.Single(next.Rows).Id);
        Assert.False(next.HasNext);
        var weekly = await work.SecurityOrderDirectoryAsync(today with { Period = "semana" }, 0, 25, ct);
        Assert.Equal(new[] { first, second, week }, weekly.Rows.Select(row => row.Id));
        var filtered = await work.SecurityOrderDirectoryAsync(today with { Status = "execucao", Kind = "Corretiva" }, 0, 25, ct);
        Assert.Equal(first, Assert.Single(filtered.Rows).Id);
        Assert.Equal(1, filtered.StatusCounts["execucao"]);
        var statusOnly = await work.SecurityOrderDirectoryAsync(today with { Status = "execucao" }, 0, 25, ct);
        Assert.Equal(requestSorted.StatusCounts, statusOnly.StatusCounts);
        var byNumber = await work.SecurityOrderDirectoryAsync(new(inProgress.Number), 0, 25, ct);
        Assert.Equal(first, Assert.Single(byNumber.Rows).Id);
        var all = await work.SecurityOrderDirectoryAsync(new(marker), 0, 25, ct);
        Assert.DoesNotContain(all.Rows, row => row.Id == archived);
        Assert.Contains(all.Rows, row => row.Id == later);
        Assert.Null(Assert.Single(all.Rows, row => row.Id == cancelled).Scheduled);
        Assert.Equal(archived, Assert.Single((await work.SecurityOrderDirectoryAsync(new(marker, "arquivada"), 0, 25, ct)).Rows).Id);
        await Assert.ThrowsAsync<InvalidData>(() => work.SecurityOrderDirectoryAsync(today with { Sort = "cliente" }, 0, 25, ct));
        var setup = await work.SecurityOrderSetupAsync(ct);
        Assert.True(setup.Client && setup.Technician && setup.Order);

        var report = new SecurityOrderReports(db, admin, audit, new(db, admin, audit, product, operations), product);
        var reportRows = (await report.ReadAsync(new(admin.BranchId, day, day, "agendamento", null, null, null), false, ct)).Rows
            .Where(row => row.Id == first || row.Id == second).ToDictionary(row => row.Id);
        foreach (var row in requestSorted.Rows)
        {
            Assert.Equal(reportRows[row.Id].Status, row.Status);
            Assert.Equal(reportRows[row.Id].Scheduled, row.Scheduled);
        }

        var technicianWork = new WorkService(db, technician, new AccessService(db, technician), product);
        var own = await technicianWork.SecurityOrderDirectoryAsync(today, 0, 25, ct);
        Assert.Equal(first, Assert.Single(own.Rows).Id);
        Assert.Equal(0, own.StatusCounts["concluida"]);
        await Assert.ThrowsAsync<AccessDenied>(() => technicianWork.SecurityOrderSetupAsync(ct));
        await transaction.RollbackAsync(ct);
    }
}
