using System.Data;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task RentalProductRevenueReconcilesQuoteDiscountFreightCreditsAndCrossPeriodReversals()
    {
        await using var db = Open("locacao");
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var product = Products.Find("locacao")!;
        var main = await SignIn(db, "admin");
        var branch = await new CompanyService(db, main, new(db, main)).AddBranchAsync("Filial fictícia de receita por produto", "Contagem", ct);
        var admin = await SignIn(db, "admin", main.CompanyId, branch);
        var companyId = main.CompanyId;
        var audit = new AccessService(db, admin);
        var company = new CompanyService(db, admin, audit);
        var customer = await company.AddClientAsync(new("Cliente fictício de rateio", null, "Rua fictícia", "", ""), ct);
        var work = new WorkService(db, admin, audit, product);
        var catalog = new CatalogService(db, admin, audit, product);
        var cash = new WorkshopCash(db, admin, audit, product);
        var receipts = new WorkshopReceivables(db, admin, audit, product);
        var report = RentalReports(db, admin, product);
        var today = RentalAvailability.Today;
        var previous = today.AddDays(-4);
        var initial = today.AddDays(-12);
        var generator = await Asset("AA-001", "Gerador", "Energia");
        var compressor = await Asset("BB-001", "Compressor", "Ar");
        var washer = await Asset("LL-001", "Lavadora", "Limpeza");
        var sweeper = await Asset("LL-002", "Varredeira", "Limpeza");

        var quote = await Charge([generator, compressor], 100m, 105m, [60m, 40m], discount: 10m, freight: 10m);
        var paid = await receipts.ReceiveAsync(quote, new(Guid.NewGuid(), 1, previous, 21m, "Pix", ""), ct);
        await receipts.ReverseAsync(quote, paid.Id, new(Guid.NewGuid(), 2, "Estorno fictício"), ct);
        await receipts.ReceiveAsync(quote, new(Guid.NewGuid(), 3, today, 105m, "Pix", ""), ct);

        var sameCent = await Charge([generator, compressor], 2m, 2m, [1m, 1m]);
        var sentCent = await receipts.ReceiveAsync(sameCent, new(Guid.NewGuid(), 1, previous, 0.01m, "Pix", ""), ct);
        await receipts.ReverseAsync(sameCent, sentCent.Id, new(Guid.NewGuid(), 2, "Estorno de arredondamento"), ct);

        var single = await Charge([washer], 45m, 50m);
        await Pay(single, 50m);
        var family = await Charge([washer, sweeper], 30m, 30m);
        await Pay(family, 30m);
        var uncertain = await Charge([generator, washer], 10m, 10m);
        await Pay(uncertain, 10m);
        var manual = await receipts.SaveAsync(null, new(customer, "Cobrança sem acervo", "", "Pix", initial, today, 20m, Operation: Guid.NewGuid()), ct);
        await Pay(manual, 20m);
        await cash.SaveAsync(null, new(Guid.NewGuid(), today, WorkshopCash.EntryIn, "Entrada sem item", "", 7m), ct);

        var products = await Read(RentalManagementReports.RevenueByProduct, previous, today);
        Assert.Equal(new object?[] { "Receita de caixa", 243.01m, 21.01m, 222m }, products.Sections[0].Rows[0].Cells);
        Assert.Equal(new object?[] { "Receita atribuída", 153.01m, 18.01m, 135m }, products.Sections[0].Rows[1].Cells);
        Assert.Equal(new object?[] { "Gerador", "Energia", 64.81m, 10.81m, 54m, "40,0%" }, ByName(products, "Gerador").Cells);
        Assert.Equal(36m, ByName(products, "Compressor").Cells[4]);
        Assert.Equal(45m, ByName(products, "Lavadora").Cells[4]);
        Assert.Equal(30m, Excluded(products, "Principal identificado apenas por categoria"));
        Assert.Equal(30m, Excluded(products, "Principal sem atribuição comprovada"));
        Assert.Equal(10m, Excluded(products, "Frete do orçamento"));
        Assert.Equal(10m, Excluded(products, "Acréscimos e demais componentes do acerto"));
        Assert.Equal(7m, Excluded(products, "Entradas avulsas"));

        var reversalDate = await Read(RentalManagementReports.RevenueByProduct, today, today);
        Assert.Equal(10.81m, ByName(reversalDate, "Gerador").Cells[3]);
        Assert.Equal(7.2m, ByName(reversalDate, "Compressor").Cells[3]);
        var before = await Read(RentalManagementReports.RevenueByProduct, previous, previous);
        Assert.Equal(10.81m, ByName(before, "Gerador").Cells[2]);

        var categories = await Read(RentalManagementReports.RevenueByCategory, previous, today);
        Assert.Equal(165m, categories.Sections[0].Rows[1].Cells[3]);
        Assert.Equal(75m, ByName(categories, "Limpeza").Cells[3]);
        Assert.DoesNotContain(categories.Sections[2].Rows, row => Equals(row.Cells[0], "Principal identificado apenas por categoria"));
        var filtered = await Read(RentalManagementReports.RevenueByCategory, previous, today, "limpeza");
        Assert.Equal(75m, Assert.Single(filtered.Sections[1].Rows).Cells[3]);
        Assert.Equal(165m, filtered.Sections[0].Rows[1].Cells[3]);
        Assert.Contains("75,00", Encoding.UTF8.GetString(RentalManagementReportOutput.Csv(filtered)));
        Assert.Contains("Limpeza", Encoding.Latin1.GetString(RentalManagementReportOutput.Pdf(filtered)));

        var popular = await Read(RentalManagementReports.Popular, previous, today);
        Assert.Equal(54m, Assert.Single(popular.Sections[0].Rows, row => Equals(row.Cells[0], "Gerador")).Cells[^1]);
        var consolidated = await Read(RentalManagementReports.Consolidated, previous, today);
        Assert.Equal(products.Sections[0].Rows[0].Cells[3], consolidated.Sections[0].Rows[1].Cells[1]);

        await new RentalLateCharges(db, admin, audit, product).SaveAsync(new(2m, 0m), ct);
        var charged = await Charge([compressor], 100m, 100m, late: true);
        await Pay(charged, 102m);
        var withFee = await Read(RentalManagementReports.RevenueByProduct, previous, today);
        Assert.Equal(136m, ByName(withFee, "Compressor").Cells[4]);
        Assert.Equal(2m, Excluded(withFee, "Multa e juros"));

        var matrix = await SignIn(db, "admin", companyId, main.BranchId);
        var otherBranch = await new CompanyService(db, matrix, new(db, matrix)).AddBranchAsync("Outra filial sem receita", "Contagem", ct);
        var other = await SignIn(db, "admin", companyId, otherBranch);
        var unrelated = await RentalReports(db, other, product).ReadAsync(RentalManagementReports.RevenueByProduct, previous, today, null, null, null,
            true, ct);
        Assert.Empty(unrelated.Sections[1].Rows);
        var tech = await SignIn(db, "tecnico");
        await Assert.ThrowsAsync<AccessDenied>(() => RentalReports(db, tech, product).ReadAsync(RentalManagementReports.RevenueByCategory,
            previous, today, null, null, null, true, ct));
        await transaction.RollbackAsync(ct);

        async Task<(Guid Id, string Code, string Name)> Asset(string code, string name, string category)
        {
            var id = await catalog.CreateAsync(new(code, name, "Equipamento de teste", null, null), ct);
            db.RentalAssetProfiles.Add(new RentalAssetProfile { Id = id, CompanyId = companyId, BranchId = branch, Category = category });
            await db.SaveChangesAsync(ct);
            return (id, code, name);
        }

        async Task<Guid> Charge((Guid Id, string Code, string Name)[] assets, decimal original, decimal amount,
            decimal[]? price = null, decimal discount = 0m, decimal freight = 0m, bool late = false)
        {
            var id = await work.CreateAsync(new("Locação fictícia", customer, null, today), ct);
            var order = await db.Orders.SingleAsync(row => row.Id == id, ct);
            order.Amount = amount;
            order.Closed = DateTimeOffset.UtcNow;
            db.Reservations.AddRange(assets.Select(asset => new Reservation { CompanyId = companyId, BranchId = branch, OrderId = id,
                Asset = asset.Code, Starts = initial, Ends = today, Active = false }));
            var exit = Entry(id, "saidas", JsonSerializer.Serialize(new { data = previous.ToString("yyyy-MM-dd") }));
            var fields = new Dictionary<string, string> {
                ["valor"] = original.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture),
                ["vencimento"] = (late ? today.AddDays(-1) : today).ToString("yyyy-MM-dd")
            };
            var bill = Entry(id, "receber", JsonSerializer.Serialize(fields));
            db.WorkEvents.AddRange(exit, bill);
            if (price is not null)
            {
                var lines = assets.Select((asset, i) => new RentalQuoteLine(asset.Id, asset.Code, asset.Name, Guid.NewGuid(), "TP-001", 1, initial,
                    new(1, 1, [], price[i], freight))).ToArray();
                var snapshot = new RentalQuoteSnapshot(lines, price.Sum(), freight, null, freight, RentalQuotes.FixedDiscount, discount, discount, original);
                db.RentalQuotes.Add(new RentalQuote { Id = Guid.NewGuid(), CompanyId = companyId, BranchId = branch, ClientUnitId = customer,
                    OwnerId = admin.User.Id, OrderId = id, Title = "Proposta aceita", State = RentalQuotes.Approved,
                    Snapshot = JsonSerializer.Serialize(snapshot), Starts = initial, Ends = today, Total = original, Created = DateTimeOffset.UtcNow });
            }
            var title = await WorkshopReceivables.AddFromBillingAsync(db, order, bill, fields, ct);
            await db.SaveChangesAsync(ct);
            return title;
        }

        WorkEvent Entry(Guid id, string stage, string values) => new()
        {
            CompanyId = companyId, BranchId = branch, OrderId = id, ActorId = admin.User.Id, OperationId = Guid.NewGuid(),
            Created = DateTimeOffset.UtcNow.AddDays(-10), Stage = stage, ResultVersion = 1, Values = values
        };

        Task<PayableOperation> Pay(Guid title, decimal value) => receipts.ReceiveAsync(title, new(Guid.NewGuid(), 1, today, value, "Pix", ""), ct);
        Task<RentalManagementReport> Read(string view, DateOnly from, DateOnly to, string? search = null) => report.ReadAsync(view, from, to, null,
            null, null, false, ct, selection: new(Search: search));
        static RentalReportRow ByName(RentalManagementReport report, string name) => Assert.Single(report.Sections[1].Rows, row => Equals(row.Cells[0], name));
        static object? Excluded(RentalManagementReport report, string name) => Assert.Single(report.Sections[2].Rows, row => Equals(row.Cells[0], name)).Cells[3];
    }
}
