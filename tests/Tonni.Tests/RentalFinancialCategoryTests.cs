using System.Data;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task RentalFinancialCategoriesPreserveRecordedLabelsAndGroupMovementsByTheirStableCategory()
    {
        var product = Products.Find("locacao")!;
        await using var db = Open(product.Slug);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var matrix = await SignIn(db, "admin");
        var company = new CompanyService(db, matrix, new(db, matrix));
        var local = await company.AddBranchAsync("Filial fictícia de categorias", "Contagem", ct);
        var admin = await SignIn(db, "admin", matrix.CompanyId, local);
        var audit = new AccessService(db, admin);
        var cash = new WorkshopCash(db, admin, audit, product);
        var categories = new RentalFinancialCategories(db, admin, audit, product);
        var reports = RentalReports(db, admin, product);
        var income = new RentalFinancialCategoryInput("Serviços adicionais", RentalFinancialCategories.Income, "Receita complementar", Operation: Guid.NewGuid());
        var expense = new RentalFinancialCategoryInput("Consumo de oficina", RentalFinancialCategories.Expense, "Custo direto", Operation: Guid.NewGuid());
        await Assert.ThrowsAsync<InvalidData>(() => categories.SaveAsync(null, income with { Name = "frete" }, ct));
        var category = await categories.SaveAsync(null, income, ct);
        Assert.Equal(category, await categories.SaveAsync(null, income, ct));
        await Assert.ThrowsAsync<InvalidData>(() => categories.SaveAsync(null, income with { Operation = Guid.NewGuid() }, ct));
        var outCategory = await categories.SaveAsync(null, expense, ct);
        Assert.True((await categories.ListAsync(null, false, 1, 1, ct)).HasNext);

        var today = RentalAvailability.Today;
        var prior = WorkshopCash.ThisMonth.AddDays(-1);
        var first = new WorkshopCashInput(Guid.NewGuid(), prior, WorkshopCash.EntryIn, "Receita anterior", "", 100m, FinancialCategoryId: category);
        Assert.Equal(income.Name, (await cash.PreviewEntryAsync(null, first, ct)).Category);
        await Assert.ThrowsAsync<InvalidData>(() => cash.SaveAsync(null, first with { FinancialCategoryId = outCategory }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => cash.SaveAsync(null, first with { Category = WorkshopCash.RentalIncome }, ct));
        var entry = await cash.SaveAsync(null, first, ct);
        var closing = await cash.PreviewAsync(WorkshopCash.MonthOf(prior), ct);
        var sealedMonth = await cash.CloseAsync(closing.Month, Guid.NewGuid(), closing.Fingerprint, ct);
        await Assert.ThrowsAsync<InvalidData>(() => categories.SaveAsync(category, income with { Kind = RentalFinancialCategories.Expense, Version = 1 }, ct));
        var renamed = "Serviços de apoio";
        await categories.SaveAsync(category, income with { Name = renamed, Version = 1 }, ct);
        Assert.Equal(entry, await cash.SaveAsync(null, first, ct));
        Assert.Equal(income.Name, Assert.Single((await cash.ClosingAsync(sealedMonth, false, ct)).Report.Lines).Category);
        var second = first with { Operation = Guid.NewGuid(), Day = today, Amount = 20m, Description = "Receita atual" };
        var recent = await cash.SaveAsync(null, second, ct);
        await cash.SaveAsync(null, second with { Operation = Guid.NewGuid(), Amount = 30m, Kind = WorkshopCash.EntryOut, FinancialCategoryId = outCategory }, ct);
        await cash.SaveAsync(null, second with { Operation = Guid.NewGuid(), Amount = 7m, FinancialCategoryId = null }, ct);

        var report = await cash.ReportAsync(today, today, null, null, true, ct, category.ToString("D"));
        Assert.Equal(100m, report.Opening);
        Assert.Equal(120m, report.Closing);
        Assert.Equal(20m, report.Incoming);
        Assert.Equal(0m, report.Outgoing);
        Assert.Equal(renamed, Assert.Single(report.Lines).Category);
        Assert.Equal(2, (await categories.ReadAsync(category, ct)).Entries);
        var dre = await reports.ReadAsync(RentalManagementReports.Dre, prior, today, null, null, null, false, ct);
        Assert.Contains(dre.Sections[1].Rows, line => Equals(line.Cells[1], renamed) && Equals(line.Cells[2], 120m));
        Assert.DoesNotContain(dre.Sections[1].Rows, line => Equals(line.Cells[1], income.Name));
        Assert.Contains(dre.Sections[1].Rows, line => Equals(line.Cells[1], expense.Name) && Equals(line.Cells[2], -30m));
        var revenue = await reports.ReadAsync(RentalManagementReports.Revenue, prior, today, null, null, null, false, ct);
        Assert.Equal(new object?[] { "Total", 0m, 127m, 127m, 0m }, revenue.Sections[0].Rows[^1].Cells);

        await Assert.ThrowsAsync<ConcurrentEdit>(() => categories.SetActiveAsync(category, 1, false, ct));
        await categories.SetActiveAsync(category, 2, false, ct);
        Assert.DoesNotContain(await categories.EntryChoicesAsync(null, ct), choice => choice.Value == category.ToString("D"));
        Assert.Contains(await categories.FiltersAsync(ct), choice => choice.Value == category.ToString("D") && !choice.Active);
        await Assert.ThrowsAsync<InvalidData>(() => cash.SaveAsync(null, second with { Operation = Guid.NewGuid() }, ct));
        await cash.SaveAsync(recent, second with { Version = 1, Description = "Revisão descritiva" }, ct);
        Assert.Equal(renamed, (await cash.EntryAsync(recent, ct)).Line.Category);
        await categories.SetActiveAsync(category, 3, true, ct);
        await cash.CancelAsync(recent, 2, true, "Registro fictício a conferir", ct);
        Assert.Equal(recent, Assert.Single(await cash.CancelledAsync(today, today, ct, category: category.ToString("D"))).Id);
        Assert.Empty(await cash.CancelledAsync(today, today, ct, category: outCategory.ToString("D")));

        var other = await SignIn(db, "admin", matrix.CompanyId, matrix.BranchId);
        var otherCash = new WorkshopCash(db, other, new(db, other), product);
        await Assert.ThrowsAsync<InvalidData>(() => otherCash.ReportAsync(today, today, null, null, false, ct, category.ToString("D")));
        await Assert.ThrowsAsync<InvalidData>(() => otherCash.SaveAsync(null, second with { Operation = Guid.NewGuid() }, ct));
        var tech = await SignIn(db, "tecnico");
        await Assert.ThrowsAsync<AccessDenied>(() => new RentalFinancialCategories(db, tech, new(db, tech), product).FiltersAsync(ct));
        await transaction.RollbackAsync(ct);
    }
}
