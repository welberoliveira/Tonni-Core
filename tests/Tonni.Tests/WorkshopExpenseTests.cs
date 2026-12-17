using System.Data;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task WorkshopExpensesGenerateOncePerDueDateAndUseTheExistingPaymentHistory()
    {
        var product = Products.Find("extintores")!;
        var ct = CancellationToken.None;
        await using var db = Open(product.Slug);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var matrix = await SignIn(db, "admin");
        var branch = await new CompanyService(db, matrix, new(db, matrix)).AddBranchAsync("Filial fictícia de despesas", "Contagem", ct);
        var admin = await SignIn(db, "admin", matrix.CompanyId, branch);
        var audit = new AccessService(db, admin);
        var payables = new WorkshopPayables(db, admin, audit, product);
        var expenses = new WorkshopExpenses(db, admin, audit, product, payables);
        var cash = new WorkshopCash(db, admin, audit, product);
        var reports = new WorkshopManagementReports(db, admin, audit, product);
        var today = WorkshopPayables.Today;
        var january = new DateOnly(today.Year - 1, 1, 31);
        var february = january.AddMonths(1);
        var march = january.AddMonths(2);
        var supplier = await new WorkshopSuppliers(db, admin, audit, product).SaveAsync(null, new("Fornecedor fictício"), ct);
        var normal = await payables.SaveAsync(null, new(supplier, null, "Despesa avulsa fictícia", null, today,
            [new(today, 25m)], ExpenseCategory: "Manutenção"), ct);

        var input = new WorkshopExpensePlanInput(Guid.NewGuid(), 0, supplier, "Aluguel fictício", "Instalações", "Unidade 1", 110m, 1,
            january, march, false);
        await Assert.ThrowsAsync<InvalidData>(() => expenses.SaveAsync(null, input with { Amount = 0 }, ct));
        var plan = await expenses.SaveAsync(null, input, ct);
        Assert.Equal(plan, await expenses.SaveAsync(null, input, ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => expenses.SaveAsync(null, input with { Amount = 119m }, ct));
        var draft = await expenses.GetAsync(plan, ct);
        Assert.Matches("^DR[0-9]{3}$", draft.Code);
        Assert.Equal(january, draft.Next);
        Assert.Equal(plan, Assert.Single((await expenses.PlanListAsync(draft.Code, "Instalações", false, 1, ct)).Rows).Id);
        await Assert.ThrowsAsync<InvalidData>(() => expenses.GenerateAsync(plan, 1, february, ct));
        var januaryPayable = await expenses.GenerateAsync(plan, 1, january, ct);
        Assert.Equal(januaryPayable, await expenses.GenerateAsync(plan, 1, january, ct));
        Assert.Equal(february, (await expenses.GetAsync(plan, ct)).Next);
        await Assert.ThrowsAsync<InvalidData>(() => expenses.SaveAsync(plan, input with { Version = 2, IntervalMonths = 2 }, ct));
        await expenses.SaveAsync(plan, input with { Version = 2, Amount = 115m, Category = "Aluguel" }, ct);
        var februaryPayable = await expenses.GenerateAsync(plan, 3, february, ct);
        var issued = await payables.GetAsync(januaryPayable, ct);
        Assert.Equal((110m, "Instalações", plan), (issued.Header.Total, issued.Header.ExpenseCategory, issued.Header.ExpensePlanId));
        Assert.Equal(march, (await expenses.GetAsync(plan, ct)).Next);
        Assert.Equal(115m, (await payables.GetAsync(februaryPayable, ct)).Header.Total);
        await Assert.ThrowsAsync<InvalidData>(() => payables.SaveAsync(januaryPayable,
            new(supplier, null, "Alteração da origem", null, january, [new(january, 200m)], Version: 1), ct));

        await expenses.SetActiveAsync(plan, 4, false, ct);
        Assert.Null((await expenses.GetAsync(plan, ct)).Next);
        await Assert.ThrowsAsync<InvalidData>(() => expenses.GenerateAsync(plan, 5, march, ct));
        await expenses.SetActiveAsync(plan, 5, true, ct);
        Assert.Equal(march, (await expenses.GetAsync(plan, ct)).Next);
        await expenses.GenerateAsync(plan, 6, march, ct);
        Assert.Null((await expenses.GetAsync(plan, ct)).Next);
        var filtered = await expenses.EntriesAsync(null, "Instalações", january, january, 1, ct);
        Assert.Equal(januaryPayable, Assert.Single(filtered.Rows).Id);
        Assert.Equal(normal, Assert.Single((await expenses.EntriesAsync("avulsa", "Manutenção", today, today, 1, ct)).Rows).Id);
        Assert.Equal(new[] { "Aluguel", "Instalações", "Manutenção" }, await expenses.CategoriesAsync(ct));

        var automatic = await expenses.SaveAsync(null, input with { Operation = Guid.NewGuid(), Description = "Despesa automática fictícia",
            Category = "Limpeza", FirstDue = today, EndsOn = today, Automatic = true }, ct);
        var clock = await db.WorkshopExpensePlans.Where(row => row.Id == automatic).Select(row => row.JobId).SingleAsync(ct);
        var job = await db.Jobs.AsNoTracking().SingleAsync(row => row.Id == clock, ct);
        var fromWorker = await expenses.ProcessAsync(job, ct);
        Assert.NotNull(fromWorker);
        Assert.Null(await expenses.ProcessAsync(job, ct));
        Assert.Single((await expenses.EntriesAsync(null, null, null, null, 1, ct, automatic)).Rows);
        Assert.Empty((await payables.GetAsync(fromWorker.Value, ct)).Payments);
        Assert.Empty((await cash.ReportAsync(today, today, null, null, false, ct)).Lines);
        await payables.PayAsync(fromWorker.Value, 1, new(Guid.NewGuid(), 1, today, 110m, "Pix", "Baixa fictícia"), ct);
        Assert.Equal(-110m, Assert.Single((await cash.ReportAsync(today, today, null, null, false, ct)).Lines).Amount);
        var dre = await reports.DreAsync(WorkshopManagementReports.Period, null, today, today, false, ct);
        Assert.Equal(135m, dre.Total.AccountsPayable);

        var matrixAudit = new AccessService(db, matrix);
        var other = new WorkshopExpenses(db, matrix, matrixAudit, product, new(db, matrix, matrixAudit, product));
        await Assert.ThrowsAsync<MissingRecord>(() => other.GetAsync(plan, ct));
        Assert.Empty((await other.EntriesAsync(null, null, null, null, 1, ct, plan)).Rows);
        var tech = await SignIn(db, "tecnico");
        var techAudit = new AccessService(db, tech);
        var limited = new WorkshopExpenses(db, tech, techAudit, product, new(db, tech, techAudit, product));
        await Assert.ThrowsAsync<AccessDenied>(() => limited.GetAsync(plan, ct));
    }
}
