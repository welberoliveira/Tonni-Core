using System.Data;
using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task WorkshopCostFollowsReceiptsServiceSealsAndTheOriginalSaleReturn()
    {
        var ct = CancellationToken.None;
        var product = Products.Find("extintores")!;
        await using var db = Open(product.Slug);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var matrix = await SignIn(db, "admin");
        var branch = await new CompanyService(db, matrix, new(db, matrix)).AddBranchAsync("Filial fictícia de custos", "Contagem", ct);
        var admin = await SignIn(db, "admin", matrix.CompanyId, branch);
        var audit = new AccessService(db, admin);
        var stock = new WorkshopInventory(db, admin, audit, product);
        var purchasing = new WorkshopPurchasing(db, admin, audit, stock);
        var counter = new WorkshopCounter(db, admin, audit, product);
        var reports = new WorkshopManagementReports(db, admin, audit, product);
        var work = new WorkService(db, admin, audit, product);
        var today = WorkshopPayables.Today;
        var date = today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        var lotInput = new WorkshopMaterialInput("CST-A", "Peça de teste", "Peça", "Lote A", "un.", "Oficina", null, 10, UnitCost: 2);
        var material = await stock.SaveAsync(null, lotInput, ct);
        var supplier = await new WorkshopSuppliers(db, admin, audit, product).SaveAsync(null, new("Fornecedor fictício"), ct);
        var purchase = await purchasing.SaveAsync(null, new(supplier, today, null, [new("CST-A", 2)], 10m), ct);
        var intake = new WorkshopReceiptInput(Guid.NewGuid(), today, [new("CST-A", 2, 5)], "Documento de teste", 1);
        var preview = Assert.Single(await purchasing.PreviewAsync(purchase, intake, ct));
        Assert.Equal((5m, 10m, 30m), (preview.UnitCost, preview.CostAmount, preview.StockValueAfter));
        Assert.False((await purchasing.ReceiveAsync(purchase, intake, ct)).Repeated);
        Assert.True((await purchasing.ReceiveAsync(purchase, intake, ct)).Repeated);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => purchasing.ReceiveAsync(purchase, intake with { Items = [new("CST-A", 2, 4)] }, ct));
        await CheckStock(material, 12, 30, 2.5m);
        var sale = await Sell("CST-A", "3");
        await CheckStock(material, 9, 22.5m, 2.5m);
        var cashIssue = Assert.Single(await stock.HistoryAsync(material, 1, 10, ct), row => row.Kind == "Saída de balcão");
        Assert.Equal((2.5m, 7.5m), (cashIssue.UnitCost, cashIssue.CostAmount));

        var client = await new CompanyService(db, admin, audit).AddClientAsync(new("Cliente fictício", null, "Rua fictícia, 1", "", ""), ct);
        var asset = await new CatalogService(db, admin, audit, product).CreateAsync(new("CST-EXT", "Extintor fictício", "Rua fictícia, 1", null, null), ct);
        var order = await work.CreateAsync(new("Serviço fictício de custo", client, null, today), ct);
        var seal = await stock.SaveAsync(null, new("CST-SELO", "Selo de teste", "Selo", "Lote selo", "un.", "Oficina", null, 2, UnitCost: 1.35m), ct);
        await Advance("recebimentos", new()
        {
            ["equipamentos"] = "CST-EXT", ["origem"] = "Balcão", ["ponto"] = "Rua fictícia, 1", ["data"] = date,
            ["responsavel_entrada"] = "Oficina fictícia"
        });
        await Advance("lotes", []);
        await Advance("inspecoes", new()
        {
            [$"inspecao_{asset:N}_lacre"] = "Sim", [$"inspecao_{asset:N}_visual"] = "Adequada",
            [$"inspecao_{asset:N}_manometro"] = "Não se aplica", [$"inspecao_{asset:N}_resultado"] = "Aprovado"
        });
        await PrepareWorkshopQuoteAsync(db, admin, audit, product, work, order, "50", ct, asset);
        await Advance("orcamentos", new() { ["valor"] = "50", ["aceito"] = "true" });
        await Advance("recargas", new()
        {
            [$"oficina_{asset:N}_tipo"] = "Manutenção", [$"oficina_{asset:N}_servico"] = "Serviço fictício",
            [$"oficina_{asset:N}_data"] = date, [$"oficina_{asset:N}_materiais"] = "CST-A: 2"
        });
        await Advance("selos", new()
        {
            [$"selo_{asset:N}_situacao"] = "Aplicado", [$"selo_{asset:N}_numero"] = "CST-SELO-N",
            [$"selo_{asset:N}_material"] = "CST-SELO", [$"selo_{asset:N}_data"] = date
        });
        await CheckStock(material, 7, 17.5m, 2.5m);
        await CheckStock(seal, 1, 1.35m, 1.35m);
        Assert.Equal(5m, Assert.Single(await stock.HistoryAsync(material, 1, 25, ct), row => row.OrderId == order).CostAmount);
        Assert.Equal(1.35m, Assert.Single(await stock.HistoryAsync(seal, 1, 25, ct), row => row.OrderId == order).CostAmount);

        var before = await stock.GetAsync(material, ct);
        await stock.SaveAsync(material, lotInput with { OpeningBalance = null, Version = before.Version, UnitCost = 4 }, ct);
        await CheckStock(material, 7, 28, 4);
        await counter.CancelAsync(sale, 2, "Estorno de teste", ct);
        await counter.CancelAsync(sale, 2, "Estorno de teste", ct);
        await CheckStock(material, 10, 35.5m, 3.55m);
        var returned = Assert.Single(await stock.HistoryAsync(material, 1, 25, ct), row => row.Kind == "Retorno de balcão");
        Assert.Equal((cashIssue.UnitCost, cashIssue.CostAmount), (returned.UnitCost, returned.CostAmount));

        await new WorkshopReceivables(db, admin, audit, product).SaveAsync(null,
            new(client, "Receita fictícia da oficina", null, null, today, today, 50m, Operation: Guid.NewGuid()), ct);
        var known = (await reports.DreAsync(WorkshopManagementReports.Period, null, today, today, false, ct)).Total;
        Assert.Equal((7.5m, 6.35m, 7.5m, 6.35m), (known.CounterMaterialCost, known.ServiceMaterialCost, known.MaterialReturnCredit, known.NetMaterialCost));
        Assert.Equal(43.65m, known.MarginAfterMaterials);
        Assert.Equal(43.65m, known.RecordedResult);

        var small = await stock.SaveAsync(null, new("CST-CENT", "Peça de teste de centavos", "Peça", "Lote C", "un.", "Oficina", null, 3,
            UnitCost: .3333m), ct);
        for (var index = 0; index < 3; index++) await Sell("CST-CENT", "1");
        await CheckStock(small, 0, 0, null);
        var centIssues = (await stock.HistoryAsync(small, 1, 25, ct)).Where(row => row.Kind == "Saída de balcão");
        Assert.Equal(new decimal?[] { .33m, .34m, .33m }, centIssues.Select(row => row.CostAmount));

        var unknownInput = new WorkshopMaterialInput("CST-U", "Saldo antigo fictício", "Peça", "Lote U", "un.", "Oficina", null, 4);
        var unknown = await stock.SaveAsync(null, unknownInput, ct);
        var unpriced = await Sell("CST-U", "1");
        var openingUnknown = await stock.GetAsync(unknown, ct);
        Assert.Null(openingUnknown.StockValue);
        await stock.SaveAsync(unknown, unknownInput with { OpeningBalance = null, Version = openingUnknown.Version, UnitCost = 3 }, ct);
        await CheckStock(unknown, 3, 9, 3);
        await counter.CancelAsync(unpriced, 2, "Estorno histórico de teste", ct);
        await CheckStock(unknown, 4, null, null);
        var incomplete = (await reports.DreAsync(WorkshopManagementReports.Period, null, today, today, false, ct)).Total;
        Assert.Equal((1, 1), (incomplete.StockIssues, incomplete.StockReturns));
        Assert.Null(incomplete.MarginAfterMaterials);

        var technician = await SignIn(db, "tecnico");
        db.Memberships.Add(new() { CompanyId = matrix.CompanyId, BranchId = branch, AccountId = technician.User.Id,
            Role = Roles.Technician, Permissions = [Permission.Operations], Active = true });
        await db.SaveChangesAsync(ct);
        technician = await SignIn(db, "tecnico", matrix.CompanyId, branch);
        var technicianStock = new WorkshopInventory(db, technician, new(db, technician), product);
        Assert.Null((await technicianStock.GetAsync(material, ct)).StockValue);
        Assert.All(await technicianStock.HistoryAsync(material, 1, 25, ct), row =>
        {
            Assert.Null(row.UnitCost);
            Assert.Null(row.CostAmount);
        });
        await transaction.RollbackAsync(ct);

        async Task<Guid> Sell(string code, string quantity)
        {
            var id = await counter.SaveAsync(null, new(Guid.NewGuid(), null, null, "Pix", null, [new(code, null, quantity, "9,50")]), ct);
            await counter.PostAsync(id, 1, ct);
            return id;
        }

        async Task Advance(string stage, Dictionary<string, string?> fields)
        {
            var detail = await work.GetAsync(order, false, ct);
            Assert.Equal(stage, detail.Next?.Key);
            await work.AdvanceAsync(order, new(Guid.NewGuid(), detail.Order.Version, stage, fields), false, ct);
        }

        async Task CheckStock(Guid id, decimal balance, decimal? value, decimal? rate)
        {
            var row = await stock.GetAsync(id, ct);
            Assert.Equal((balance, value, rate), (row.Balance, row.StockValue, row.UnitCost));
        }
    }
}
