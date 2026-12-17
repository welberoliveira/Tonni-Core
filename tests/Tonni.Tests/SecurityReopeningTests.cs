using System.Data;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task SecurityReopeningKeepsClosedOrdersAndCountsOneOccurrencePerPeriod()
    {
        var product = Products.Find("seguranca")!;
        await using var db = Open(product.Slug);
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var technician = await SignIn(db, "tecnico");
        var admin = await SignIn(db, "admin", technician.CompanyId, technician.BranchId);
        var audit = new AccessService(db, admin);
        var work = new WorkService(db, admin, audit, product);
        var service = new SecurityOperations(db, admin, audit, work, product);
        var finance = new WorkshopReceivables(db, admin, audit, product);
        var analytics = new SecurityAnalytics(db, admin, audit, product, service);
        var now = DateTimeOffset.UtcNow;
        var today = SecurityScheduling.LocalDate(now);
        var original = today.AddDays(-4);
        var client = await new CompanyService(db, admin, audit).AddClientAsync(
            new("Cliente fictício de reabertura " + Guid.NewGuid().ToString("N"), null, "Rua de teste", "", ""), ct);
        var site = await service.SaveSiteAsync(null, new(client, "Unidade fictícia de retorno", "Rua de teste", null, null, null), ct);
        var system = await service.SaveSystemAsync(null, new(site, "Câmeras da portaria", "CFTV", 4, null, "IP", null, null), ct);
        var asset = await new SecurityAssets(db, admin, audit, service).SaveAsync(null,
            new(site, system, "Câmera fictícia", null, 1, "IP", null, null, null, null), ct);
        var input = new OccurrenceInput(site, system, "Falha de imagem", "Normal", now.AddDays(-4), "Perda intermitente de imagem", AssetId: asset);
        var id = await service.SaveOccurrenceAsync(null, input, ct);
        var order = Assert.IsType<Guid>(await service.TriageAsync(id, await TriageAsync(), ct));
        await Assert.ThrowsAsync<Tonni.Application.InvalidData>(() => service.ResolveAsync(id, 2, "Imagem revisada", ct));
        var closed = await FinishOrderAsync(order);
        await service.ResolveAsync(id, 2, "Primeira instalação revisada", ct);
        var before = (await service.OccurrenceAsync(id, ct)).Occurrence;
        var chargeInput = new ReceivableInput(client, "Primeira visita fictícia", null, "Pix", today, today.AddDays(7), 120m,
            Operation: Guid.NewGuid(), SecurityOrigin: new(order, null));
        var charge = await finance.SaveAsync(null, chargeInput, ct);

        technician = await SignIn(db, "tecnico", admin.CompanyId, admin.BranchId);
        var technicianAudit = new AccessService(db, technician);
        var technicianService = new SecurityOperations(db, technician, technicianAudit, new(db, technician, technicianAudit, product), product);
        await Assert.ThrowsAsync<AccessDenied>(() => technicianService.ReopenAsync(id, before.Version, "Voltou a falhar", ct));
        await SignIn(db, "admin", admin.CompanyId, admin.BranchId);
        await Assert.ThrowsAsync<Tonni.Application.InvalidData>(() => service.ReopenAsync(id, before.Version, " ", ct));
        await service.ReopenAsync(id, before.Version, "Voltou a falhar", ct);
        await service.ReopenAsync(id, before.Version, "Voltou a falhar", ct);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => service.ReopenAsync(id, before.Version, "Motivo diferente", ct));

        var returned = await service.OccurrenceAsync(id, ct);
        Assert.Equal(("Aberta", before.Number, before.AssigneeId), (returned.Occurrence.Status, returned.Occurrence.Number, returned.Occurrence.AssigneeId));
        Assert.Null(returned.Occurrence.OrderId);
        Assert.Null(returned.Occurrence.Due);
        Assert.True(returned.RequiresNewOrder);
        Assert.Equal(asset, returned.Occurrence.AssetId);
        var report = new SecurityOrderReports(db, admin, audit, analytics, product);
        var reported = await report.ReadAsync(new(admin.BranchId, today, today, "abertura", "concluida", "Corretiva", technician.User.Id), false, ct);
        Assert.Equal(asset, Assert.Single(reported.Rows, row => row.Id == order).AssetId);
        await Assert.ThrowsAsync<Tonni.Application.InvalidData>(() => service.SaveOccurrenceAsync(id,
            input with { AssetId = Guid.NewGuid(), Version = returned.Occurrence.Version }, ct));
        await Assert.ThrowsAsync<Tonni.Application.InvalidData>(() => service.ResolveAsync(id, returned.Occurrence.Version, "Sem nova ordem", ct));
        Assert.Equal(id, await work.OccurrenceForOrderAsync(order, ct));
        Assert.Equal(closed.Order.Closed, (await work.GetAsync(order, false, ct)).Order.Closed);
        Assert.Equal(order, (await finance.GetAsync(charge, ct)).Header.OrderId);
        Assert.Equal(site, (await finance.SecuritySourceAsync(new(order, null), ct)).SiteId);
        var firstReturn = Assert.Single(await service.HistoryAsync(id, ct), row => row.Action == "Ocorrência reaberta");
        Assert.Equal((order, before.Resolved, before.Due), (firstReturn.PreviousOrderId!.Value, firstReturn.PreviousResolution, firstReturn.PreviousDeadline));

        var retryOrder = Assert.IsType<Guid>(await service.TriageAsync(id, await TriageAsync(), ct));
        Assert.NotEqual(order, retryOrder);
        var timeline = await analytics.HistoryAsync(site, system, today, today, 0, 25, ct);
        Assert.Equal(order, Assert.Single(timeline, row => row.Action == "Ocorrência reaberta").OrderId);
        Assert.Equal(retryOrder, timeline.First(row => row.Action == "Ocorrência encaminhada").OrderId);
        await FinishOrderAsync(retryOrder);
        var secondVersion = (await service.OccurrenceAsync(id, ct)).Occurrence.Version;
        await service.ResolveAsync(id, secondVersion, "Nova visita finalizada", ct);
        await service.ReopenAsync(id, secondVersion + 1, "Reincidência fictícia", ct);
        await service.ReopenAsync(id, before.Version, "Voltou a falhar", ct);
        Assert.Equal(2, await db.SecurityReopenings.CountAsync(row => row.OccurrenceId == id, ct));

        var daily = Assert.Single(await analytics.PerformanceAsync(admin.BranchId, site, technician.User.Id, "Falha de imagem", today, today, false, ct));
        Assert.Equal((0, 1), (daily.Occurrences, daily.Reopened));
        var period = Assert.Single(await analytics.PerformanceAsync(admin.BranchId, site, technician.User.Id, null, original, today, true, ct));
        Assert.Equal((1, 1, 1), (period.Occurrences, period.Open, period.Reopened));
        Assert.Equal(1, period.Visits);
        var earlier = Assert.Single(await analytics.PerformanceAsync(admin.BranchId, site, technician.User.Id, null, original, original, false, ct));
        Assert.Equal((1, 0), (earlier.Occurrences, earlier.Reopened));
        Assert.Empty(await analytics.PerformanceAsync(admin.BranchId, site, technician.User.Id, "Alarme", today, today, false, ct));

        var remoteCase = await service.SaveOccurrenceAsync(null, input with { Category = "Alarme", Occurred = now }, ct);
        await service.ResolveAsync(remoteCase, 1, "Verificação remota inicial", ct);
        await service.ReopenAsync(remoteCase, 2, "Alarme voltou", ct);
        Assert.False((await service.OccurrenceAsync(remoteCase, ct)).RequiresNewOrder);
        await service.ResolveAsync(remoteCase, 3, "Verificação remota concluída", ct);

        var outside = await db.Memberships.IgnoreQueryFilters()
            .FirstAsync(row => row.AccountId == admin.User.Id && row.Active && row.BranchId != admin.BranchId, ct);
        var other = await SignIn(db, "admin", outside.CompanyId, outside.BranchId);
        var outsideAudit = new AccessService(db, other);
        var outsideService = new SecurityOperations(db, other, outsideAudit, new(db, other, outsideAudit, product), product);
        await Assert.ThrowsAsync<MissingRecord>(() => outsideService.ReopenAsync(id, secondVersion + 1, "Outra filial", ct));
        await tx.RollbackAsync(ct);

        async Task<TriageInput> TriageAsync() =>
            new(technician.User.Id, "Normal", now.AddDays(3), true, "Encaminhamento fictício", (await service.OccurrenceAsync(id, ct)).Occurrence.Version);

        async Task<WorkView> FinishOrderAsync(Guid orderId)
        {
            var view = await work.GetAsync(orderId, false, ct);
            while (view.Next is { } stage)
            {
                var result = await work.AdvanceAsync(orderId, new(Guid.NewGuid(), view.Order.Version, stage.Key, Values(product.Slug, stage)), false, ct);
                Assert.True(result.Step > view.Order.Step);
                view = await work.GetAsync(orderId, false, ct);
            }
            Assert.NotNull(view.Order.Closed);
            return view;
        }
    }
}
