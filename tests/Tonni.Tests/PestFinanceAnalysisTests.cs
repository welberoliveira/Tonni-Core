using System.Data;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Infrastructure;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task PestFinanceAnalysisKeepsTheApprovedCostOnceAndReconcilesTheFilteredHistory()
    {
        var product = Products.Find("dedetizacao")!;
        var connection = Environment.GetEnvironmentVariable("TONNI_TEST_BILLING_DATABASE")
            ?? throw new InvalidOperationException("Informe a conexão de preparação do MySQL local.");
        var options = (DbContextOptions<TonniDb>)TonniDb.UseTonniMySql(new DbContextOptionsBuilder<TonniDb>(), connection).Options;
        await using var db = new TonniDb(options, product);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var template = await SignIn(db, "admin");
        var worker = await SignIn(db, "tecnico");
        var company = new Company { Name = "Empresa fictícia para análises" };
        var main = new Branch { CompanyId = company.Id, Name = "Matriz fictícia", Headquarters = true };
        var other = new Branch { CompanyId = company.Id, Name = "Filial fictícia" };
        db.Companies.Add(company);
        db.Branches.AddRange(main, other);
        db.Memberships.AddRange(
            new Membership { CompanyId = company.Id, BranchId = main.Id, AccountId = template.User.Id, Role = Roles.Administrator,
                Permissions = Permission.Standard },
            new Membership { CompanyId = company.Id, BranchId = other.Id, AccountId = template.User.Id, Role = Roles.Administrator,
                Permissions = Permission.Standard },
            new Membership { CompanyId = company.Id, BranchId = main.Id, AccountId = worker.User.Id, Role = Roles.Technician,
                Permissions = [Permission.Operations, Permission.Reports, Permission.Finance] });
        await db.SaveChangesAsync(ct);

        var (admin, trace) = await ResolveAsync(template.User.Id, main);
        var work = new WorkService(db, admin, trace, product);
        var sales = new PestCommercial(db, admin, trace, product, new(db, admin, trace, product, work), work);
        var reports = new PestReports(db, admin, trace, product, sales);
        var receipts = new WorkshopReceivables(db, admin, trace, product);
        var expenses = new PestExpenses(db, admin, trace, product, new ArchiveTestStore(), new(null, 0, false));
        var directory = new ClientDirectory(db, admin, trace);
        var today = WorkshopPayables.Today;
        var month = new DateOnly(today.Year, today.Month, 1);
        var quarter = new DateOnly(today.Year, (today.Month - 1) / 3 * 3 + 1, 1);
        var born = quarter.AddMonths(-3);
        var lastYear = month.AddYears(-1);
        var due = today.AddDays(-1);
        var client = await ClientAsync("Cliente de manejo fictício");
        var occasional = await ClientAsync("Cliente de vistoria fictício");
        var address = await directory.SaveAddressAsync(null, new(client, "Loja fictícia", null, "Rua fictícia", "100", null,
            "Belo Horizonte", "MG", PestType: "Comercial"), ct);
        var quoteInput = new PestQuoteInput(Guid.NewGuid(), client, null, null, "Manejo periódico", "Mensal", 240m,
            today.AddDays(30), AddressId: address, EstimatedCost: 40m);
        await Assert.ThrowsAsync<InvalidData>(() => sales.SaveQuoteAsync(null, quoteInput with { EstimatedCost = -1m }, ct));
        var quote = await sales.SaveQuoteAsync(null, quoteInput, ct);
        await sales.SaveQuoteAsync(quote, quoteInput with { Version = 1, EstimatedCost = null }, ct);
        Assert.Equal(40m, (await sales.QuoteAsync(quote, ct)).EstimatedCost);
        await sales.DecideQuoteAsync(quote, PestCommercial.Approved, new(2, "Aprovação fictícia"), ct);
        var order = await sales.ConvertAsync(quote, new(Guid.NewGuid(), 3, today, worker.User.Id), ct);
        Assert.Equal(40m, (await sales.QuoteAsync(quote, ct)).EstimatedCost);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => sales.SaveQuoteAsync(quote, quoteInput with { Version = 4, EstimatedCost = 90m }, ct));
        var previous = await SeedTitleAsync(client, order, born, born, born.AddDays(5), 160m);
        var toReverse = Guid.NewGuid();
        await receipts.ReceiveAsync(previous, new(Guid.NewGuid(), 1, born.AddDays(2), 80m, "Pix", null), ct);
        await receipts.ReceiveAsync(previous, new(toReverse, 2, born.AddDays(4), 25m, "Pix", null), ct);
        await receipts.ReverseAsync(previous, toReverse, new(Guid.NewGuid(), 3, "Estorno posterior fictício"), ct);
        var renewed = await SeedTitleAsync(client, order, month, month.AddMonths(-1), due, 120m);
        await receipts.ReceiveAsync(renewed, new(Guid.NewGuid(), 1, today, 60m, "Pix", null), ct);
        var legacy = await sales.SaveQuoteAsync(null, new(Guid.NewGuid(), occasional, null, "Local avulso fictício", "Vistoria avulsa",
            "Única", 150m, today.AddDays(25)), ct);
        await sales.DecideQuoteAsync(legacy, PestCommercial.Approved, new(1, "Aprovação de orçamento anterior"), ct);
        var unpriced = await sales.ConvertAsync(legacy, new(Guid.NewGuid(), 2, today, null), ct);
        var unpricedTitle = await SeedTitleAsync(occasional, unpriced, null, today, today, 100m);
        await receipts.ReceiveAsync(unpricedTitle, new(Guid.NewGuid(), 1, today, 50m, "Dinheiro", null), ct);
        var historic = await SeedTitleAsync(occasional, null, null, lastYear, lastYear, 25m);
        await receipts.ReceiveAsync(historic, new(Guid.NewGuid(), 1, lastYear, 25m, "Dinheiro", null), ct);
        var expense = await expenses.SaveAsync(null, new(Guid.NewGuid(), "Conta a pagar", "Fornecedor fictício",
            "Despesa de execução", null, today, today, 18m, order, null), null, ct);
        await expenses.PayAsync(expense, new(Guid.NewGuid(), 1, today, 18m, "Pix", null), ct);

        var baseFilter = new PestFinanceAnalysisFilter(month.ToString("yyyy-MM"), null, null, null, null, null);
        var all = await reports.ReadFinanceAnalysisAsync(baseFilter, false, ct);
        Assert.Equal(12, all.History.Count);
        Assert.Equal((85m, 18m, 25m), (all.History[^1].Income, all.History[^1].Outgoing, all.History[^1].PriorIncome));
        Assert.Equal(85m, all.Seasonality[^1].Months[month.Month - 1]);
        Assert.Equal((2, 110m, 55m), Ticket(all, "Geral"));
        Assert.Equal((1, 60m, 60m), Ticket(all, "Mensal"));
        Assert.Equal((1, 60m, 60m), Ticket(all, "Recorrente"));
        Assert.Equal((1, 50m, 50m), Ticket(all, "Avulso"));
        var recurring = Assert.Single(all.Services, item => item.Name == "Manejo periódico");
        Assert.Equal((35m, 0m, 35m), (recurring.Income, recurring.Cost, recurring.Profit.GetValueOrDefault()));
        Assert.Equal(due >= month ? 60m : 0m, recurring.Overdue);
        var pending = Assert.Single(all.Services, item => item.Name == "Vistoria avulsa");
        Assert.Equal(1, pending.UnknownCosts);
        Assert.Null(pending.Profit);
        Assert.Null(pending.Margin);
        var cohort = Assert.Single(all.Cohorts, item => item.Quarter == born);
        Assert.Equal(1, cohort.Clients);
        Assert.Equal(1, cohort.Returning[1]);
        Assert.Null(cohort.Returning[2]);

        var scope = baseFilter with { Service = "manejo periódico", Region = "Belo Horizonte / MG", Frequency = "Mensal", SiteType = "Comercial", Method = "Pix" };
        var filtered = await reports.ReadFinanceAnalysisAsync(scope, true, ct);
        Assert.Equal((35m, 18m, 0m), (filtered.History[^1].Income, filtered.History[^1].Outgoing, filtered.History[^1].PriorIncome));
        Assert.Equal("Manejo periódico", Assert.Single(filtered.Services).Name);
        Assert.Empty((await reports.ReadFinanceAnalysisAsync(scope with { Method = "Dinheiro" }, false, ct)).Services);
        var first = await reports.ReadFinanceAnalysisAsync(scope with { Month = born.ToString("yyyy-MM") }, false, ct);
        var firstService = Assert.Single(first.Services);
        Assert.Equal((105m, 40m, 65m), (firstService.Income, firstService.Cost, firstService.Profit.GetValueOrDefault()));

        var (technician, techTrace) = await ResolveAsync(worker.User.Id, main);
        Assert.Equal("Manejo periódico", Assert.Single((await ReportsFor(technician, techTrace).ReadFinanceAnalysisAsync(baseFilter, false, ct)).Services).Name);
        var (outside, outsideTrace) = await ResolveAsync(template.User.Id, other);
        Assert.Empty((await ReportsFor(outside, outsideTrace).ReadFinanceAnalysisAsync(baseFilter, false, ct)).Services);
        Assert.True(await db.Audit.IgnoreQueryFilters().AnyAsync(row => row.CompanyId == company.Id && row.BranchId == main.Id
            && row.Action == "dedet.analises_financeiras_exportar", ct));
        await transaction.RollbackAsync(ct);

        async Task<(Access Actor, AccessService Audit)> ResolveAsync(Guid account, Branch branch)
        {
            var actor = new Access();
            var audit = new AccessService(db, actor);
            await audit.ResolveLocalAsync(account, true, company.Id, branch.Id, ct);
            return (actor, audit);
        }
        PestReports ReportsFor(Access actor, AccessService audit)
        {
            var orders = new WorkService(db, actor, audit, product);
            return new(db, actor, audit, product, new(db, actor, audit, product, new(db, actor, audit, product, orders), orders));
        }
        Task<Guid> ClientAsync(string name) => new CompanyService(db, admin, trace).AddClientAsync(new(name, null, "Rua fictícia", "", ""), ct);
        async Task<Guid> SeedTitleAsync(Guid billClient, Guid? contract, DateOnly? period, DateOnly issued, DateOnly deadline, decimal amount)
        {
            var row = new WorkshopReceivable { CompanyId = company.Id, BranchId = main.Id, ClientUnitId = billClient,
                ClientName = "Cliente fictício", Description = "Cobrança fictícia", ExpectedMethod = "Pix", Amount = amount,
                IssuedOn = issued, DueOn = deadline };
            db.WorkshopReceivables.Add(row);
            db.WorkshopReceivableParts.Add(new() { CompanyId = company.Id, BranchId = main.Id, ReceivableId = row.Id,
                Number = 1, Amount = amount, DueOn = deadline });
            if (contract is Guid id)
                db.PestReceivableOrigins.Add(new() { CompanyId = company.Id, BranchId = main.Id, ReceivableId = row.Id,
                    OrderId = id, Period = period, ServedOn = period ?? issued });
            await db.SaveChangesAsync(ct);
            return row.Id;
        }
        static (int, decimal, decimal) Ticket(PestFinanceAnalysis report, string category)
        {
            var ticket = Assert.Single(report.Tickets, row => row.Name == category);
            return (ticket.Payments, ticket.Income, ticket.Average.GetValueOrDefault());
        }
    }
}
