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
    public async Task PestFinanceDashboardUsesLedgerDatesAndInstallmentsWithinTheAuthorizedScope()
    {
        var product = Products.Find("dedetizacao")!;
        // O cenário adiciona uma empresa provisória dentro da transação de teste.
        var connection = Environment.GetEnvironmentVariable("TONNI_TEST_BILLING_DATABASE")
            ?? throw new InvalidOperationException("Informe a conexão de preparação do MySQL local.");
        var options = (DbContextOptions<TonniDb>)TonniDb.UseTonniMySql(new DbContextOptionsBuilder<TonniDb>(), connection).Options;
        await using var db = new TonniDb(options, product);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var fixtureAdmin = await SignIn(db, "admin");
        var fixtureTechnician = await SignIn(db, "tecnico");
        var company = new Company { Name = "Empresa fictícia para teste do painel" };
        var main = new Branch { CompanyId = company.Id, Name = "Matriz fictícia", Headquarters = true };
        var sibling = new Branch { CompanyId = company.Id, Name = "Filial fictícia" };
        var reportsOnly = new Account { Issuer = "tonni-teste-painel", Subject = Guid.NewGuid().ToString("N"), Name = "Técnico sem acesso financeiro" };
        db.Companies.Add(company);
        db.Branches.AddRange(main, sibling);
        db.Accounts.Add(reportsOnly);
        db.Credentials.Add(new Credential { AccountId = reportsOnly.Id, Login = "qa-painel-" + reportsOnly.Subject,
            PasswordHash = IdentitySecurity.HashPassword(Guid.NewGuid().ToString("N")) });
        db.Memberships.AddRange(
            Member(main, fixtureAdmin.User.Id, Roles.Administrator, Permission.Standard),
            Member(sibling, fixtureAdmin.User.Id, Roles.Administrator, Permission.Standard),
            Member(main, fixtureTechnician.User.Id, Roles.Technician, [Permission.Operations, Permission.Reports, Permission.Finance]),
            Member(main, reportsOnly.Id, Roles.Technician, [Permission.Operations, Permission.Reports]));
        await db.SaveChangesAsync(ct);

        var (admin, audit) = await Resolve(fixtureAdmin.User.Id, main);
        var work = new WorkService(db, admin, audit, product);
        var billed = new WorkshopReceivables(db, admin, audit, product);
        var expenses = new PestExpenses(db, admin, audit, product, new ArchiveTestStore(), new(null, 0, false));
        var dashboard = For(admin, audit);
        var today = WorkshopPayables.Today;
        var month = new DateOnly(today.Year, today.Month, 1);
        var previous = month.AddMonths(-1);
        var competence = month.AddMonths(-2);
        var due = today.AddDays(-1);
        var client = await new CompanyService(db, admin, audit).AddClientAsync(new("Cliente fictício do contrato", null, "Rua fictícia", "", ""), ct);
        var order = await work.CreateAsync(new("Manejo periódico fictício", client, fixtureTechnician.User.Id, today), ct);
        var recurring = await SeedTitleAsync("Atendimento recorrente de teste", previous, new PayablePartInput(due, 240m));
        db.PestReceivableOrigins.Add(new()
        {
            CompanyId = company.Id, BranchId = main.Id, ReceivableId = recurring, OrderId = order,
            Period = competence, ServedOn = competence.AddDays(3), Contract = "Contrato fictício"
        });
        await db.SaveChangesAsync(ct);
        var receipt = Guid.NewGuid();
        await billed.ReceiveAsync(recurring, new(receipt, 1, previous.AddDays(2), 80m, "Pix", "Recebido no mês anterior"), ct);
        await billed.ReceiveAsync(recurring, new(Guid.NewGuid(), 2, today, 10m, "Pix", "Recebido neste mês"), ct);
        await billed.ReverseAsync(recurring, receipt, new(Guid.NewGuid(), 3, "Estorno de teste em um mês posterior"), ct);

        var oldIssue = today.AddDays(-90);
        var oldDue = today.AddDays(-75);
        var upcoming = today.AddDays(5);
        await SeedTitleAsync("Cobrança parcelada de teste", oldIssue, new(oldDue, 80m), new(upcoming, 50m));
        var cancelled = await SeedTitleAsync("Cobrança cancelada de teste", today, new PayablePartInput(today, 900m));
        await billed.SetCancelledAsync(cancelled, 1, true, "Cancelar título fictício", ct);

        var expense = await expenses.SaveAsync(null, new(Guid.NewGuid(), "Conta a pagar", "Fornecedor fictício",
            "Pagamento operacional fictício", null, previous, due, 120m, order, null), null, ct);
        var payment = await expenses.PayAsync(expense, new(Guid.NewGuid(), 1, previous.AddDays(2), 45m, "Pix", null), ct);
        await expenses.PayAsync(expense, new(Guid.NewGuid(), 2, today, 20m, "Pix", null), ct);
        await expenses.ReverseAsync(expense, payment, new(Guid.NewGuid(), 3, "Estorno de teste no mês seguinte"), ct);
        var reimbursement = await expenses.SaveAsync(null, new(Guid.NewGuid(), "Reembolso", "Fornecedor fictício", "Lançamento da filial",
            null, today, upcoming, 30m, null, null), null, ct);
        var positions = new PestCashPositions(db, admin, audit, product);
        var input = new PestCashPositionInput(Guid.NewGuid(), month.AddDays(-1), 500m, "Conferência fictícia do extrato");
        var opening = await positions.SaveAsync(null, input, ct);
        Assert.Equal(opening, await positions.SaveAsync(null, input, ct));
        await Assert.ThrowsAsync<InvalidData>(() => positions.SaveAsync(null, input with { Operation = Guid.NewGuid() }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => positions.SaveAsync(null, input with { Day = today.AddDays(1) }, ct));

        var cash = await dashboard.ReadFinanceDashboardAsync(month.ToString("yyyy-MM"), "caixa", ct);
        Assert.Equal(13, cash.History.Count);
        Assert.Equal(month.AddMonths(-12), cash.History[0].Month);
        Assert.Equal((80m, 45m, 35m), Amounts(cash.History[^2]));
        Assert.Equal(43.75m, cash.History[^2].MarginPercent);
        Assert.Equal((-70m, -25m, -45m), Amounts(cash.Selected));
        Assert.Equal(10m, cash.AverageIncome);
        Assert.Null(cash.Selected.MarginPercent);
        Assert.Equal(new PestFinancePosition(360m, 130m, 310m, 20m), cash.Position);
        Assert.Equal((decimal)(today.DayNumber - previous.DayNumber), cash.Health.ReceiptDays);
        Assert.Equal(cash.Health.ReceiptDays, cash.Health.PaymentDays);
        Assert.Equal(45m, cash.Health.CashBurn);
        Assert.Equal(455m, cash.Health.CashAvailable);
        Assert.Equal(455m / 45m, cash.Health.RunwayMonths);
        Assert.Equal(input.Day, cash.Health.CashPositionOn);
        Assert.Equal(-187.5m, cash.Health.GrowthPercent);
        Assert.Equal(10m, cash.Health.AverageClientValue);
        var patron = Assert.Single(cash.Health.TopClients);
        Assert.Equal((client, 1, 10m), (patron.ClientUnit, patron.Payments, patron.Received));
        Assert.Equal(1, cash.Health.PayingClients);
        Assert.Equal(25m, cash.Health.Score!.Runway);
        Assert.Equal(0m, cash.Health.Score.Margin);
        Assert.Equal(0m, cash.Health.Score.Growth);
        var category = Assert.Single(cash.ExpensesByKind);
        Assert.Equal(("Conta a pagar", -25m), (category.Name, category.Amount));
        Assert.Equal((1, 50m, 1, 30m), Aging(cash.Aging[0]));
        Assert.Equal((1, 230m, 1, 100m), Aging(cash.Aging[1]));
        Assert.Equal((1, 80m, 0, 0m), Aging(cash.Aging[3]));
        var debtor = Assert.Single(cash.Debtors);
        Assert.Equal((client, 2, 310m, oldDue), (debtor.ClientUnit, debtor.Installments, debtor.Balance, debtor.OldestDue));
        var risk = Assert.Single(cash.AtRisk);
        Assert.Equal((1, 230m), (cash.ContractsAtRisk, cash.RecurringOverdue));
        Assert.Equal((order, "Contrato fictício", 230m, due), (risk.Order, risk.Contract, risk.Balance, risk.OldestDue));

        var accrual = await dashboard.ReadFinanceDashboardAsync(month.ToString("yyyy-MM"), "competencia", ct);
        Assert.Equal((0m, 30m, -30m), Amounts(accrual.Selected));
        Assert.Equal(cash.Health.CashBurn, accrual.Health.CashBurn);
        Assert.Equal(cash.Health.CashAvailable, accrual.Health.CashAvailable);
        Assert.Equal((0m, 120m, -120m), Amounts(accrual.History[^2]));
        Assert.Equal((240m, 0m, 240m), Amounts(accrual.History[^3]));
        var oldMonth = await dashboard.ReadFinanceDashboardAsync(competence.ToString("yyyy-MM"), "competencia", ct);
        Assert.Equal((1, 240m), (oldMonth.RecurringContracts, oldMonth.RecurringIncome));
        Assert.Equal(cash.Aging, oldMonth.Aging);
        Assert.Null(oldMonth.Health.CashAvailable);
        var historical = await dashboard.ReadFinanceDashboardAsync(previous.ToString("yyyy-MM"), "caixa", ct);
        Assert.Equal(80m, historical.Health.AverageClientValue);
        Assert.Equal(2m, historical.Health.ReceiptDays);
        Assert.Equal(2m, historical.Health.PaymentDays);
        Assert.Equal(0m, historical.Health.CashBurn);
        Assert.Null(historical.Health.Score);

        var recent = new PestCashPositionInput(Guid.NewGuid(), today, 600m, "Posição posterior fictícia");
        var latest = await positions.SaveAsync(null, recent, ct);
        await positions.SaveAsync(latest, recent with { Amount = 620m, Version = 1 }, ct);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => positions.SaveAsync(latest, recent with { Version = 1 }, ct));
        Assert.Equal(620m, (await dashboard.ReadFinanceDashboardAsync(null, null, ct)).Health.CashAvailable);
        await positions.SetActiveAsync(latest, 2, false, ct);
        Assert.Equal(latest, Assert.Single((await positions.ListAsync(true, 1, ct)).Rows).Id);
        Assert.Equal(455m, (await dashboard.ReadFinanceDashboardAsync(null, null, ct)).Health.CashAvailable);
        await positions.SetActiveAsync(latest, 3, true, ct);
        Assert.Equal(620m, (await dashboard.ReadFinanceDashboardAsync(null, null, ct)).Health.CashAvailable);
        await Assert.ThrowsAsync<InvalidData>(() => dashboard.ReadFinanceDashboardAsync("2026-13", null, ct));
        await Assert.ThrowsAsync<InvalidData>(() => dashboard.ReadFinanceDashboardAsync(null, "inválido", ct));

        var sameDay = await SeedTitleAsync("Baixa no próprio dia", today, new PayablePartInput(today, 30m));
        await billed.ReceiveAsync(sameDay, new(Guid.NewGuid(), 1, today, 30m, "Pix", null), ct);
        await expenses.PayAsync(reimbursement, new(Guid.NewGuid(), 1, today, 30m, "Pix", null), ct);
        var weighted = (await dashboard.ReadFinanceDashboardAsync(null, null, ct)).Health;
        var elapsed = today.DayNumber - previous.DayNumber;
        Assert.Equal(elapsed * 10m / 40m, weighted.ReceiptDays);
        Assert.Equal(elapsed * 20m / 50m, weighted.PaymentDays);
        Assert.Equal((2, 40m), (weighted.TopClients[0].Payments, weighted.TopClients[0].Received));

        var (tech, techAudit) = await Resolve(fixtureTechnician.User.Id, main);
        var assigned = await For(tech, techAudit).ReadFinanceDashboardAsync(null, "caixa", ct);
        Assert.Equal(230m, Assert.Single(assigned.Debtors).Balance);
        Assert.Equal((0, 0m, 0, 0m), Aging(assigned.Aging[0]));
        Assert.Equal((-70m, -25m, -45m), Amounts(assigned.Selected));
        Assert.Null(assigned.Health.CashAvailable);
        Assert.Null(assigned.Health.Score);
        Assert.Equal(10m, assigned.Health.AverageClientValue);
        await Assert.ThrowsAsync<AccessDenied>(() => new PestCashPositions(db, tech, techAudit, product).ListAsync(false, 1, ct));
        var (withoutFinance, limitedAudit) = await Resolve(reportsOnly.Id, main);
        await Assert.ThrowsAsync<AccessDenied>(() => For(withoutFinance, limitedAudit).ReadFinanceDashboardAsync(null, null, ct));
        var (outside, outsideAudit) = await Resolve(fixtureAdmin.User.Id, sibling);
        var empty = await For(outside, outsideAudit).ReadFinanceDashboardAsync(null, null, ct);
        Assert.Equal((0m, 0m, 0m), Amounts(empty.Selected));
        Assert.Empty(empty.Debtors);
        Assert.Empty(empty.AtRisk);
        Assert.Empty(empty.Health.TopClients);
        Assert.Null(empty.Health.CashAvailable);
        var isolatedPositions = new PestCashPositions(db, outside, outsideAudit, product);
        await Assert.ThrowsAsync<MissingRecord>(() => isolatedPositions.ReadAsync(opening, ct));
        Assert.True(await db.Audit.IgnoreQueryFilters().AnyAsync(row => row.CompanyId == company.Id && row.BranchId == main.Id
            && row.Action == "dedet.painel_financeiro_consultar", ct));
        await transaction.RollbackAsync(ct);

        Membership Member(Branch branch, Guid user, string role, IReadOnlyList<string> permissions) =>
            new() { CompanyId = company.Id, BranchId = branch.Id, AccountId = user, Role = role, Permissions = [.. permissions] };

        async Task<(Access Actor, AccessService Audit)> Resolve(Guid account, Branch branch)
        {
            var actor = new Access();
            var audit = new AccessService(db, actor);
            await audit.ResolveLocalAsync(account, true, company.Id, branch.Id, ct);
            return (actor, audit);
        }

        async Task<Guid> SeedTitleAsync(string description, DateOnly issued, params PayablePartInput[] parts)
        {
            var title = new WorkshopReceivable { CompanyId = company.Id, BranchId = main.Id, ClientUnitId = client,
                ClientName = "Cliente fictício do contrato", Description = description, ExpectedMethod = "Pix",
                IssuedOn = issued, DueOn = parts[0].DueOn, Amount = parts.Sum(item => item.Amount) };
            db.WorkshopReceivables.Add(title);
            db.WorkshopReceivableParts.AddRange(parts.Select((part, index) => new WorkshopReceivablePart
            {
                CompanyId = company.Id, BranchId = main.Id, ReceivableId = title.Id, Number = index + 1,
                DueOn = part.DueOn, Amount = part.Amount
            }));
            await db.SaveChangesAsync(ct);
            return title.Id;
        }

        PestReports For(Access actor, AccessService audit)
        {
            var orders = new WorkService(db, actor, audit, product);
            return new(db, actor, audit, product, new(db, actor, audit, product, new(db, actor, audit, product, orders), orders));
        }

        static (decimal, decimal, decimal) Amounts(PestFinanceMonth row) => (row.Income, row.Expenses, row.Net);
        static (int, decimal, int, decimal) Aging(PestFinanceAge row) =>
            (row.ReceivableParts, row.ReceivableBalance, row.ExpenseParts, row.ExpenseBalance);
    }
}
