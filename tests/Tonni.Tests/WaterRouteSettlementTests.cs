using System.Data;
using System.Text;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using SkiaSharp;
using Tonni.Application;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task WaterRouteReconciliationPreservesItsRevisionAfterReopeningAndRestrictsAnotherBranch()
    {
        var product = Products.Find("agua-e-gas")!;
        await using var db = Open(product.Slug);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var access = await SignIn(db, "admin");
        var audit = new AccessService(db, access);
        var work = new WorkService(db, access, audit, product);
        var protection = new EphemeralDataProtectionProvider();
        var account = new WorkshopCompanyAccount(db, access, audit, new(null, 0, false), product);
        using var logo = new MemoryStream(WaterLogoImage(SKColors.DarkCyan, SKEncodedImageFormat.Png));
        await account.SaveLogoAsync((await account.ReadAsync(ct)).LogoVersion, new("marca.png", logo, logo.Length), ct);
        var brand = (await account.ReadAsync(ct)).LogoVersion;
        using var http = new HttpClient();
        WaterDeliveryRouting Routing(Access actor, AccessService security, WorkService operations) =>
            new(db, product, actor, security, operations, new(db, actor, security, product, protection), new(http, actor, product, null));
        var routes = Routing(access, audit, work);
        var settlements = new WaterRouteSettlements(db, access, audit, routes);
        var day = WaterPricing.Today;
        var label = "QA-CONC-" + Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();
        await new CatalogService(db, access, audit, product).CreateAsync(new(label, "Galão fictício " + label, null, 8, 18m), ct);
        var client = await new CompanyService(db, access, audit).AddClientAsync(
            new(label, null, "Rua fictícia, 18 · Belo Horizonte/MG", "Pessoa fictícia", "expedicao@tonni.test"), ct);
        var order = await work.CreateAsync(new(label, client, access.User.Id, day), ct);
        async Task Advance(string stage, Dictionary<string, string?> values)
        {
            var current = await work.GetAsync(order, false, ct);
            Assert.Equal(stage, current.Next?.Key);
            await work.AdvanceAsync(order, new(Guid.NewGuid(), current.Order.Version, stage, values), false, ct);
        }
        await Advance("produtos", new() { ["produto"] = label, ["preco"] = "0", ["disponivel"] = "0" });
        await Advance("pedidos", new() { ["quantidade"] = "2", ["taxa"] = "5" });
        await Advance("separacao", new() { ["quantidade"] = "2", ["separador"] = "Pessoa fictícia" });
        var number = (await work.GetAsync(order, false, ct)).Order.Number;
        var route = await routes.SaveAsync(null, new(Guid.NewGuid(), day, access.User.Id, label, number + " | 10:00-11:00", "12,5"), ct);
        var input = new WaterSettlementInput(Guid.NewGuid(), day, "0", "20", "0", "0", "21", null);
        Assert.False((await settlements.ViewAsync(route, null, ct)).MayClose);
        var dispatch = await routes.PreviewDispatchAsync(route, 1, ct);
        await routes.DispatchAsync(route, 1, dispatch.Token, ct);
        await Assert.ThrowsAsync<InvalidData>(() => routes.CompleteAsync(route, 2, ct));
        await Advance("rotas", new() { ["parada"] = "1", ["endereco"] = "Rua fictícia, 18 · Belo Horizonte/MG" });
        await Advance("entregas", new() { ["entregue"] = "2", ["cascos"] = "0", ["recebedor"] = "Pessoa fictícia" });
        await routes.CompleteAsync(route, 2, ct);
        Assert.Equal(1, (await settlements.ViewAsync(route, null, ct)).Live!.PendingBilling);
        await Advance("receber", new() { ["valor"] = "20", ["meio"] = "Pix" });
        await Advance("fechamento", new() { ["saldo"] = "Conferência fictícia", ["conferido"] = "true" });
        var closed = await work.GetAsync(order, false, ct);
        Assert.Equal(brand, closed.Order.WaterBrandVersion);
        var stageDocuments = new StageDocuments(db, work, new(db, access, audit, product), access, audit, product);
        var archivedPdfs = new Dictionary<Guid, byte[]>();
        foreach (var (stage, key) in new[] { ("entregas", "comprovante-entrega"), ("fechamento", "relatorio-fechamento") })
        {
            var source = Assert.Single(closed.History, row => row.Stage == stage && !row.Held);
            var document = await stageDocuments.IssueAsync(order, new(key, source.Id), ct);
            var file = await stageDocuments.DownloadAsync(order, document.Id, ct);
            Assert.Contains("/Subtype /Image", Encoding.Latin1.GetString(file.Content));
            archivedPdfs.Add(document.Id, file.Content);
        }

        var difference = input with { Pix = "19" };
        var incomplete = await settlements.PreviewAsync(route, difference, ct);
        Assert.False(incomplete.CanConfirm);
        Assert.Equal(-1m, Assert.Single(incomplete.Report.Methods, item => item.Method == "Pix").Difference);
        await Assert.ThrowsAsync<InvalidData>(() => settlements.CloseAsync(route, difference, incomplete.Fingerprint, ct));
        var preview = await settlements.PreviewAsync(route, input, ct);
        Assert.True(preview.CanConfirm);
        Assert.Equal(41m, preview.Report.Delivered);
        Assert.Equal(20m, preview.Report.Received);
        Assert.Equal(21m, preview.Report.Outstanding);
        var delivered = Assert.Single(preview.Report.Orders);
        Assert.Equal(order, delivered.Id);
        Assert.NotNull(delivered.ReceivableId);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => settlements.CloseAsync(route, input, incomplete.Fingerprint, ct));
        var revision = await settlements.CloseAsync(route, input, preview.Fingerprint, ct);
        Assert.Equal(1, revision);
        Assert.Equal(revision, await settlements.CloseAsync(route, input, preview.Fingerprint, ct));
        var stored = await settlements.ExportAsync(route, revision, ct);
        Assert.Equal(21m, Assert.Single(stored.Report.Methods, item => item.Method == "A prazo").Declared);
        Assert.Equal(20m, Assert.Single(stored.Report.Movements).Amount);
        Assert.Equal(brand, stored.WaterBrandVersion);
        Assert.Equal(brand, await db.WorkshopReceiptPayments.Where(row => row.ReceivableId == delivered.ReceivableId)
            .Select(row => row.WaterBrandVersion).SingleAsync(ct));
        await account.RemoveLogoAsync(brand, ct);
        var archivedBrand = await settlements.ClosingBrandAsync(stored, ct);
        Assert.NotNull(archivedBrand?.Logo);
        foreach (var (id, content) in archivedPdfs)
            Assert.Equal(content, (await stageDocuments.DownloadAsync(order, id, ct)).Content);

        await settlements.ReopenAsync(route, revision, "Nova conferência fictícia", ct);
        var reopened = await settlements.ViewAsync(route, null, ct);
        Assert.True(reopened.MayClose);
        Assert.NotNull(Assert.Single(reopened.History).ReopenedAt);
        var previous = await settlements.ExportAsync(route, revision, ct);
        Assert.Equal(stored.Report.Outstanding, previous.Report.Outstanding);
        Assert.Equal(2, (await settlements.PreviewAsync(route, input with { Operation = Guid.NewGuid() }, ct)).Revision);

        var other = access.Units.First(unit => unit.CompanyId == access.CompanyId && unit.Active && unit.BranchId != access.BranchId);
        var otherAccess = await SignIn(db, "admin", other.CompanyId, other.BranchId);
        var otherAudit = new AccessService(db, otherAccess);
        var otherRoutes = Routing(otherAccess, otherAudit, new(db, otherAccess, otherAudit, product));
        var otherSettlements = new WaterRouteSettlements(db, otherAccess, otherAudit, otherRoutes);
        await Assert.ThrowsAsync<MissingRecord>(() => otherSettlements.ViewAsync(route, null, ct));
        await Assert.ThrowsAsync<MissingRecord>(() => otherSettlements.ExportAsync(route, revision, ct));
    }
}
