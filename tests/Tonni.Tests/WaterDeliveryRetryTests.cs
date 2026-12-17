using System.Data;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task WaterDeliveryRetryKeepsTheOriginalOrderAndSettlesOnlyTheSuccessfulRoute()
    {
        var product = Products.Find("agua-e-gas")!;
        await using var db = Open(product.Slug);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var driver = await SignIn(db, "tecnico");
        var admin = await SignIn(db, "admin", driver.CompanyId, driver.BranchId);
        var audit = new AccessService(db, admin);
        var work = new WorkService(db, admin, audit, product);
        var driverWork = new WorkService(db, driver, new(db, driver), product);
        var protection = new EphemeralDataProtectionProvider();
        using var http = new HttpClient();
        WaterDeliveryRouting Routing(Access actor, WorkService operations) => new(db, product, actor, new(db, actor), operations,
            new(db, actor, new(db, actor), product, protection), new(http, actor, product, null));
        var routes = Routing(admin, work);
        var driverRoutes = Routing(driver, driverWork);
        var settlements = new WaterRouteSettlements(db, admin, audit, routes);
        var day = WaterPricing.Today;
        var label = "QA-TENT-" + Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();
        await new CatalogService(db, admin, audit, product).CreateAsync(new(label, "Galão de teste " + label, null, 8, 18m), ct);
        var client = await new CompanyService(db, admin, audit).AddClientAsync(
            new(label, null, "Rua fictícia, 18 · Belo Horizonte/MG", "Cliente fictício", "tentativa@example.invalid"), ct);
        var order = await work.CreateAsync(new(label, client, admin.User.Id, day), ct);
        async Task Advance(string stage, Dictionary<string, string?> values)
        {
            var view = await work.GetAsync(order, false, ct);
            Assert.Equal(stage, view.Next?.Key);
            await work.AdvanceAsync(order, new(Guid.NewGuid(), view.Order.Version, stage, values), false, ct);
        }
        await Advance("produtos", new() { ["produto"] = label, ["preco"] = "0", ["disponivel"] = "0" });
        await Advance("pedidos", new() { ["quantidade"] = "2", ["taxa"] = "5" });
        await Advance("separacao", new() { ["quantidade"] = "2", ["separador"] = "Pessoa fictícia" });
        var number = (await work.GetAsync(order, false, ct)).Order.Number;
        WaterRouteInput Schedule(Guid courier) => new(Guid.NewGuid(), day, courier, label, number + " | 10:00-11:00", "8");
        async Task Dispatch(Guid route)
        {
            var preview = await routes.PreviewDispatchAsync(route, 1, ct);
            await routes.DispatchAsync(route, 1, preview.Token, ct);
        }

        var original = await routes.SaveAsync(null, Schedule(driver.User.Id), ct);
        var firstStop = Assert.Single((await routes.DetailAsync(original, ct)).Stops);
        await Assert.ThrowsAsync<InvalidData>(() => routes.RegisterFailureAsync(original, firstStop.Id,
            new(Guid.NewGuid(), 1, firstStop.OrderVersion, "Cliente ausente"), ct));
        await Dispatch(original);
        firstStop = Assert.Single((await driverRoutes.DetailAsync(original, ct)).Stops);
        var firstFailure = new WaterDeliveryFailureInput(Guid.NewGuid(), 2, firstStop.OrderVersion, "Cliente ausente");
        await Assert.ThrowsAsync<InvalidData>(() => driverRoutes.RegisterFailureAsync(original, firstStop.Id, firstFailure with { Reason = " " }, ct));
        await driverRoutes.RegisterFailureAsync(original, firstStop.Id, firstFailure, ct);
        await driverRoutes.RegisterFailureAsync(original, firstStop.Id, firstFailure, ct);
        Assert.Equal(1, await db.Audit.CountAsync(row => row.Action == "agua.rota_nao_entregue" && row.EntityId == firstStop.Id, ct));
        await routes.CompleteAsync(original, 3, ct);

        Assert.False((await work.GetAsync(order, false, ct)).CanAdvance);
        Assert.DoesNotContain(await driverWork.FieldQueueAsync(ct), row => row.Order.Id == order);
        Assert.Contains((await work.WaterSeparationQueueAsync(WaterDeliveryRouting.RetryWaiting, number, 1, ct)).Items,
            row => row.Order.Id == order && row.LastFailure?.StopId == firstStop.Id);
        Assert.Equal(order, (await routes.RetryChoiceAsync(firstStop.Id, ct)).Order.Id);
        Assert.Equal(WaterInventory.Separation, Assert.Single(await db.WaterMovements.Where(row => row.OrderId == order).ToArrayAsync(ct)).Kind);
        Assert.False(await db.WaterVesselMovements.AnyAsync(row => row.OrderId == order, ct));
        Assert.False(await db.WorkshopReceivables.AnyAsync(row => row.OrderId == order, ct));

        var second = await routes.SaveAsync(null, Schedule(admin.User.Id), ct);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => routes.RetryChoiceAsync(firstStop.Id, ct));
        await Assert.ThrowsAsync<InvalidData>(() => routes.SaveAsync(null, Schedule(admin.User.Id), ct));
        await Dispatch(second);
        Assert.Equal("Cliente ausente", Assert.Single((await driverRoutes.DetailAsync(original, ct)).Stops).FailureReason);
        await Advance("rotas", new() { ["parada"] = "1" });
        var secondStop = Assert.Single((await routes.DetailAsync(second, ct)).Stops);
        var delivery = new WorkAction(Guid.NewGuid(), secondStop.OrderVersion, "entregas",
            new() { ["entregue"] = "2", ["cascos"] = "0", ["recebedor"] = "Pessoa fictícia" });
        var secondFailure = new WaterDeliveryFailureInput(Guid.NewGuid(), 2, secondStop.OrderVersion, "Endereço fechado");
        await Assert.ThrowsAsync<MissingRecord>(() => driverRoutes.RegisterFailureAsync(second, secondStop.Id, secondFailure, ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => routes.RegisterFailureAsync(second, secondStop.Id,
            secondFailure with { Operation = firstFailure.Operation }, ct));
        await routes.RegisterFailureAsync(second, secondStop.Id, secondFailure, ct);
        await routes.CompleteAsync(second, 3, ct);
        var waiting = await work.GetAsync(order, false, ct);
        Assert.Equal("entregas", waiting.Next?.Key);
        Assert.False(waiting.CanAdvance);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => work.AdvanceAsync(order, delivery, true, ct));
        await Assert.ThrowsAsync<InvalidData>(() => work.AdvanceAsync(order, delivery with { Version = waiting.Order.Version }, true, ct));
        Assert.Equal(order, (await routes.RetryChoiceAsync(secondStop.Id, ct)).Order.Id);

        var third = await routes.SaveAsync(null, Schedule(admin.User.Id), ct);
        Assert.False((await work.GetAsync(order, false, ct)).CanAdvance);
        await Dispatch(third);
        var ready = await work.GetAsync(order, false, ct);
        Assert.True(ready.CanAdvance);
        Assert.True(ready.Order.Version > waiting.Order.Version);
        var success = delivery with { OperationId = Guid.NewGuid(), Version = ready.Order.Version };
        await work.AdvanceAsync(order, success, true, ct);
        Assert.True((await work.AdvanceAsync(order, success, true, ct)).Repeated);
        await routes.CompleteAsync(third, 2, ct);
        await Advance("receber", new() { ["valor"] = "41", ["meio"] = "Pix" });
        Assert.Equal(1, await db.WaterMovements.CountAsync(row => row.OrderId == order && row.Kind == WaterInventory.Separation, ct));
        Assert.Equal(1, await db.WaterMovements.CountAsync(row => row.OrderId == order && row.Kind == WaterInventory.Delivery, ct));
        Assert.Equal(41m, (await db.WorkshopReceivables.SingleAsync(row => row.OrderId == order, ct)).Amount);
        foreach (var failedRoute in new[] { original, second })
        {
            var stopped = Assert.Single((await routes.DetailAsync(failedRoute, ct)).Stops);
            Assert.False(stopped.Delivered);
            Assert.False(stopped.CanRetry);
            Assert.NotNull(stopped.FailedAt);
            var report = (await settlements.ViewAsync(failedRoute, null, ct)).Live!;
            Assert.Empty(report.Orders);
            Assert.Equal(0m, report.Received);
        }
        Assert.Equal(41m, (await settlements.ViewAsync(third, null, ct)).Live!.Received);
        var otherBranch = admin.Units.First(row => row.CompanyId == admin.CompanyId && row.BranchId != admin.BranchId && row.Active);
        var other = await SignIn(db, "admin", admin.CompanyId, otherBranch.BranchId);
        var otherRoutes = Routing(other, new(db, other, new(db, other), product));
        await Assert.ThrowsAsync<MissingRecord>(() => otherRoutes.RetryChoiceAsync(secondStop.Id, ct));
        await Assert.ThrowsAsync<MissingRecord>(() => otherRoutes.RegisterFailureAsync(second, secondStop.Id, secondFailure, ct));
    }
}
