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
    public async Task RentalDreSeparatesInvestmentsAndIdentifiesGrossMarginEbitdaAndNetResult()
    {
        var product = Products.Find("locacao")!;
        await using var db = Open(product.Slug);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var techId = (await SignIn(db, "tecnico")).User.Id;
        var head = await SignIn(db, "admin");
        var branch = await new CompanyService(db, head, new(db, head)).AddBranchAsync("Filial fictícia para DRE", "Contagem", ct);
        var admin = await SignIn(db, "admin", head.CompanyId, branch);
        var audit = new AccessService(db, admin);
        var today = RentalAvailability.Today;
        var client = await new CompanyService(db, admin, audit).AddClientAsync(new("Cliente fictício do DRE", null, "Rua de teste", "", ""), ct);
        var supplier = await new WorkshopSuppliers(db, admin, audit, product).SaveAsync(null, new("Fornecedor fictício do DRE"), ct);
        var receivables = new WorkshopReceivables(db, admin, audit, product);
        var payables = new WorkshopPayables(db, admin, audit, product);
        var purchases = new RentalPurchasing(db, admin, audit, product);
        var cash = new WorkshopCash(db, admin, audit, product);
        var categories = new RentalFinancialCategories(db, admin, audit, product);
        var reports = RentalReports(db, admin, product);
        var financialIncome = await categories.SaveAsync(null, new("Rendimento fictício", RentalFinancialCategories.Income, "",
            Operation: Guid.NewGuid(), DreLine: RentalDreLines.FinancialIncome), ct);
        var outside = await categories.SaveAsync(null, new("Transferência fictícia", RentalFinancialCategories.Income, "",
            Operation: Guid.NewGuid(), DreLine: RentalDreLines.Outside), ct);
        await Assert.ThrowsAsync<InvalidData>(() => categories.SaveAsync(null, new("Grupo inválido", RentalFinancialCategories.Income, "",
            DreLine: RentalDreLines.OperatingExpense), ct));
        await receivables.SaveAsync(null, new(client, "Aluguel fictício", "", "Pix", today, today, 1000m, Operation: Guid.NewGuid()), ct);
        await cash.SaveAsync(null, new(Guid.NewGuid(), today, WorkshopCash.EntryIn, "Receita financeira fictícia", "", 30m, FinancialCategoryId: financialIncome), ct);
        await cash.SaveAsync(null, new(Guid.NewGuid(), today, WorkshopCash.EntryIn, "Crédito fora do resultado", "", 25m, FinancialCategoryId: outside), ct);
        await Payable("Deduções", 100m, RentalDreLines.Deductions);
        await Payable("Custos diretos", 295m, RentalDreLines.DirectCost);
        await Payable("Despesas operacionais", 120m, RentalDreLines.OperatingExpense);
        await Payable("Despesas financeiras", 40m, RentalDreLines.FinancialExpense);
        await Payable("Tributos sobre o lucro", 20m, RentalDreLines.ProfitTax);
        var unclassified = await Payable("Conta a classificar", 15m, null);
        var purchase = await purchases.SaveAsync(null, new(Guid.NewGuid(), 0, supplier, today, today.AddDays(1), null,
            [new("Equipamento fictício", 1, 100m, true), new("Peça fictícia", 1, 5m, false)]), ct);
        await purchases.ConfirmAsync(purchase, 1, ct);
        var items = (await purchases.GetAsync(purchase, ct)).Items;
        await purchases.ReceiveAsync(purchase, items[0].Id, new(Guid.NewGuid(), 2, today, 1, null, ["EQ-DRE-01"]), ct);
        await purchases.ReceiveAsync(purchase, items[1].Id, new(Guid.NewGuid(), 3, today, 1, null, []), ct);
        await Payable("Compra mista fictícia", 105m, RentalDreLines.DirectCost, purchase);
        var input = new RentalDreAdjustmentInput(Guid.NewGuid(), today, "Depreciação", true, "Acervo fictício", 50m);
        var adjustment = await reports.SaveDreAdjustmentAsync(null, input, ct);
        Assert.Equal(adjustment, await reports.SaveDreAdjustmentAsync(null, input, ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => reports.SaveDreAdjustmentAsync(null, input with { Amount = 55m }, ct));
        await reports.SaveDreAdjustmentAsync(null, new(Guid.NewGuid(), today, "Amortização", false, "Ativo intangível fictício", 10m), ct);
        var payment = await payables.PayAsync(unclassified, 1, new(Guid.NewGuid(), 1, today, 15m, "Pix", null), ct);

        var report = await Read(reports);
        Assert.Equal(900m, Metric(report, "Receita operacional líquida"));
        Assert.Equal(550m, Metric(report, "Resultado bruto"));
        Assert.StartsWith("61,11", Assert.IsType<string>(Metric(report, "Margem bruta")));
        Assert.Equal(-15m, Metric(report, "Despesas a classificar"));
        Assert.Equal(405m, Metric(report, "Resultado operacional"));
        Assert.Equal(60m, Metric(report, "Depreciação e amortização incluídas"));
        Assert.Equal(465m, Metric(report, "EBITDA"));
        Assert.Equal(375m, Metric(report, "Resultado líquido"));
        Assert.Equal(100m, Assert.Single(report.Sections[2].Rows, row => Equals(row.Cells[0], "Investimentos em acervo")).Cells[1]);
        Assert.Equal(360m, report.Sections[2].Rows[0].Cells[1]);
        Assert.Contains("sujeitos à revisão", report.Criterion);
        Assert.Contains("\"EBITDA\";465,00", Encoding.UTF8.GetString(RentalManagementReportOutput.Csv(report)));
        Assert.Contains("375,00", Encoding.Latin1.GetString(RentalManagementReportOutput.Pdf(report)));

        await Assert.ThrowsAsync<ConcurrentEdit>(() => payables.ClassifyDreAsync(unclassified, 1, RentalDreLines.DirectCost, ct));
        await payables.ClassifyDreAsync(unclassified, 2, RentalDreLines.DirectCost, ct);
        var payable = await payables.GetAsync(unclassified, ct);
        Assert.Equal(payment.Id, Assert.Single(payable.Payments).Id);
        Assert.Equal(15m, payable.Parts[0].Paid);
        var confirmed = await Read(reports);
        Assert.Equal(535m, Metric(confirmed, "Resultado bruto"));
        Assert.Equal(465m, Metric(confirmed, "EBITDA"));
        Assert.DoesNotContain("sujeitos à revisão", confirmed.Criterion);

        await reports.SetDreAdjustmentActiveAsync(adjustment, 1, false, ct);
        Assert.Equal(425m, Metric(await Read(reports), "Resultado líquido"));
        Assert.Equal(465m, Metric(await Read(reports), "EBITDA"));
        await reports.SetDreAdjustmentActiveAsync(adjustment, 2, true, ct);
        Assert.Equal(375m, Metric(await Read(reports), "Resultado líquido"));
        var cashResult = await cash.ReportAsync(today, today, null, null, false, ct);
        Assert.Equal(40m, cashResult.Closing - cashResult.Opening);

        db.Memberships.Add(new() { CompanyId = head.CompanyId, BranchId = branch, AccountId = techId, Role = Roles.Technician,
            Permissions = [Permission.Reports, Permission.Finance] });
        await db.SaveChangesAsync(ct);
        var tech = await SignIn(db, "tecnico", head.CompanyId, branch);
        var readOnly = RentalReports(db, tech, product);
        Assert.Equal(375m, Metric(await Read(readOnly), "Resultado líquido"));
        await Assert.ThrowsAsync<AccessDenied>(() => readOnly.SaveDreAdjustmentAsync(null, input with { Operation = Guid.NewGuid() }, ct));
        var alternate = await SignIn(db, "admin", head.CompanyId, head.BranchId);
        await Assert.ThrowsAsync<MissingRecord>(() => RentalReports(db, alternate, product).ReadDreAdjustmentAsync(adjustment, ct));

        Task<Guid> Payable(string description, decimal amount, string? line, Guid? purchaseId = null) =>
            payables.SaveAsync(null, new(supplier, purchaseId, description, "", today, [new(today.AddDays(1), amount)], Operation: Guid.NewGuid(), DreLine: line), ct);
        Task<RentalManagementReport> Read(RentalManagementReports service) =>
            service.ReadAsync(RentalManagementReports.Dre, today, today, null, null, null, true, ct);
        static object? Metric(RentalManagementReport data, string name) =>
            Assert.Single(data.Sections[0].Rows, row => Equals(row.Cells[0], name)).Cells[1];
    }
}
