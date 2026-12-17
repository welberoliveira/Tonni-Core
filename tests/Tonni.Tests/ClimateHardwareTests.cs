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
    public async Task ClimateHardwareKeepsStockPricesAndScopedDeliveryThroughTheOrder()
    {
        var config = Environment.GetEnvironmentVariable("TONNI_TEST_BILLING_DATABASE")
            ?? throw new InvalidOperationException("Configure o MySQL local para o teste de faturamento.");
        await using var db = new TonniDb((DbContextOptions<TonniDb>)TonniDb.UseTonniMySql(new DbContextOptionsBuilder<TonniDb>(), config).Options,
            Products.Find("climatizacao")!);
        var ct = CancellationToken.None;
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        var admin = await SignIn(db, "admin");
        var shop = new ClimateHardwareOrders(db, admin, new(db, admin));
        var merchant = new ClimateHardwareFulfillment(db);
        var marker = "QA-PL-" + Guid.NewGuid().ToString("N")[..8];
        var first = await merchant.PublishAsync(new(marker + "-A", "Placa fictícia A", "", 125.50m, 3, true, 0), "Equipe teste", ct);
        var second = await merchant.PublishAsync(new(marker + "-B", "Placa fictícia B", "", 212.75m, 1, false, 0), "Equipe teste", ct);
        Assert.Equal(first.Id, Assert.Single((await shop.CatalogAsync(marker, 1, ct)).Rows).Id);
        var address = new ClimateHardwareAddress("Recepção fictícia", "30110-000", "Rua de teste", "20", "", "Centro", "Belo Horizonte", "mg");
        var input = new ClimateHardwareInput(Guid.NewGuid(), 0, address, [new(first.Id, 2, first.Amount)]);
        await Assert.ThrowsAsync<InvalidData>(() => shop.SaveAsync(null, input with { Address = address with { PostalCode = "abc" } }, ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => shop.SaveAsync(null, input with { Items = [new(second.Id, 1, second.Amount)] }, ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => shop.SaveAsync(null, input with { Items = [new(first.Id, 2, 1m)] }, ct));
        var id = await shop.SaveAsync(null, input, ct);
        Assert.Equal(id, await shop.SaveAsync(null, input, ct));
        Assert.Equal(1, (await merchant.OffersAsync(ct)).Single(offer => offer.Id == first.Id).Available);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => shop.SaveAsync(null, input with { Operation = Guid.NewGuid() }, ct));
        var initial = await shop.GetAsync(id, ct);
        Assert.Equal(("Aguardando pagamento", 251m, "30110000", "MG"), (initial.Situation, initial.Total, initial.Address.PostalCode, initial.Address.State));
        Assert.Matches("^[A-Z]{2}[0-9]{3}$", initial.Code);
        Assert.Equal(id, Assert.Single((await shop.ListAsync(initial.Code, ClimateHardwareOrders.Pending, 1, 10, ct)).Rows).Id);

        var sibling = admin.Units.First(unit => unit.Administrator && unit.BranchId != admin.BranchId);
        var other = await SignIn(db, "admin", sibling.CompanyId, sibling.BranchId);
        var outside = new ClimateHardwareOrders(db, other, new(db, other));
        Assert.Empty((await outside.ListAsync(marker, null, 1, 25, ct)).Rows);
        await Assert.ThrowsAsync<MissingRecord>(() => outside.GetAsync(id, ct));
        var technician = await SignIn(db, "tecnico", admin.CompanyId, admin.BranchId);
        var restricted = new ClimateHardwareOrders(db, technician, new(db, technician));
        await Assert.ThrowsAsync<AccessDenied>(() => restricted.GetAsync(id, ct));

        await SignIn(db, "admin", admin.CompanyId, admin.BranchId);
        var offer = (await merchant.OffersAsync(ct)).Single(item => item.Id == first.Id);
        await merchant.PublishAsync(new(offer.Sku, "Placa com nome novo", "", 132m, offer.Available, true, offer.Version), "Equipe teste", ct);
        var revisions = await merchant.HistoryAsync(first.Id, ct);
        Assert.Equal(new[] { 132m, 125.50m }, revisions.Select(revision => revision.Amount));
        Assert.All(revisions, revision => Assert.Equal("Equipe teste", revision.Actor));
        Assert.Equal(251m, (await shop.GetAsync(id, ct)).Total);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => shop.SaveAsync(id, input with { Version = initial.Version }, ct));
        await shop.SaveAsync(id, input with { Version = initial.Version, Items = [new(first.Id, 1, 132m)] }, ct);
        var edited = await shop.GetAsync(id, ct);
        Assert.Equal(132m, edited.Total);
        Assert.Equal(2, (await merchant.OffersAsync(ct)).Single(item => item.Id == first.Id).Available);
        Assert.Equal(2, await db.ClimateHardwareLines.IgnoreQueryFilters().CountAsync(line => line.OrderId == id, ct));

        var shipment = new ClimateHardwareShipment("Transportadora fictícia", "TESTE-123", "https://example.invalid/rastrear");
        var payment = new ClimateHardwareSettlement(marker, 132m);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => merchant.ShipAsync(admin.CompanyId, admin.BranchId, id, edited.Version, shipment, "Equipe teste", ct));
        await Assert.ThrowsAsync<InvalidData>(() => merchant.ConfirmAsync(admin.CompanyId, admin.BranchId, id, edited.Version, payment with { Amount = 1m }, "Equipe teste", ct));
        var paid = await merchant.ConfirmAsync(admin.CompanyId, admin.BranchId, id, edited.Version, payment, "Equipe teste", ct);
        Assert.Equal(paid, await merchant.ConfirmAsync(admin.CompanyId, admin.BranchId, id, edited.Version, payment, "Equipe teste", ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => shop.CancelAsync(id, paid, ct));
        var shipped = await merchant.ShipAsync(admin.CompanyId, admin.BranchId, id, paid, shipment, "Equipe teste", ct);
        var delivered = await merchant.DeliverAsync(admin.CompanyId, admin.BranchId, id, shipped, "Equipe teste", ct);
        var view = await shop.GetAsync(id, ct);
        Assert.Equal(("Entregue", "TESTE-123", delivered), (view.Situation, view.Tracking, view.Version));
        Assert.Equal(5, view.History.Count);
        Assert.Equal("Equipe Tonni", view.History.First().Author);
        Assert.Equal(id, Assert.Single((await shop.ListAsync("TESTE-123", ClimateHardwareOrders.Delivered, 1, 10, ct)).Rows).Id);

        var cancelled = await shop.SaveAsync(null, input with { Operation = Guid.NewGuid(), Items = [new(first.Id, 2, 132m)] }, ct);
        await shop.CancelAsync(cancelled, 1, ct);
        await shop.CancelAsync(cancelled, 1, ct);
        Assert.Equal("Cancelado", (await shop.GetAsync(cancelled, ct)).Situation);
        Assert.Equal(2, (await merchant.OffersAsync(ct)).Single(item => item.Id == first.Id).Available);
        await tx.RollbackAsync(ct);
    }
}
