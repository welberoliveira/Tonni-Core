using System.Data;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task WorkshopStockControlUsesPendingReceiptsAndDraftsAndKeepsValuationOnTheSameScopedLots()
    {
        var ct = CancellationToken.None;
        var product = Products.Find("extintores")!;
        await using var db = Open(product.Slug);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var matrix = await SignIn(db, "admin");
        var branch = await new CompanyService(db, matrix, new(db, matrix)).AddBranchAsync("Filial fictícia do controle de estoque", "Belo Horizonte", ct);
        var admin = await SignIn(db, "admin", matrix.CompanyId, branch);
        var audit = new AccessService(db, admin);
        var stock = new WorkshopInventory(db, admin, audit, product);
        var purchases = new WorkshopPurchasing(db, admin, audit, stock);
        var counter = new WorkshopCounter(db, admin, audit, product);
        var today = WorkshopPayables.Today;
        var tomorrow = today.AddDays(1);
        var stamp = "QA-STOCK-" + Guid.NewGuid().ToString("N")[..8];
        const string companyBrand = "Marca fictícia";
        const string family = "Válvulas fictícias";
        var auxiliary = new WorkshopAuxiliaries(db, admin, audit);
        await auxiliary.SaveAsync(WorkshopAuxiliaries.ProductTypes, null, new(Guid.NewGuid(), 0, family), ct);
        var known = await Lot("A", 10.5m, 4m, 10m, brand: companyBrand, type: family);
        var noCost = await Lot("B", 2m, null, 2m);
        var noPrice = await Lot("C", 3m, 3m, null, brand: companyBrand);
        await Lot("D", 2m, .25m, null, "Selo");
        var zero = await Lot("E", 0m, null, null);
        var archived = await Lot("F", 0m, null, null);
        await stock.SetActiveAsync(archived, false, 1, ct);

        var supplier = await new WorkshopSuppliers(db, admin, audit, product).SaveAsync(null, new("Fornecedor " + stamp), ct);
        var partial = await purchases.SaveAsync(null, new(supplier, today, tomorrow, [new(Code("A"), 5m)], 30m), ct);
        await purchases.ReceiveAsync(partial, new(Guid.NewGuid(), today, [new(Code("A"), 2m, 6m)], Version: 1), ct);
        var cancelled = await purchases.SaveAsync(null, new(supplier, today, null, [new(Code("A"), 4m)], 24m), ct);
        await purchases.CancelAsync(cancelled, 1, "Desistência fictícia", ct);
        var draft = await Sale("1.25");
        var abandoned = await Sale(".75");
        await counter.CancelAsync(abandoned, 1, "Rascunho fictício cancelado", ct);

        var filter = new WorkshopStockFilter(stamp, Sort: "saldo-desc", Quantity: WorkshopInventory.PositiveStock, Size: 2);
        var result = await stock.ControlAsync(filter, ct);
        Assert.Equal((4, 2, 1), (result.Count, result.Pages, result.Filter.Page));
        Assert.Equal(new WorkshopStockValuation(63.5m, 129m, 71m, 1, 1, 2), result.Valuation);
        var a = result.Rows.First();
        Assert.Equal((known, 12.5m, 3m, 1.25m), (a.Material.Id, a.Material.Balance, a.Incoming, a.Outgoing));
        var last = await stock.ControlAsync(filter with { Page = 3 }, ct);
        Assert.Equal((2, 2), (last.Filter.Page, last.Rows.Count));
        Assert.Equal(result.Valuation, last.Valuation);
        Assert.DoesNotContain(last.Rows, row => row.Material.Id == known);

        var sameFamily = await stock.ControlAsync(filter with { Category = "Peça", Brand = companyBrand, ProductType = family }, ct);
        Assert.Equal(known, Assert.Single(sameFamily.Rows).Material.Id);
        Assert.Equal(new WorkshopStockValuation(54m, 125m, 71m, 0, 0, 0), sameFamily.Valuation);
        var onlyNoCost = await stock.ControlAsync(new(Code("B")), ct);
        Assert.Equal(noCost, Assert.Single(onlyNoCost.Rows).Material.Id);
        Assert.Equal(new WorkshopStockValuation(null, 4m, null, 1, 0, 1), onlyNoCost.Valuation);
        var onlyNoPrice = await stock.ControlAsync(new(Code("C")), ct);
        Assert.Equal(noPrice, Assert.Single(onlyNoPrice.Rows).Material.Id);
        Assert.Equal(new WorkshopStockValuation(9m, null, null, 0, 1, 1), onlyNoPrice.Valuation);
        Assert.Equal(zero, Assert.Single((await stock.ControlAsync(new(stamp, Quantity: WorkshopInventory.NoStock), ct)).Rows).Material.Id);
        Assert.Equal(archived, Assert.Single((await stock.ControlAsync(new(stamp, Archived: true), ct)).Rows).Material.Id);
        Assert.Contains(family, await stock.ProductTypesAsync(false, ct));
        await Assert.ThrowsAsync<InvalidData>(() => stock.ControlAsync(new(stamp, Quantity: "qualquer"), ct));
        await Assert.ThrowsAsync<InvalidData>(() => stock.ControlAsync(new(stamp, Sort: "qualquer"), ct));

        var forecast = await stock.ForecastAsync(known, 1, 1, ct);
        Assert.Equal((3m, 1.25m), (forecast.Incoming, forecast.Outgoing));
        var next = Assert.Single(forecast.Purchases.Rows);
        Assert.Equal((partial, tomorrow, 3m), (next.Id, next.Day, next.Quantity));
        Assert.Equal(draft, Assert.Single(forecast.Drafts!.Rows).Id);

        var confirmed = await Sale("2.5");
        Assert.Equal(3.75m, (await stock.ForecastAsync(known, 1, 1, ct)).Outgoing);
        await counter.PostAsync(confirmed, 1, ct);
        var afterSale = Assert.Single((await stock.ControlAsync(new(Code("A")), ct)).Rows);
        Assert.Equal((10m, 3m, 1.25m), (afterSale.Material.Balance, afterSale.Incoming, afterSale.Outgoing));
        await counter.CancelAsync(confirmed, 2, "Estorno fictício", ct);
        await purchases.ReceiveAsync(partial, new(Guid.NewGuid(), today, [new(Code("A"), 3m, 6m)], Version: 2), ct);
        var afterReceipt = await stock.ControlAsync(new(Code("A")), ct);
        var received = Assert.Single(afterReceipt.Rows);
        Assert.Equal((15.5m, 0m, 1.25m), (received.Material.Balance, received.Incoming, received.Outgoing));
        Assert.Equal(new WorkshopStockValuation(72m, 155m, 83m, 0, 0, 0), afterReceipt.Valuation);

        var outside = new WorkshopInventory(db, matrix, new(db, matrix), product);
        Assert.Empty((await outside.ControlAsync(new(stamp), ct)).Rows);
        await Assert.ThrowsAsync<MissingRecord>(() => outside.ForecastAsync(known, 1, 1, ct));
        var technician = await SignIn(db, "tecnico");
        db.Memberships.Add(new() { CompanyId = matrix.CompanyId, BranchId = branch, AccountId = technician.User.Id,
            Role = Roles.Technician, Permissions = [Permission.Operations], Active = true });
        await db.SaveChangesAsync(ct);
        technician = await SignIn(db, "tecnico", matrix.CompanyId, branch);
        var restricted = new WorkshopInventory(db, technician, new(db, technician), product);
        var restrictedPage = await restricted.ControlAsync(new(Code("A")), ct);
        Assert.Null(restrictedPage.Valuation);
        Assert.Null(Assert.Single(restrictedPage.Rows).Material.Prices);
        var restrictedDetail = await restricted.ForecastAsync(known, 1, 1, ct);
        Assert.Equal(1.25m, restrictedDetail.Outgoing);
        Assert.Null(restrictedDetail.Drafts);
        await transaction.RollbackAsync(ct);

        string Code(string key) => stamp + "-" + key;
        Task<Guid> Lot(string key, decimal balance, decimal? cost, decimal? price, string category = "Peça", string? brand = null, string? type = null)
            => stock.SaveAsync(null, new(Code(key), stamp + " Material " + key, category, "Lote " + key, "un.", "Oficina fictícia",
                null, balance, Brand: brand, UnitCost: cost, Prices: price.HasValue ? new(price, null) : null, ProductType: type), ct);
        Task<Guid> Sale(string quantity) => counter.SaveAsync(null, new(Guid.NewGuid(), null, stamp, "Pix", null,
            [new(Code("A"), null, quantity, "10")]), ct);
    }
}
