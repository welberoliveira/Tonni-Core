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
    public async Task RentalAdditionalReportsPreserveTheSelectedRowsAndTheRecipientsFinancialScope()
    {
        var product = Products.Find("locacao")!;
        await using var db = Open(product.Slug);
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var matrix = await SignIn(db, "admin");
        var branch = await new CompanyService(db, matrix, new(db, matrix)).AddBranchAsync("Filial fictícia de relatórios", "Contagem", ct);
        var admin = await SignIn(db, "admin", matrix.CompanyId, branch);
        var audit = new AccessService(db, admin);
        var company = new CompanyService(db, admin, audit);
        var report = RentalReports(db, admin, product);
        var clock = new ScheduledReportClock(new(2026, 2, 1, 10, 0, 0, TimeSpan.Zero));
        var schedules = new RentalReportSchedules(db, admin, audit, product, report, clock);
        var date = new DateOnly(2026, 1, 12);
        var stamp = Guid.NewGuid().ToString("N")[..10];
        var person = new Account { Issuer = "teste", Subject = stamp, Name = "Destinatário fictício de indicadores", Email = $"indicador-{stamp}@example.invalid" };
        var member = new Membership { AccountId = person.Id, CompanyId = admin.CompanyId, BranchId = branch,
            Role = Roles.Administrator, Permissions = [Permission.Reports] };
        db.AddRange(person, member, new Credential { AccountId = person.Id, Login = $"indicador-{stamp}", Email = person.Email, EmailVerified = true });
        await db.SaveChangesAsync(ct);

        var cash = new WorkshopCash(db, admin, audit, product);
        var accounts = new RentalCashAccounts(db, admin, audit, product);
        var bank = await accounts.SaveAsync(null, new("Banco do teste", "Bancária"), ct);
        await cash.SaveAsync(null, new(Guid.NewGuid(), date, WorkshopCash.EntryIn, "Aporte principal fictício", "", 61m), ct);
        await cash.SaveAsync(null, new(Guid.NewGuid(), date, WorkshopCash.EntryIn, "Aporte de outra conta", "", 39m, CashAccountId: bank), ct);
        var category = (await report.FilterOptionsAsync(ct)).Categories.First(item => item.Value == WorkshopCash.RentalIncome).Value;
        var client = await company.AddClientAsync(new("Cliente fictício da cobrança", null, "Endereço fictício", "", ""), ct);
        var another = await company.AddClientAsync(new("Outro cliente fictício", null, "Endereço fictício", "", ""), ct);
        var receipts = new WorkshopReceivables(db, admin, audit, product);
        await receipts.SaveAsync(null, new(client, "Cobrança incluída", null, null, date, date, 95m, Operation: Guid.NewGuid()), ct);
        await receipts.SaveAsync(null, new(another, "Cobrança excluída", null, null, date, date, 99m, Operation: Guid.NewGuid()), ct);
        var supplier = await new WorkshopSuppliers(db, admin, audit, product).SaveAsync(null, new("Fornecedor fictício"), ct);
        await new WorkshopPayables(db, admin, audit, product).SaveAsync(null,
            new(supplier, null, "Despesa incluída", null, date, [new(date, 48m)], Operation: Guid.NewGuid()), ct);

        var scenarios = new (string View, Guid Recipient, RentalReportSelection? Filters, string Text, string Excluded)[]
        {
            (RentalManagementReports.CashJournal, admin.User.Id, new(Movement: WorkshopCash.EntryIn, Category: category, CashAccount: Guid.Empty),
                "Aporte principal fictício", "Aporte de outra conta"),
            (RentalManagementReports.Receivables, admin.User.Id, new(Client: client, TitleStatus: WorkshopPayables.Overdue),
                "Cobrança incluída", "Cobrança excluída"),
            (RentalManagementReports.Payables, admin.User.Id, new(Search: "incluída", TitleStatus: WorkshopPayables.Overdue),
                "Despesa incluída", "Cobrança excluída"),
            (RentalManagementReports.Indicators, person.Id, null, "Concluídas", "Faturamento")
        };

        foreach (var scenario in scenarios)
        {
            var input = new RentalReportScheduleInput(scenario.View, scenario.View, RentalReportSchedules.Monthly, 1, new(8, 0), "csv",
                scenario.Recipient, Operation: Guid.NewGuid(), Selection: scenario.Filters);
            var preview = await schedules.PreviewAsync(input, ct);
            Assert.Equal(scenario.View != RentalManagementReports.Indicators, preview.IncludesAmounts);
            var id = await schedules.SaveAsync(null, input, ct);
            Assert.Equal(id, await schedules.SaveAsync(null, input, ct));
            var stored = (await schedules.ReadAsync(id, 1, ct)).Input;
            Assert.Equal(scenario.Filters, stored.Selection);
            var plans = await db.Jobs.Where(row => row.BranchId == branch && row.Kind == RentalReportSchedules.PlanJob).ToArrayAsync(ct);
            Assert.Single(plans, row => row.Payload.Contains(id.ToString("D")) && row.Available == preview.Next);
            var data = await report.ReadAsync(stored.View, preview.From, preview.To, null, null, null, true, ct,
                includeAmounts: preview.IncludesAmounts, selection: stored.Selection);
            var csv = Encoding.UTF8.GetString(RentalManagementReportOutput.Csv(data));
            Assert.Contains(scenario.Text, csv);
            Assert.DoesNotContain(scenario.Excluded, csv);
        }
        await Assert.ThrowsAsync<AccessDenied>(() => schedules.PreviewAsync(new("Somente relatório", RentalManagementReports.CashJournal,
            RentalReportSchedules.Monthly, 1, new(8, 0), "csv", person.Id), ct));
        await Assert.ThrowsAsync<MissingRecord>(() => schedules.PreviewAsync(new("Conta de outra filial", RentalManagementReports.CashJournal,
            RentalReportSchedules.Monthly, 1, new(8, 0), "csv", admin.User.Id, Selection: new(CashAccount: Guid.NewGuid())), ct));
        await tx.RollbackAsync(ct);
    }
}
