using System.Data;
using Microsoft.EntityFrameworkCore;
using MySql.Data.MySqlClient;
using Tonni.Application;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task ClimateFinancialCategoriesPreserveSnapshotsAndTypeAcrossFinancialFlows()
    {
        var product = Products.Find("climatizacao")!;
        await using var db = Open(product.Slug);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var technician = await SignIn(db, "tecnico");
        var admin = await SignIn(db, "admin", technician.CompanyId, technician.BranchId);
        var audit = new AccessService(db, admin);
        var billing = new ClimateBilling(db, admin, audit, product);
        var categories = new ClimateFinancialCategories(db, admin, audit, product);
        var stamp = Guid.NewGuid().ToString("N")[..8];
        var name = "Categoria de teste " + stamp;
        var changedName = "Categoria revisada " + stamp;
        var client = await new CompanyService(db, admin, audit).AddClientAsync(new("Cliente categoria " + stamp, null, "Rua fictícia", "", ""), ct);
        var today = ClimateAgenda.LocalDay(DateTimeOffset.UtcNow);
        var start = new DateOnly(today.Year - 1, 1, 15);
        var credit = new ClimateFinancialCategoryInput(Guid.NewGuid(), 0, ClimateBilling.Income, name);
        var incomeCategory = await categories.SaveAsync(null, credit, ct);
        Assert.Equal(incomeCategory, await categories.SaveAsync(null, credit, ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => categories.SaveAsync(null, credit with { Name = changedName }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => categories.SaveAsync(null, credit with { Operation = Guid.NewGuid(), Name = name.ToUpperInvariant() }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => categories.SaveAsync(null, credit with { Operation = Guid.NewGuid(), Name = ClimateBilling.ClosingCategory }, ct));
        var expenseCategory = await categories.SaveAsync(null, credit with { Operation = Guid.NewGuid(), Kind = ClimateBilling.Expense }, ct);
        await Assert.ThrowsAsync<InvalidData>(() => categories.SaveAsync(incomeCategory, credit with { Version = 1, Kind = ClimateBilling.Expense }, ct));

        var outsideUnit = admin.Units.First(unit => unit.Administrator && unit.BranchId != admin.BranchId);
        var otherAccess = await SignIn(db, "admin", outsideUnit.CompanyId, outsideUnit.BranchId);
        var outside = new ClimateFinancialCategories(db, otherAccess, new(db, otherAccess), product);
        var foreignCategory = await outside.SaveAsync(null, credit with { Operation = Guid.NewGuid() }, ct);
        await Assert.ThrowsAsync<MissingRecord>(() => outside.ReadAsync(incomeCategory, ct));
        Assert.DoesNotContain(await outside.ListAsync(stamp, false, ct), row => row.Id == incomeCategory);
        var restricted = new ClimateFinancialCategories(db, technician, new(db, technician), product);
        await Assert.ThrowsAsync<AccessDenied>(() => restricted.EntryChoicesAsync(ct));
        await Assert.ThrowsAsync<AccessDenied>(() => restricted.SaveAsync(null, credit, ct));

        var input = new ClimateBillInput(Guid.NewGuid(), client, null, null, ClimateBilling.Income, "Recebimento de teste " + stamp,
            today, 75m, CategoryId: incomeCategory);
        await Assert.ThrowsAsync<InvalidData>(() => billing.SaveAsync(null, input with { CategoryId = expenseCategory }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => billing.SaveAsync(null, input with { CategoryId = foreignCategory }, ct));
        var manual = await billing.SaveAsync(null, input, ct);
        Assert.Equal(manual, await billing.SaveAsync(null, input, ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => billing.SaveAsync(null, input with { CategoryId = null }, ct));
        var wrongCategory = db.ClimateBills.Where(row => row.Id == manual);
        var badKey = await Assert.ThrowsAsync<MySqlException>(() => wrongCategory.ExecuteUpdateAsync(
            update => update.SetProperty(row => row.FinancialCategoryId, expenseCategory), ct));
        Assert.Equal(1452, badKey.Number);

        var recurring = new ClimateRecurrenceInput(Guid.NewGuid(), client, ClimateBilling.Income, "Recorrência de teste " + stamp,
            null, 30m, "Mês", 15, start, start.AddMonths(2), true, CategoryId: incomeCategory);
        await Assert.ThrowsAsync<InvalidData>(() => billing.SaveRecurrenceAsync(null, recurring with { CategoryId = expenseCategory }, ct));
        var plan = await billing.SaveRecurrenceAsync(null, recurring, ct);
        Assert.Equal(plan, await billing.SaveRecurrenceAsync(null, recurring, ct));
        var legacy = await billing.SaveRecurrenceAsync(null, recurring with { Operation = Guid.NewGuid(), CategoryId = null,
            Category = "Categoria anterior", Automatic = false }, ct);
        await billing.SaveRecurrenceAsync(legacy, recurring with { CategoryId = null, Automatic = false, Version = 1 }, ct);
        Assert.Equal("Categoria anterior", (await billing.RecurrenceAsync(legacy, ct)).Plan.Category);

        await categories.SaveAsync(incomeCategory, credit with { Version = 1, Name = changedName }, ct);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => categories.SetActiveAsync(incomeCategory, 1, false, ct));
        var renamed = await billing.SaveAsync(null, input with { Operation = Guid.NewGuid() }, ct);
        Assert.Equal(changedName, (await billing.GetAsync(renamed, ct)).Bill.Category);
        await categories.SetActiveAsync(incomeCategory, 2, false, ct);
        Assert.DoesNotContain(await categories.EntryChoicesAsync(ct), row => row.Id == incomeCategory);
        Assert.Equal(incomeCategory, Assert.Single(await categories.ListAsync(stamp, true, ct)).Id);
        Assert.Contains((await billing.DirectoryAsync(new(Category: incomeCategory), ct)).Categories,
            row => row.Id == incomeCategory && !row.Active);
        await Assert.ThrowsAsync<InvalidData>(() => billing.SaveAsync(null, input with { Operation = Guid.NewGuid() }, ct));

        var recurringView = (await billing.RecurrenceAsync(plan, ct)).Plan;
        var job = await db.Jobs.AsNoTracking().SingleAsync(row => row.Id == recurringView.JobId, ct);
        var generated = Assert.IsType<Guid>(await billing.ProcessRecurrenceAsync(job, ct));
        Assert.True((await billing.GetAsync(generated, ct)).Bill.Automatic);
        var next = await billing.GenerateRecurrenceAsync(plan, recurringView.Version, start.AddMonths(1), ct);
        foreach (var bill in new[] { manual, generated, next })
        {
            var view = (await billing.GetAsync(bill, ct)).Bill;
            Assert.Equal(incomeCategory, view.CategoryId);
            Assert.Equal(name, view.Category);
        }

        await billing.SaveAsync(manual, input with { CategoryId = null, Version = 1, Amount = 76m }, ct);
        Assert.Equal(incomeCategory, (await billing.GetAsync(manual, ct)).Bill.CategoryId);
        await billing.SaveAsync(renamed, input with { CategoryId = Guid.Empty, Version = 1 }, ct);
        Assert.Null((await billing.GetAsync(renamed, ct)).Bill.CategoryId);
        var byCategory = await billing.DirectoryAsync(new(Category: incomeCategory), ct);
        var exported = await billing.ReadListAsync(new(Category: incomeCategory), true, ct);
        Assert.Equal(3, byCategory.Total);
        Assert.Equal(byCategory.Rows.Select(row => row.Id), exported.Select(row => row.Id));
        Assert.All(exported, row => Assert.Equal(name, row.Category));
        await categories.SetActiveAsync(incomeCategory, 3, true, ct);
        Assert.Contains(await categories.EntryChoicesAsync(ct), row => row.Id == incomeCategory && row.Name == changedName);
        Assert.True(await db.Audit.AnyAsync(row => row.EntityId == incomeCategory && row.ActorId == admin.User.Id
            && row.Action == "clima.categoria_financeira_arquivar", ct));

        await transaction.RollbackAsync(ct);
    }
}
