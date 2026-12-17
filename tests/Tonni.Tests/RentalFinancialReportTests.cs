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
    public async Task RentalFinancialReportsReconcileEffectiveMovementsForecastsAndPreservedClosingRevisions()
    {
        await using var db = Open("locacao");
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var product = Products.Find("locacao")!;
        var matrix = await SignIn(db, "admin");
        var branch = await new CompanyService(db, matrix, new(db, matrix)).AddBranchAsync("Filial fictícia de conciliação", "Contagem", ct);
        var admin = await SignIn(db, "admin", matrix.CompanyId, branch);
        var audit = new AccessService(db, admin);
        var company = new CompanyService(db, admin, audit);
        var cash = new WorkshopCash(db, admin, audit, product);
        var accounts = new RentalCashAccounts(db, admin, audit, product);
        var receivables = new WorkshopReceivables(db, admin, audit, product);
        var payables = new WorkshopPayables(db, admin, audit, product);
        var supplier = await new WorkshopSuppliers(db, admin, audit, product).SaveAsync(null, new("Fornecedor fictício de giro"), ct);
        var customer = await company.AddClientAsync(new("Locatário do caixa", null, "Rua de teste", "", ""), ct);
        var bank = await accounts.SaveAsync(null, new("Banco fictício", "Bancária"), ct);
        var today = RentalAvailability.Today;
        var prior = today.AddDays(-7);
        var previousMonth = WorkshopCash.MonthOf(today).AddMonths(-1);
        var reports = RentalReports(db, admin, product);

        await cash.SaveAsync(null, new(Guid.NewGuid(), prior, WorkshopCash.EntryIn, "Aporte fictício", "", 300m, CashAccountId: bank), ct);
        await cash.SaveAsync(null, new(Guid.NewGuid(), today, WorkshopCash.EntryOut, "Material fictício", "", 15m,
            Category: "Despesa operacional", SupplierId: supplier, CashAccountId: bank), ct);
        var payable = await SavePayable(today.AddDays(7), 75m);
        var payment = await payables.PayAsync(payable, 1, new(Guid.NewGuid(), 1, prior, 30m, "Pix", "", bank), ct);
        await payables.ReverseAsync(payable, payment.Id, new(Guid.NewGuid(), 2, "Estorno fictício"), ct);
        await payables.PayAsync(payable, 1, new(Guid.NewGuid(), 3, today, 5m, "Pix", "", bank), ct);
        await SavePayable(today.AddDays(-1), 25m);
        await SavePayable(today.AddDays(61), 46m);
        var cancelledPayable = await SavePayable(today.AddDays(7), 999m);
        await payables.CancelAsync(cancelledPayable, 1, "Cancelamento fictício", ct);

        var title = await SaveReceipt(today.AddDays(7), 100m);
        var original = await receivables.ReceiveAsync(title, new(Guid.NewGuid(), 1, prior, 40m, "Pix", "", CashAccountId: bank), ct);
        await receivables.ReverseAsync(title, original.Id, new(Guid.NewGuid(), 2, "Reversão fictícia"), ct);
        await receivables.ReceiveAsync(title, new(Guid.NewGuid(), 3, today, 20m, "Pix", "", CashAccountId: bank), ct);
        await SaveReceipt(today.AddDays(-1), 50m);
        await SaveReceipt(today.AddDays(30), 30m);
        await SaveReceipt(today.AddDays(60), 60m);
        await SaveReceipt(today.AddDays(90), 90m);
        var cancelledReceipt = await SaveReceipt(today.AddDays(5), 500m);
        await receivables.SetCancelledAsync(cancelledReceipt, 1, true, "Cancelamento fictício", ct);

        var firstClosing = await cash.PreviewAsync(previousMonth, ct);
        var closingId = await cash.CloseAsync(previousMonth, Guid.NewGuid(), firstClosing.Fingerprint, ct);
        await cash.ReopenAsync(closingId, "Despesa identificada após a conferência", ct);
        await cash.SaveAsync(null, new(Guid.NewGuid(), previousMonth.AddDays(2), WorkshopCash.EntryOut, "Correção após reabertura", "", 13m), ct);
        var secondClosing = await cash.PreviewAsync(previousMonth, ct);
        var secondId = await cash.CloseAsync(previousMonth, Guid.NewGuid(), secondClosing.Fingerprint, ct);

        var statement = await Read(RentalManagementReports.Consolidated, prior, today);
        Assert.Equal(new object?[] { "Competência", 630m, 161m, 469m }, statement.Sections[0].Rows[0].Cells);
        Assert.Equal(new object?[] { "Caixa", 320m, 20m, 300m }, statement.Sections[0].Rows[1].Cells);
        Assert.Equal(new object?[] { -13m, 300m, 287m }, Assert.Single(statement.Sections[1].Rows).Cells);

        var receiptsReport = await Read(RentalManagementReports.DetailedRevenue, prior, today, new(CashAccount: bank));
        Assert.Equal(new object?[] { 360m, 40m, 320m }, Assert.Single(receiptsReport.Sections[0].Rows).Cells);
        Assert.Contains(receiptsReport.Sections[1].Rows, row => Equals(row.Cells[6], "Estornado") && Equals(row.Cells[13], 40m));
        var byClient = await Read(RentalManagementReports.DetailedRevenue, prior, today,
            new(Search: "locatario do caixa", Client: customer, Movement: WorkshopCash.ReverseReceipt, CashAccount: bank));
        var reversal = Assert.Single(byClient.Sections[1].Rows);
        Assert.Equal($"/contas-a-receber/{title:D}", reversal.Path);
        Assert.Equal(-40m, reversal.Cells[10]);
        Assert.Equal(-40m, reversal.Cells[13]);

        var detailed = await Read(RentalManagementReports.DetailedExpenses, prior, today.AddDays(8), new(TitleStatus: WorkshopPayables.Partial));
        var expense = Assert.Single(detailed.Sections[0].Rows);
        Assert.Equal(75m, expense.Cells[8]);
        Assert.Equal(5m, expense.Cells[9]);
        Assert.Equal(70m, expense.Cells[10]);
        Assert.Contains(detailed.Sections[1].Rows, row => Equals(row.Cells[3], "Material fictício") && Equals(row.Cells[6], 15m));

        var horizons = new[] { (Days: 30, Incoming: 110m, Outgoing: 70m, Balance: 327m),
            (Days: 60, Incoming: 170m, Outgoing: 70m, Balance: 387m), (Days: 90, Incoming: 260m, Outgoing: 116m, Balance: 431m) };
        foreach (var item in horizons)
        {
            var forecast = await Read(RentalManagementReports.CashForecast, prior, prior, new(ForecastDays: item.Days));
            Assert.Equal((today, today.AddDays(item.Days)), (forecast.Filter.From, forecast.Filter.To));
            Assert.Equal(new object?[] { 287m, item.Incoming, item.Outgoing, item.Balance }, Assert.Single(forecast.Sections[0].Rows).Cells);
            Assert.Equal(new object?[] { 50m, 25m }, Assert.Single(forecast.Sections[1].Rows).Cells);
            Assert.Equal(item.Balance, forecast.Sections[2].Rows[^1].Cells[^1]);
            Assert.Equal(forecast.Filter.To, forecast.Sections[2].Rows[^1].Cells[1]);
        }
        await Assert.ThrowsAsync<InvalidData>(() => Read(RentalManagementReports.CashForecast, today, today, new(ForecastDays: 31)));

        var closing = await Read(RentalManagementReports.MonthlyClose, previousMonth.AddDays(2), previousMonth.AddDays(4));
        Assert.Equal(new[] { $"/fechamentos/{secondId:D}", $"/fechamentos/{closingId:D}" }, closing.Sections[0].Rows.Select(row => row.Path));
        Assert.Equal("Fechada", closing.Sections[0].Rows[0].Cells[3]);
        Assert.Equal("Reaberta", closing.Sections[0].Rows[1].Cells[3]);
        Assert.Equal(secondClosing.Report.Closing, closing.Sections[0].Rows[0].Cells[9]);
        Assert.Equal(firstClosing.Report.Closing, closing.Sections[0].Rows[1].Cells[9]);
        Assert.Contains("Reaberta", Encoding.UTF8.GetString(RentalManagementReportOutput.Csv(closing)));
        Assert.Contains("Movimentos das receitas", Encoding.Latin1.GetString(RentalManagementReportOutput.Pdf(receiptsReport)));

        await new RentalLateCharges(db, admin, audit, product).SaveAsync(new(2m, 0m), ct);
        var late = await SaveReceipt(today.AddDays(-1), 100m);
        await receivables.ReceiveAsync(late, new(Guid.NewGuid(), 1, today, 12m, "Pix", ""), ct);
        var encargo = Assert.Single((await Read(RentalManagementReports.DetailedRevenue, today, today,
            new(Search: "Cobrança fictícia", CashAccount: Guid.Empty))).Sections[1].Rows);
        Assert.Equal(new object?[] { 10m, 2m, 0m, 12m }, encargo.Cells.Skip(10));

        var other = await SignIn(db, "admin", matrix.CompanyId, matrix.BranchId);
        await Assert.ThrowsAsync<MissingRecord>(() => RentalReports(db, other, product).ReadAsync(RentalManagementReports.DetailedRevenue, prior, today,
            null, null, null, false, ct, selection: new(Client: customer)));
        var tech = await SignIn(db, "tecnico");
        await Assert.ThrowsAsync<AccessDenied>(() => RentalReports(db, tech, product).ReadAsync(RentalManagementReports.CashForecast,
            null, null, null, null, null, false, ct));
        await tx.RollbackAsync(ct);

        Task<Guid> SaveReceipt(DateOnly due, decimal amount) => receivables.SaveAsync(null,
            new(customer, "Cobrança fictícia", "", "Pix", prior, due, amount, Operation: Guid.NewGuid()), ct);
        Task<Guid> SavePayable(DateOnly due, decimal amount) => payables.SaveAsync(null,
            new(supplier, null, "Fornecedor de teste", "", prior, [new(due, amount)], Operation: Guid.NewGuid()), ct);
        Task<RentalManagementReport> Read(string view, DateOnly from, DateOnly to, RentalReportSelection? filters = null) =>
            reports.ReadAsync(view, from, to, null, null, null, false, ct, selection: filters);
    }
}
