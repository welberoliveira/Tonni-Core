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
    public async Task WaterSalesResultReconcilesWeightedCostsFrozenAtSeparationAndReturns()
    {
        var product = Products.Find("agua-e-gas")!;
        await using var db = Open(product.Slug);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var original = await SignIn(db, "admin");
        var branch = await new CompanyService(db, original, new(db, original))
            .AddBranchAsync("Resultado fictício " + Guid.NewGuid().ToString("N")[..8], "Contagem", ct);
        var admin = await SignIn(db, "admin", original.CompanyId, branch);
        var audit = new AccessService(db, admin);
        var company = new CompanyService(db, admin, audit);
        var work = new WorkService(db, admin, audit, product);
        var inventory = new WaterInventory(db, admin, audit, product);
        var purchasing = new WaterPurchasing(db, admin, audit, inventory);
        var counter = new WaterCounterSales(db, admin, audit, inventory, new(db, admin, audit, inventory));
        var cash = new WorkshopCash(db, admin, audit, product);
        var receivables = new WorkshopReceivables(db, admin, audit, product);
        var payables = new WorkshopPayables(db, admin, audit, product);
        var costs = new WaterStockCosts(db, admin, audit, product);
        var report = new WaterSalesResults(db, admin, audit, product);
        var day = WaterPricing.Today;
        var tag = "AG-" + Guid.NewGuid().ToString("N")[..8];
        var material = await new CatalogService(db, admin, audit, product).CreateAsync(new(tag, "Galão fictício", null, 10, 20), ct);
        var client = await company.AddClientAsync(new("Cliente fictício", null, "Rua de teste, 22", "Compras", ""), ct);
        var supplier = await purchasing.SaveSupplierAsync(null, new("Fornecedor fictício", null), ct);
        var opening = Assert.Single((await costs.ReadAsync(tag, true, 1, ct)).Rows);
        Assert.Equal(10, opening.Quantity);
        await costs.SaveAsync(opening.Id, new(0, "100", "Inventário fictício"), ct);
        var purchase = await PurchaseAsync(10, "140");
        var catalogCost = Assert.Single((await costs.ReadAsync(tag, false, 1, ct)).Rows, row => row.PurchaseCost == 140m);
        await Assert.ThrowsAsync<InvalidData>(() => costs.SaveAsync(catalogCost.Id, new(0, "200", "Alteração fictícia"), ct));

        await SaleAsync(3);
        var cancelled = await SaleAsync(2);
        await counter.CancelAsync(cancelled, 1, "Estorno fictício", ct);
        var order = await work.CreateAsync(new("Entrega parcial fictícia", client, admin.User.Id, day), ct);
        await AdvanceAsync(order, "produtos", new() { ["produto"] = tag, ["preco"] = "0", ["disponivel"] = "0" });
        await AdvanceAsync(order, "pedidos", new() { ["quantidade"] = "5", ["taxa"] = "3" });
        await AdvanceAsync(order, "separacao", new() { ["quantidade"] = "5", ["separador"] = "Pessoa fictícia" });
        await PurchaseAsync(4, "80");
        using var http = new HttpClient();
        var routes = new WaterDeliveryRouting(db, product, admin, audit, work,
            new(db, admin, audit, product, new EphemeralDataProtectionProvider()), new(http, admin, product, null));
        var code = (await work.GetAsync(order, false, ct)).Order.Number;
        var route = await routes.SaveAsync(null, new(Guid.NewGuid(), day, admin.User.Id, "Veículo fictício", code + " | 10:00-11:00", "12"), ct);
        var dispatch = await routes.PreviewDispatchAsync(route, 1, ct);
        await routes.DispatchAsync(route, 1, dispatch.Token, ct);
        await AdvanceAsync(order, "rotas", new() { ["parada"] = "1", ["endereco"] = "Rua de teste, 22" });
        await AdvanceAsync(order, "entregas", new() { ["entregue"] = "3", ["cascos"] = "0", ["recebedor"] = "Pessoa fictícia" });
        await routes.CompleteAsync(route, 2, ct);
        await AdvanceAsync(order, "receber", new() { ["valor"] = "10", ["meio"] = "Pix" });
        await SaleAsync(1);
        var adjustment = new WaterAdjustmentInput(Guid.NewGuid(), material, WaterInventory.Decrease, 2, day, "Perda fictícia");
        var preview = await inventory.PreviewAsync(adjustment, ct);
        await inventory.AdjustAsync(adjustment with { Confirmation = preview.Signature }, ct);
        var yesterday = day.AddDays(-1);
        var backdatedLoss = adjustment with { Operation = Guid.NewGuid(), Quantity = 1, Day = yesterday };
        var backdatedPreview = await inventory.PreviewAsync(backdatedLoss, ct);
        var lossId = await inventory.AdjustAsync(backdatedLoss with { Confirmation = backdatedPreview.Signature }, ct);
        var historical = await report.ReadAsync(yesterday, yesterday, false, ct);
        var historicalLoss = Assert.Single(historical.Entries, row => row.Kind == "Baixa de estoque");
        Assert.Equal($"/estoque/{lossId:D}", historicalLoss.Source);
        Assert.Equal(-13.78m, historicalLoss.Amount);
        Assert.Equal(13.78m, historical.Summary.KnownStockLosses);

        await receivables.SaveAsync(null, new(client, "Receita avulsa fictícia", null, "Pix", day, day, 10m, Operation: Guid.NewGuid()), ct);
        await payables.SaveAsync(null, new(supplier, purchase, "Compra de mercadoria", null, day, [new(day, 140m)], Operation: Guid.NewGuid()), ct);
        await payables.SaveAsync(null, new(supplier, null, "Despesa por competência", null, day, [new(day, 20m)], Operation: Guid.NewGuid()), ct);
        await cash.SaveAsync(null, new(Guid.NewGuid(), day, WorkshopCash.EntryIn, "Receita em caixa", null, 15m), ct);
        await cash.SaveAsync(null, new(Guid.NewGuid(), day, WorkshopCash.EntryOut, "Despesa em caixa", null, 5m), ct);

        var statement = await report.ReadAsync(day, day, true, ct);
        var summary = statement.Summary;
        Assert.Equal((143m, 85.78m, 0), (summary.Sales, summary.KnownSalesCost, summary.MissingSalesCosts));
        Assert.Equal(57.22m, summary.GrossProfit);
        Assert.Equal(57.22m / 143m, summary.GrossMargin);
        Assert.Equal((25m, 25m, 27.56m, 0), (summary.MiscellaneousIncome, summary.Expenses, summary.KnownStockLosses, summary.MissingStockLossCosts));
        Assert.Equal(29.66m, summary.OperatingResult);
        var delivery = Assert.Single(statement.Sales, row => row.Kind == "Entrega");
        Assert.Equal((3, 63m, 36m), (delivery.Quantity, delivery.Revenue, delivery.Cost));
        var cancellation = Assert.Single(statement.Sales, row => row.Kind == "Estorno de balcão");
        Assert.Equal((-2, -40m, -24m), (cancellation.Quantity, cancellation.Revenue, cancellation.Cost));
        Assert.DoesNotContain(statement.Entries, row => row.Description == "Compra de mercadoria");
        Assert.True(await db.Audit.AnyAsync(row => row.BranchId == branch && row.Action == "agua.resultado_vendas_consultar", ct));
        await transaction.RollbackAsync(ct);

        async Task<Guid> PurchaseAsync(int quantity, string value)
        {
            var id = await purchasing.SavePurchaseAsync(null, new(Guid.NewGuid(), supplier, material, quantity, value, day), ct);
            var input = new WaterReceiptInput(Guid.NewGuid(), 1, day);
            var preview = await purchasing.PreviewReceiptAsync(id, input, ct);
            await purchasing.ReceiveAsync(id, input with { Confirmation = preview.Signature }, ct);
            return id;
        }

        async Task<Guid> SaleAsync(int quantity)
        {
            var input = new WaterCounterInput(Guid.NewGuid(), material, null, quantity, "20", "Pix", null);
            var quote = await counter.PreviewAsync(input, ct);
            return await counter.ConfirmAsync(input with { Confirmation = quote.Signature }, ct);
        }

        async Task AdvanceAsync(Guid id, string stage, Dictionary<string, string?> fields)
        {
            var view = await work.GetAsync(id, true, ct);
            Assert.Equal(stage, view.Next?.Key);
            await work.AdvanceAsync(id, new(Guid.NewGuid(), view.Order.Version, stage, fields), false, ct);
        }
    }

    [Fact]
    public async Task WaterSalesResultKeepsMissingCostsUnknownAndAuditsCorrectionsWithinTheBranch()
    {
        var product = Products.Find("agua-e-gas")!;
        await using var db = Open(product.Slug);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var original = await SignIn(db, "admin");
        var alternate = await new CompanyService(db, original, new(db, original)).AddBranchAsync(
            "Custo fictício " + Guid.NewGuid().ToString("N")[..8], "Contagem", ct);
        var admin = await SignIn(db, "admin", original.CompanyId, alternate);
        var audit = new AccessService(db, admin);
        var inventory = new WaterInventory(db, admin, audit, product);
        var counter = new WaterCounterSales(db, admin, audit, inventory, new(db, admin, audit, inventory));
        var costs = new WaterStockCosts(db, admin, audit, product);
        var report = new WaterSalesResults(db, admin, audit, product);
        var code = "AG-" + Guid.NewGuid().ToString("N")[..8];
        var material = await new CatalogService(db, admin, audit, product).CreateAsync(new(code, "Produto fictício", null, 8, 20), ct);
        var input = new WaterCounterInput(Guid.NewGuid(), material, null, 2, "20", "Pix", null);
        await counter.ConfirmAsync(input with { Confirmation = (await counter.PreviewAsync(input, ct)).Signature }, ct);
        var first = await report.ReadAsync(null, null, true, ct);
        Assert.Equal(40m, first.Summary.Sales);
        Assert.Null(first.Summary.GrossProfit);
        Assert.Null(first.Summary.OperatingResult);
        Assert.Equal(1, first.Summary.MissingSalesCosts);

        var entry = Assert.Single((await costs.ReadAsync(code, true, 1, ct)).Rows);
        await Assert.ThrowsAsync<InvalidData>(() => costs.SaveAsync(entry.Id, new(0, "", "Comprovante fictício"), ct));
        await costs.SaveAsync(entry.Id, new(0, "80,00", "Comprovante fictício"), ct);
        var second = await report.ReadAsync(null, null, true, ct);
        Assert.Equal(20m, second.Summary.GrossProfit);
        Assert.Equal(.5m, second.Summary.GrossMargin);
        Assert.Empty((await costs.ReadAsync(code, true, 1, ct)).Rows);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => costs.SaveAsync(entry.Id, new(0, "70", "Alteração fictícia"), ct));
        await costs.SaveAsync(entry.Id, new(1, "0", "Entrada fictícia a custo zero"), ct);
        Assert.Equal(40m, (await report.ReadAsync(null, null, true, ct)).Summary.GrossProfit);
        Assert.Equal(2, await db.Audit.CountAsync(row => row.EntityId == entry.Id && row.Action == "agua.estoque_custo_registrar", ct));

        var other = await SignIn(db, "admin", original.CompanyId, original.BranchId);
        var otherAudit = new AccessService(db, other);
        var otherCosts = new WaterStockCosts(db, other, otherAudit, product);
        await Assert.ThrowsAsync<MissingRecord>(() => otherCosts.EntryAsync(entry.Id, ct));
        await Assert.ThrowsAsync<MissingRecord>(() => otherCosts.SaveAsync(entry.Id, new(2, "99", "Outra filial"), ct));
        var tech = await SignIn(db, "tecnico");
        var membership = await db.Memberships.SingleAsync(row => row.AccountId == tech.User.Id && row.BranchId == tech.BranchId
            && row.CompanyId == tech.CompanyId, ct);
        membership.Permissions = [Permission.Operations, Permission.Reports];
        await db.SaveChangesAsync(ct);
        tech = await SignIn(db, "tecnico", tech.CompanyId, tech.BranchId);
        var restricted = new WaterSalesResults(db, tech, new(db, tech), product);
        await Assert.ThrowsAsync<AccessDenied>(() => restricted.ReadAsync(null, null, true, ct));
        await transaction.RollbackAsync(ct);
    }
}
