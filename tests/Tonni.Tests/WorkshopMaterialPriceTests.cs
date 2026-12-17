using System.Data;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task WorkshopMaterialPricesSuggestTransactionsAndPreserveTheirRecordedValues()
    {
        var product = Products.Find("extintores")!;
        var ct = CancellationToken.None;
        await using var db = Open(product.Slug);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var matrix = await SignIn(db, "admin");
        var branch = await new CompanyService(db, matrix, new(db, matrix)).AddBranchAsync("Filial fictícia de preços", "Contagem", ct);
        var admin = await SignIn(db, "admin", matrix.CompanyId, branch);
        var audit = new AccessService(db, admin);
        var stock = new WorkshopInventory(db, admin, audit, product);
        var counter = new WorkshopCounter(db, admin, audit, product);
        var purchasing = new WorkshopPurchasing(db, admin, audit, stock);
        const string code = "PC-LOTE";
        var input = new WorkshopMaterialInput(code, "Peça fictícia", "Peça", "Lote fictício", "un.", "Oficina", null, 5,
            Brand: "Marca fictícia", UnitCost: 4, Prices: new(35.50m, 8.1250m));

        await Assert.ThrowsAsync<InvalidData>(() => stock.SaveAsync(null, input with { Prices = new(35.501m, null) }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => stock.SaveAsync(null, input with { Prices = new(null, 8.12345m) }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => stock.SaveAsync(null, input with { Category = "Selo" }, ct));
        var lot = await stock.SaveAsync(null, input, ct);
        var initial = await stock.GetAsync(lot, ct);
        Assert.Equal(input.Prices, initial.Prices);
        Assert.Equal(20m, initial.StockValue);
        Assert.Equal(input.Prices, Assert.Single(await stock.ListAsync(code, "Peça", false, 1, 25, ct, input.Brand)).Prices);
        Assert.Equal(35.50m, Assert.Single(await counter.MaterialOptionsAsync(ct), item => item.Code == code).SalePrice);

        var alternate = new WorkshopInventory(db, matrix, new(db, matrix), product);
        await Assert.ThrowsAsync<MissingRecord>(() => alternate.GetAsync(lot, ct));
        var technician = await SignIn(db, "tecnico");
        db.Memberships.Add(new() { CompanyId = matrix.CompanyId, BranchId = branch, AccountId = technician.User.Id,
            Role = Roles.Technician, Permissions = [Permission.Operations], Active = true });
        await db.SaveChangesAsync(ct);
        technician = await SignIn(db, "tecnico", matrix.CompanyId, branch);
        var techStock = new WorkshopInventory(db, technician, new(db, technician), product);
        Assert.Null((await techStock.GetAsync(lot, ct)).Prices);
        Assert.Null(Assert.Single(await techStock.ListAsync(code, null, false, 1, 25, ct)).Prices);

        var today = WorkshopPayables.Today;
        var supplier = await new WorkshopSuppliers(db, admin, audit, product).SaveAsync(null, new("Fornecedor de preços fictício"), ct);
        var buy = await purchasing.SaveAsync(null, new(supplier, today, null, [new(code, 2)]), ct);
        Assert.Equal(8.1250m, Assert.Single((await purchasing.GetAsync(buy, ct)).Items).PurchasePrice);
        var hiddenPurchase = new WorkshopPurchasing(db, technician, new(db, technician), techStock);
        Assert.Null(Assert.Single((await hiddenPurchase.GetAsync(buy, ct)).Items).PurchasePrice);

        var received = new WorkshopReceiptInput(Guid.NewGuid(), today, [new(code, 2, 10.25m)], "Nota fictícia", 1);
        Assert.Equal(40.50m, Assert.Single(await purchasing.PreviewAsync(buy, received, ct)).StockValueAfter);
        Assert.False((await purchasing.ReceiveAsync(buy, received, ct)).Repeated);
        Assert.True((await purchasing.ReceiveAsync(buy, received, ct)).Repeated);

        var request = new WorkshopCounterInput(Guid.NewGuid(), null, "Venda fictícia", "Pix", null, [new(code, null, "2", null)]);
        Assert.Equal(71m, (await counter.PreviewAsync(null, request, ct)).Total);
        var draft = await counter.SaveAsync(null, request, ct);
        var afterReceipt = await stock.GetAsync(lot, ct);
        var update = input with { OpeningBalance = null, UnitCost = null, Version = afterReceipt.Version, Prices = new(52m, 11m) };
        await stock.SaveAsync(lot, update, ct);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => stock.SaveAsync(lot, update, ct));
        Assert.Equal((7m, 40.50m), ((await stock.GetAsync(lot, ct)).Balance, (await stock.GetAsync(lot, ct)).StockValue));
        Assert.Equal(draft, await counter.SaveAsync(null, request, ct));
        Assert.Equal(104m, (await counter.PreviewAsync(null, request, ct)).Total);
        Assert.Equal(71m, (await counter.PreviewAsync(draft, request with { Version = 1 }, ct)).Total);
        await counter.SaveAsync(draft, request with { Version = 1 }, ct);
        await counter.PostAsync(draft, 2, ct);
        Assert.Equal(71m, (await counter.DetailAsync(draft, ct)).Sale.Total);
        Assert.Equal(10.25m, Assert.Single(await stock.HistoryAsync(lot, 1, 25, ct), item => item.Kind == WorkshopPurchasing.ReceiptMovement).UnitCost);

        var current = await stock.GetAsync(lot, ct);
        await stock.SaveAsync(lot, update with { Version = current.Version, Prices = null }, ct);
        current = await stock.GetAsync(lot, ct);
        Assert.Equal(update.Prices, current.Prices);
        await stock.SaveAsync(lot, update with { Version = current.Version, Prices = new(null, null) }, ct);
        Assert.Null((await stock.GetAsync(lot, ct)).Prices);
        await Assert.ThrowsAsync<InvalidData>(() => counter.PreviewAsync(null, request, ct));
        var manual = request with { Items = [new(code, null, "2", "40")] };
        Assert.Equal(80m, (await counter.PreviewAsync(null, manual, ct)).Total);
    }
}
