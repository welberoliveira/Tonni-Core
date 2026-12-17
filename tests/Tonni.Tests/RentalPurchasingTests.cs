using System.Data;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task RentalPurchaseIndicatorsRespectSearchSupplierPeriodAndOrderTransitions()
    {
        var product = Products.Find("locacao")!;
        await using var db = Open(product.Slug);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var original = await SignIn(db, "admin");
        var sibling = original.Units.First(unit => unit.CompanyId == original.CompanyId && unit.BranchId != original.BranchId && unit.Active);
        var marker = "QA-OC-" + Guid.NewGuid().ToString("N")[..8];
        var today = WorkshopPayables.Today;
        var day = today.AddDays(-2);
        RentalPurchaseInput Input(Guid supplierId, DateOnly issuedOn) => new(Guid.NewGuid(), 0, supplierId, issuedOn, today.AddDays(7), null,
            [new(marker + " item fictício", 2, 25m, false)]);

        var other = await SignIn(db, "admin", sibling.CompanyId, sibling.BranchId);
        var otherAudit = new AccessService(db, other);
        var otherSuppliers = new WorkshopSuppliers(db, other, otherAudit, product);
        var otherPurchasing = new RentalPurchasing(db, other, otherAudit, product);
        var outside = await otherSuppliers.SaveAsync(null, new("Fornecedor fictício da filial irmã"), ct);
        var outsideOrder = await otherPurchasing.SaveAsync(null, Input(outside, day), ct);
        await otherPurchasing.ConfirmAsync(outsideOrder, 1, ct);
        Assert.Equal(new RentalPurchaseCounts(1, 0, 1, 0), (await otherPurchasing.DirectoryAsync(marker, null, null, day, day, 1, 25, ct)).Counts);

        var access = await SignIn(db, "admin", original.CompanyId, original.BranchId);
        var audit = new AccessService(db, access);
        var suppliers = new WorkshopSuppliers(db, access, audit, product);
        var purchasing = new RentalPurchasing(db, access, audit, product);
        var supplier = await suppliers.SaveAsync(null, new("Loja fictícia do recorte"), ct);
        var otherSupplier = await suppliers.SaveAsync(null, new("Loja fictícia adicional"), ct);
        Task<Guid> Order() => purchasing.SaveAsync(null, Input(supplier, day), ct);
        var draft = await Order();
        var pending = await Order();
        var partial = await Order();
        var received = await Order();
        var closed = await Order();
        var cancelled = await Order();
        await purchasing.SaveAsync(null, Input(supplier, today), ct);
        await purchasing.SaveAsync(null, Input(otherSupplier, day), ct);
        await purchasing.SaveAsync(null, Input(supplier, day) with { Items = [new("Outro item fictício", 2, 25m, false)] }, ct);

        async Task Receive(Guid id, int quantity)
        {
            var snapshot = await purchasing.GetAsync(id, ct);
            var line = Assert.Single(snapshot.Items).Id;
            await purchasing.ReceiveAsync(id, line, new(Guid.NewGuid(), snapshot.Purchase.Version, today, quantity, null, []), ct);
        }

        async Task Stop(Guid id)
        {
            var snapshot = await purchasing.GetAsync(id, ct);
            await purchasing.StopAsync(id, snapshot.Purchase.Version, "Encerramento fictício", ct);
        }

        Task<RentalPurchaseDirectory> Directory(string? status = null, int page = 1, int size = 25) =>
            purchasing.DirectoryAsync(marker, status, supplier, day, day, page, size, ct);

        Assert.Equal(new RentalPurchaseCounts(6, 6, 0, 0), (await Directory()).Counts);
        foreach (var id in new[] { pending, partial, received, closed }) await purchasing.ConfirmAsync(id, 1, ct);
        await Receive(partial, 1);
        await Receive(received, 2);
        await Receive(closed, 1);
        await Stop(closed);
        await Stop(cancelled);

        var counts = new RentalPurchaseCounts(6, 1, 2, 2);
        Assert.Equal(counts, (await Directory()).Counts);
        Assert.Equal(draft, Assert.Single((await Directory(RentalPurchasing.Draft)).Items).Id);
        Assert.Equal(cancelled, Assert.Single((await Directory(RentalPurchasing.Cancelled)).Items).Id);
        Assert.Equal(received, Assert.Single((await Directory(RentalPurchasing.Received)).Items).Id);
        var open = await Directory(RentalPurchasing.OpenStatus);
        Assert.Equal(new[] { partial, pending }, open.Items.Select(item => item.Id));
        Assert.Equal(counts, open.Counts);
        var firstPage = await Directory(RentalPurchasing.ReceivedStatus, size: 1);
        Assert.Equal(counts, firstPage.Counts);
        Assert.True(firstPage.More);
        Assert.Equal(closed, Assert.Single(firstPage.Items).Id);
        var secondPage = await Directory(RentalPurchasing.ReceivedStatus, page: 2, size: 1);
        Assert.False(secondPage.More);
        Assert.Equal(received, Assert.Single(secondPage.Items).Id);
        Assert.Equal(new[] { closed, received }, (await purchasing.ListAsync(marker, RentalPurchasing.ReceivedStatus, supplier, day, day, 1, 25, ct))
            .Select(item => item.Id));
        Assert.Equal(new RentalPurchaseCounts(0, 0, 0, 0), (await purchasing.DirectoryAsync(marker, null, outside, day, day, 1, 25, ct)).Counts);
        Assert.Equal(new RentalPurchaseCounts(8, 3, 2, 2), (await purchasing.DirectoryAsync(marker, null, null, day, today, 1, 25, ct)).Counts);
        await Assert.ThrowsAsync<InvalidData>(() => Directory("Situação fictícia"));
        await Assert.ThrowsAsync<InvalidData>(() => purchasing.DirectoryAsync(marker, null, supplier, today, day, 1, 25, ct));

        await purchasing.ConfirmAsync(draft, 1, ct);
        Assert.Equal(new RentalPurchaseCounts(6, 0, 3, 2), (await Directory()).Counts);
        await Stop(pending);
        await Receive(draft, 2);
        await Stop(partial);
        Assert.Equal(new RentalPurchaseCounts(6, 0, 0, 4), (await Directory()).Counts);
        Assert.Empty((await Directory(RentalPurchasing.OpenStatus)).Items);
        Assert.True(await db.Audit.AnyAsync(row => row.BranchId == access.BranchId && row.Action == "locacao.compras_consultar", ct));
    }

    [Fact]
    public async Task RentalSupplierIndicatorsTrackDistinctSuppliersWithOpenPurchasesInTheSearchAndBranch()
    {
        var product = Products.Find("locacao")!;
        await using var db = Open(product.Slug);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var initial = await SignIn(db, "admin");
        var marker = "QA-FORN-" + Guid.NewGuid().ToString("N")[..8];
        var day = WorkshopPayables.Today;
        RentalPurchaseInput Buy(Guid supplier) => new(Guid.NewGuid(), 0, supplier, day, day.AddDays(7), marker,
            [new("Item fictício", 2, 25m, false)]);

        var sibling = initial.Units.First(unit => unit.CompanyId == initial.CompanyId && unit.BranchId != initial.BranchId && unit.Active);
        var other = await SignIn(db, "admin", sibling.CompanyId, sibling.BranchId);
        var otherAudit = new AccessService(db, other);
        var otherSuppliers = new WorkshopSuppliers(db, other, otherAudit, product);
        var otherPurchasing = new RentalPurchasing(db, other, otherAudit, product);
        var outside = await otherSuppliers.SaveAsync(null, new(marker + " de outra filial"), ct);
        var outsideOrder = await otherPurchasing.SaveAsync(null, Buy(outside), ct);
        await otherPurchasing.ConfirmAsync(outsideOrder, 1, ct);
        Assert.Equal(new RentalSupplierCounts(1, 1, 0, 1), (await otherSuppliers.RentalDirectoryAsync(marker, null, 1, 25, ct)).Counts);

        var access = await SignIn(db, "admin", initial.CompanyId, initial.BranchId);
        var audit = new AccessService(db, access);
        var suppliers = new WorkshopSuppliers(db, access, audit, product);
        var purchasing = new RentalPurchasing(db, access, audit, product);
        var primary = await suppliers.SaveAsync(null, new(marker + " A", "12.345.678/0001-90"), ct);
        var secondary = await suppliers.SaveAsync(null, new(marker + " B"), ct);
        var archived = await suppliers.SaveAsync(null, new("Fornecedor inativo fictício", Category: marker), ct);
        await suppliers.SetActiveAsync(archived, false, 1, ct);
        var first = await purchasing.SaveAsync(null, Buy(primary), ct);
        var second = await purchasing.SaveAsync(null, Buy(primary), ct);
        var third = await purchasing.SaveAsync(null, Buy(secondary), ct);
        Task<RentalSupplierDirectory> Directory(string? status, int page = 1, int size = 25) =>
            suppliers.RentalDirectoryAsync(marker, status, page, size, ct);
        Task<IReadOnlyList<RentalPurchaseSummary>> OpenBuys(Guid id) =>
            purchasing.ListAsync(null, RentalPurchasing.OpenStatus, id, null, null, 1, 25, ct);

        Assert.Equal(new RentalSupplierCounts(3, 2, 1, 0), (await Directory(null)).Counts);
        Assert.Equal(archived, Assert.Single((await Directory(WorkshopSuppliers.Inactive)).Items).Id);
        Assert.Empty((await Directory(WorkshopSuppliers.WithOpenPurchase)).Items);
        Assert.Equal(primary, Assert.Single((await suppliers.RentalDirectoryAsync("12.345.678/0001-90", null, 1, 25, ct)).Items).Id);
        Assert.Contains((await suppliers.RentalDirectoryAsync("12.345", null, 1, 25, ct)).Items, supplier => supplier.Id == primary);
        Assert.Equal(new RentalSupplierCounts(0, 0, 0, 0), (await suppliers.RentalDirectoryAsync(marker + " sem resultado 12", null, 1, 25, ct)).Counts);

        await purchasing.ConfirmAsync(first, 1, ct);
        await purchasing.ConfirmAsync(second, 1, ct);
        var open = await Directory(WorkshopSuppliers.WithOpenPurchase, size: 1);
        Assert.Equal(new RentalSupplierCounts(3, 2, 1, 1), open.Counts);
        Assert.Equal(primary, Assert.Single(open.Items).Id);
        Assert.False(open.More);
        Assert.Equal(2, (await OpenBuys(primary)).Count);
        Assert.True(await suppliers.HasOpenPurchaseAsync(primary, ct));
        Assert.False(await suppliers.HasOpenPurchaseAsync(outside, ct));
        Assert.True(await db.Audit.AnyAsync(row => row.EntityId == primary && row.Action == "locacao.fornecedor_compras_consultar", ct));
        Assert.True((await Directory(WorkshopSuppliers.All, size: 1)).More);
        Assert.False((await Directory(WorkshopSuppliers.All, page: 3, size: 1)).More);
        Assert.Single((await Directory(WorkshopSuppliers.All, page: 3, size: 1)).Items);

        var firstLine = Assert.Single((await purchasing.GetAsync(first, ct)).Items).Id;
        await purchasing.ReceiveAsync(first, firstLine, new(Guid.NewGuid(), 2, day, 1, null, []), ct);
        Assert.Contains(await OpenBuys(primary), row => row.Id == first && row.Status == RentalPurchasing.Partial);
        Assert.Equal(1, (await Directory(WorkshopSuppliers.All)).Counts.WithOpenPurchase);
        await purchasing.StopAsync(first, 3, "Encerramento parcial fictício", ct);
        Assert.Equal(second, Assert.Single(await OpenBuys(primary)).Id);
        var secondLine = Assert.Single((await purchasing.GetAsync(second, ct)).Items).Id;
        await purchasing.ReceiveAsync(second, secondLine, new(Guid.NewGuid(), 2, day, 2, null, []), ct);
        Assert.Equal(0, (await Directory(WorkshopSuppliers.WithOpenPurchase)).Counts.WithOpenPurchase);

        await purchasing.ConfirmAsync(third, 1, ct);
        Assert.Equal(secondary, Assert.Single((await Directory(WorkshopSuppliers.WithOpenPurchase)).Items).Id);
        await purchasing.StopAsync(third, 2, "Cancelamento fictício", ct);
        Assert.Empty((await Directory(WorkshopSuppliers.WithOpenPurchase)).Items);
        await suppliers.SetActiveAsync(archived, true, 2, ct);
        Assert.Equal(new RentalSupplierCounts(3, 3, 0, 0), (await Directory(WorkshopSuppliers.All)).Counts);
        Assert.Equal(3, (await suppliers.ListAsync(marker, false, 1, 25, ct)).Count);
        await Assert.ThrowsAsync<InvalidData>(() => Directory("situação inválida"));
    }

    [Fact]
    public async Task RentalPurchaseRegistersOnlyReceivedAssetsAndPaysOnlyTheConfirmedValue()
    {
        var product = Products.Find("locacao")!;
        await using var db = Open(product.Slug);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var access = await SignIn(db, "admin");
        var audit = new AccessService(db, access);
        var suppliers = new WorkshopSuppliers(db, access, audit, product);
        var purchasing = new RentalPurchasing(db, access, audit, product);
        var payable = new WorkshopPayables(db, access, audit, product);
        var cash = new WorkshopCash(db, access, audit, product);
        var availability = new RentalAvailability(db, access, product);
        var catalog = new CatalogService(db, access, audit, product);
        var today = WorkshopPayables.Today;
        var marker = "QA-COM-" + Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();
        var supplier = await suppliers.SaveAsync(null, new(marker + " fornecedor fictício"), ct);
        var input = new RentalPurchaseInput(Guid.NewGuid(), 0, supplier, today, today.AddDays(8), marker,
            [new("Gerador fictício", 2, 100m, true), new("Frete fictício", 1, 60m, false)]);
        Assert.Equal(260m, (await purchasing.PreviewDraftAsync(null, input, ct)).Total);
        Assert.Empty(await purchasing.ListAsync(marker, null, null, null, null, 1, 25, ct));
        var purchase = await purchasing.SaveAsync(null, input, ct);
        Assert.Equal(purchase, await purchasing.SaveAsync(null, input, ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => purchasing.SaveAsync(null, input with { Reference = "Outro pedido" }, ct));
        var draft = await purchasing.GetAsync(purchase, ct);
        var item = draft.Items[0].Id;
        await purchasing.SaveAsync(purchase, input with { Version = 1, DueOn = today.AddDays(9) }, ct);
        Assert.Equal(item, (await purchasing.GetAsync(purchase, ct)).Items[0].Id);
        await Assert.ThrowsAsync<InvalidData>(() => suppliers.SetActiveAsync(supplier, false, 1, ct));
        await purchasing.ConfirmAsync(purchase, 2, ct);
        await Assert.ThrowsAsync<InvalidData>(() => payable.PurchaseSourceAsync(purchase, ct));
        var assetCode = marker + "-A";
        var receive = new RentalPurchaseReceiptInput(Guid.NewGuid(), 3, today, 1, marker + " NF fictícia", [assetCode]);
        Assert.Equal(1, (await purchasing.PreviewReceiptAsync(purchase, item, receive, ct)).Remaining);
        Assert.Empty((await purchasing.GetAsync(purchase, ct)).Receipts);
        await Assert.ThrowsAsync<InvalidData>(() => purchasing.ReceiveAsync(purchase, item, receive with { Codes = [] }, ct));
        var result = await purchasing.ReceiveAsync(purchase, item, receive, ct);
        Assert.True((await purchasing.ReceiveAsync(purchase, item, receive, ct)).Repeated);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => purchasing.ReceiveAsync(purchase, item, receive with { ReceivedOn = today.AddDays(-1) }, ct));
        var partiallyReceived = await purchasing.GetAsync(purchase, ct);
        Assert.Equal(RentalPurchasing.Partial, partiallyReceived.Purchase.Status);
        Assert.Equal(100m, partiallyReceived.Purchase.ReceivedTotal);
        var asset = Assert.Single(Assert.Single(partiallyReceived.Receipts).Assets);
        Assert.Equal(assetCode, (await catalog.GetAsync(asset.Id, ct)).Code);
        Assert.Equal(1, (await availability.ReadAsync(new(null, assetCode, today.AddDays(1), today.AddDays(2)), ct)).Available);
        Assert.Equal(result.Id, (await purchasing.SourceForAssetAsync(asset.Id, ct))!.Receipt);
        await Assert.ThrowsAsync<InvalidData>(() => purchasing.PreviewReceiptAsync(purchase, item, receive with { Version = 4 }, ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => purchasing.ReceiveAsync(purchase, item, receive with { Operation = Guid.NewGuid(), Codes = [marker + "-STALE"] }, ct));

        var freight = partiallyReceived.Items[1].Id;
        await purchasing.ReceiveAsync(purchase, freight, new(Guid.NewGuid(), 4, today, 1, "Frete recebido", []), ct);
        await purchasing.StopAsync(purchase, 5, "Fornecedor confirmou a indisponibilidade da segunda unidade fictícia.", ct);
        var closed = await purchasing.GetAsync(purchase, ct);
        Assert.Equal(RentalPurchasing.ClosedPartial, closed.Purchase.Status);
        Assert.Equal(1, closed.Items[0].Pending);
        Assert.Equal(160m, closed.Purchase.ReceivedTotal);
        Assert.Single(closed.Receipts.SelectMany(row => row.Assets));
        var origin = await payable.PurchaseSourceAsync(purchase, ct);
        Assert.Equal(today.AddDays(9), origin.DueOn);
        var accountInput = new PayableInput(supplier, purchase, "Conta da compra fictícia", marker, today, [new(origin.DueOn!.Value, origin.Amount)],
            Operation: Guid.NewGuid());
        await Assert.ThrowsAsync<InvalidData>(() => payable.SaveAsync(null, accountInput with { Parts = [new(origin.DueOn.Value, 260m)] }, ct));
        var account = await payable.SaveAsync(null, accountInput, ct);
        Assert.Equal(account, await payable.SaveAsync(null, accountInput, ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => payable.SaveAsync(null, accountInput with { Operation = Guid.NewGuid() }, ct));
        Assert.Equal(account, (await purchasing.GetAsync(purchase, ct)).Payable);
        Assert.Equal(closed.Purchase.Number, (await payable.GetAsync(account, ct)).Header.PurchaseNumber);
        await payable.PayAsync(account, 1, new(Guid.NewGuid(), 1, today, 25m, "Pix", marker + " pagamento fictício"), ct);
        Assert.Equal(-25m, Assert.Single((await cash.ReportAsync(today, today, null, marker, false, ct, "Compra")).Lines).Amount);

        var second = await purchasing.SaveAsync(null, input with { Operation = Guid.NewGuid(), Items = [new("Acessório fictício", 1, 30m, false)] }, ct);
        var secondDraft = await purchasing.GetAsync(second, ct);
        await purchasing.ConfirmAsync(second, secondDraft.Purchase.Version, ct);
        await purchasing.ReceiveAsync(second, Assert.Single(secondDraft.Items).Id, new(Guid.NewGuid(), 2, today, 1, null, []), ct);
        Assert.Equal(RentalPurchasing.Received, (await purchasing.GetAsync(second, ct)).Purchase.Status);
        await suppliers.SetActiveAsync(supplier, false, 1, ct);
        Assert.Equal(2, (await purchasing.ListAsync(marker, null, supplier, today, today, 1, 25, ct)).Count);
        var elsewhere = access.Units.First(row => row.BranchId != access.BranchId);
        var other = await SignIn(db, "admin", elsewhere.CompanyId, elsewhere.BranchId);
        var otherPurchasing = new RentalPurchasing(db, other, new(db, other), product);
        await Assert.ThrowsAsync<MissingRecord>(() => otherPurchasing.GetAsync(purchase, ct));
        Assert.Null(await otherPurchasing.SourceForAssetAsync(asset.Id, ct));
    }
}
