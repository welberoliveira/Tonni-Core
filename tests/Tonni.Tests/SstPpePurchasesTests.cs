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
    public async Task SstPpePurchasesReceiveSeveralLotsWithoutDuplicatingStockAndKeepHistoryAfterCancellation()
    {
        var product = Products.Find("sst")!;
        await using var db = Open(product.Slug);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var today = SstPpe.Today;
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var admin = await SignIn(db, "admin");
        SstPpe Service(Access access) => new(db, new(db, access, new(db, access), product), access, new(db, access));
        var service = Service(admin);
        var glove = $"Luva fictícia {suffix}";
        var mask = $"Máscara fictícia {suffix}";
        var purchaseInput = new SstPpePurchaseInput(Guid.NewGuid(), 0, $"Fornecedor {suffix}", $"Pedido {suffix}", today.AddDays(-1),
            today.AddDays(7), null, [new(glove, "1010", 9, 5.50m), new(mask, "2020", 4, 10m)]);
        var purchase = await service.SavePurchaseAsync(null, purchaseInput, ct);
        Assert.Equal(purchase, await service.SavePurchaseAsync(null, purchaseInput, ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => service.SavePurchaseAsync(null, purchaseInput with { Supplier = "Outro" }, ct));
        Assert.Equal(89.50m, (await service.PurchaseAsync(purchase, ct)).Header.Total);
        await service.SavePurchaseAsync(purchase, purchaseInput with { Version = 1, Notes = "Observação fictícia" }, ct);
        var before = await service.PurchaseAsync(purchase, ct);
        var first = before.Items.Single(row => row.Equipment == glove);
        var second = before.Items.Single(row => row.Equipment == mask);
        Assert.Equal(2, before.Version);
        Assert.Equal("Observação fictícia", before.Notes);
        Assert.Equal(89.50m, (await service.PurchasesAsync($"Pedido {suffix}", SstPpe.PurchaseOpen, today.AddDays(-1), today, 1, ct)).Single().Total);
        Assert.All((await service.ReceivingFormAsync(purchase, ct)).Choices.Values, rows => Assert.Empty(rows));

        var lotA = await service.SaveLotAsync(null, new(glove, "1010", "A", today.AddDays(20)), ct);
        var lotB = await service.SaveLotAsync(null, new(glove, "1010", "B", today.AddDays(20)), ct);
        var lotC = await service.SaveLotAsync(null, new(mask, "2020", "C", today.AddDays(20)), ct);
        var expired = await service.SaveLotAsync(null, new(glove, "1010", "Vencido", today.AddDays(-1)), ct);
        Assert.Equal(2, (await service.ReceivingFormAsync(purchase, ct)).Choices[first.Id].Count);
        Assert.Single((await service.ReceivingFormAsync(purchase, ct)).Choices[second.Id]);
        var part = new SstPpePurchaseReceiptInput(Guid.NewGuid(), 2, today, $"Documento {suffix}",
            [new(first.Id, lotA, 3), new(first.Id, lotB, 2), new(second.Id, lotC, 4)]);
        await Assert.ThrowsAsync<InvalidData>(() => service.ReceivePurchaseAsync(purchase, part with { Items =
            [new(first.Id, lotA, 3), new(second.Id, lotC, 5)] }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => service.ReceivePurchaseAsync(purchase, part with { Items =
            [new(first.Id, lotC, 3)] }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => service.ReceivePurchaseAsync(purchase, part with { Items =
            [new(first.Id, expired, 3)] }, ct));
        Assert.Empty((await service.PurchaseAsync(purchase, ct)).Receipts);
        Assert.Equal(0, (await service.LotAsync(lotA, ct)).Record.Balance);

        var receipt = await service.ReceivePurchaseAsync(purchase, part, ct);
        Assert.Equal(receipt, await service.ReceivePurchaseAsync(purchase, part with { Items = part.Items!.Reverse().ToArray() }, ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => service.ReceivePurchaseAsync(purchase, part with { Reference = "Outro documento" }, ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => service.ReceivePurchaseAsync(purchase, part with { Operation = Guid.NewGuid() }, ct));
        var partial = await service.PurchaseAsync(purchase, ct);
        Assert.Equal(SstPpe.PurchasePartial, partial.Header.Status);
        Assert.Equal(5, partial.Items.Single(row => row.Id == first.Id).Received);
        Assert.Single(partial.Receipts);
        await Assert.ThrowsAsync<InvalidData>(() => service.SavePurchaseAsync(purchase, purchaseInput with { Version = partial.Version }, ct));
        var origin = await service.LotAsync(lotA, ct);
        Assert.Equal(3, origin.Record.Balance);
        Assert.Equal(new SstPpeReceiptOrigin(purchase, receipt), origin.ReceiptOrigins[Assert.Single(origin.Movements).Id]);
        Assert.Equal(2, (await service.LotAsync(lotB, ct)).Record.Balance);
        Assert.Equal(4, (await service.LotAsync(lotC, ct)).Record.Balance);
        var pdf = Encoding.Latin1.GetString((await service.PurchaseReceiptPdfAsync(purchase, receipt, ct)).Content);
        Assert.StartsWith("%PDF", pdf);
        Assert.Contains(part.Reference!, pdf);
        Assert.Contains("67,50", pdf);
        await service.CancelPurchaseAsync(purchase, partial.Version, "Saldo não será entregue", ct);
        var closed = await service.PurchaseAsync(purchase, ct);
        Assert.Equal(SstPpe.PurchaseRemainderCanceled, closed.Header.Status);
        Assert.NotNull(closed.CanceledAt);
        Assert.Equal(3, (await service.PurchaseReceiptAsync(purchase, receipt, ct)).Items.Count);
        Assert.Equal(3, (await service.LotAsync(lotA, ct)).Record.Balance);
        await Assert.ThrowsAsync<InvalidData>(() => service.ReceivePurchaseAsync(purchase, part with { Operation = Guid.NewGuid(), Version = closed.Version,
            Items = [new(first.Id, lotA, 4)] }, ct));

        var replacement = await service.SavePurchaseAsync(null, purchaseInput with { Operation = Guid.NewGuid(), Items = [new(glove, "1010", 3, 5.50m)] }, ct);
        var remaining = Assert.Single((await service.PurchaseAsync(replacement, ct)).Items);
        await service.ReceivePurchaseAsync(replacement, part with { Operation = Guid.NewGuid(), Version = 1, Items = [new(remaining.Id, lotA, 3)] }, ct);
        Assert.Equal(SstPpe.PurchaseReceived, (await service.PurchaseAsync(replacement, ct)).Header.Status);
        Assert.Equal(6, (await service.LotAsync(lotA, ct)).Record.Balance);

        var branch = await db.Branches.AsNoTracking().Where(row => row.CompanyId == admin.CompanyId && row.Id != admin.BranchId)
            .Select(row => row.Id).FirstAsync(ct);
        var otherBranch = Service(await SignIn(db, "admin", admin.CompanyId, branch));
        await Assert.ThrowsAsync<MissingRecord>(() => otherBranch.PurchaseReceiptAsync(purchase, receipt, ct));
        var member = await db.Memberships.SingleAsync(row => row.AccountId == admin.User.Id && row.CompanyId == admin.CompanyId
            && row.BranchId == admin.BranchId, ct);
        member.Permissions = [Permission.Operations];
        await db.SaveChangesAsync(ct);
        var operationsOnly = Service(await SignIn(db, "admin", admin.CompanyId, admin.BranchId));
        await Assert.ThrowsAsync<AccessDenied>(() => operationsOnly.PurchaseAsync(purchase, ct));
        var publicStock = await operationsOnly.LotAsync(lotA, ct);
        Assert.Empty(publicStock.ReceiptOrigins);
        Assert.All(publicStock.Movements, row => Assert.DoesNotContain(purchaseInput.Supplier!, row.Note));
        await transaction.RollbackAsync(ct);
    }
}
