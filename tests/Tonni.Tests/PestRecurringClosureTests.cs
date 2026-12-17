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
    public async Task PestRecurringClosureCoordinatesRoutesHistoricalBillingAndMeasuredLoss()
    {
        var product = Products.Find("dedetizacao")!;
        var connection = Environment.GetEnvironmentVariable("TONNI_TEST_BILLING_DATABASE")
            ?? throw new InvalidOperationException("Informe a conexão de preparação do MySQL local.");
        var options = (DbContextOptions<TonniDb>)TonniDb.UseTonniMySql(new DbContextOptionsBuilder<TonniDb>(), connection).Options;
        await using var db = new TonniDb(options, product);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var fixtureAdmin = await SignIn(db, "admin");
        var fixtureTech = await SignIn(db, "tecnico");
        var company = new Company { Name = "Empresa fictícia para encerramento" };
        var main = new Branch { CompanyId = company.Id, Name = "Matriz fictícia", Headquarters = true };
        var side = new Branch { CompanyId = company.Id, Name = "Filial fictícia" };
        db.Companies.Add(company);
        db.Branches.AddRange(main, side);
        db.Memberships.AddRange(
            new Membership { CompanyId = company.Id, BranchId = main.Id, AccountId = fixtureAdmin.User.Id, Role = Roles.Administrator,
                Permissions = Permission.Standard },
            new Membership { CompanyId = company.Id, BranchId = side.Id, AccountId = fixtureAdmin.User.Id, Role = Roles.Administrator,
                Permissions = Permission.Standard },
            new Membership { CompanyId = company.Id, BranchId = main.Id, AccountId = fixtureTech.User.Id, Role = Roles.Technician,
                Permissions = [Permission.Operations, Permission.Finance, Permission.Reports] });
        await db.SaveChangesAsync(ct);

        var (admin, audit) = await ResolveAsync(fixtureAdmin.User.Id, main);
        var work = new WorkService(db, admin, audit, product);
        var monitoring = new PestMonitoring(db, admin, audit, product, work);
        var visits = new PestVisits(db, admin, audit, product, work, monitoring);
        var routes = new PestRouting(db, admin, audit, product, visits);
        var sales = new PestCommercial(db, admin, audit, product, monitoring, work);
        var recurring = new PestRecurringContracts(db, admin, audit, product);
        var receipts = new WorkshopReceivables(db, admin, audit, product);
        var reports = new PestReports(db, admin, audit, product, sales);
        var today = PestMonitoring.Today;
        var month = new DateOnly(today.Year, today.Month, 1);
        var priorMonth = month.AddMonths(-1);
        var firstDay = month.AddMonths(-2).AddDays(3);
        var techId = fixtureTech.User.Id;
        var client = await new CompanyService(db, admin, audit).AddClientAsync(new("Cliente recorrente fictício", null, "Rua fictícia", "", ""), ct);
        var quote = await sales.SaveQuoteAsync(null, new(Guid.NewGuid(), client, null, "Local fictício", "Serviço recorrente fictício", "Mensal",
            240m, today.AddDays(30)), ct);
        await sales.DecideQuoteAsync(quote, PestCommercial.Approved, new(1, "Aprovação de teste"), ct);
        var order = await sales.ConvertAsync(quote, new(Guid.NewGuid(), 2, today.AddDays(4), techId), ct);
        var initial = await visits.SaveAsync(null, new(Guid.NewGuid(), order, client, techId, PestVisits.Appointment, "Local fictício",
            today.AddDays(4), new TimeOnly(9, 15), 30, "Primeira visita", null, null, null), ct);
        await MoveFixtureAsync(initial, firstDay);
        await visits.ChangeAsync(initial, new(1, "Primeiro atendimento realizado"), false, ct);

        var application = await PreparePestApplicationAsync(db, admin, audit, product, work, client);
        for (var step = 0; step < product.Stages.Length; step++)
        {
            var view = await work.GetAsync(order, false, ct);
            if (view.Next is not { } stage) break;
            var values = stage.Key switch
            {
                "oportunidades" => new Dictionary<string, string?> { ["alvo"] = "Praga fictícia" },
                "orcamentos" => [],
                "visitas" => new Dictionary<string, string?> { ["parada"] = "1" },
                PestInventory.ApplicationStage => application,
                "recebiveis" => new Dictionary<string, string?>(Values(product.Slug, stage)) { ["valor"] = "240.00" },
                _ => Values(product.Slug, stage)
            };
            await work.AdvanceAsync(order, new(Guid.NewGuid(), view.Order.Version, stage.Key, values), false, ct);
        }

        // Simula uma confirmação histórica para medir a base ativa no início do mês.
        var confirmation = await db.WorkEvents.SingleAsync(row => row.OrderId == order && row.Stage == "contratos" && !row.Held, ct);
        confirmation.Created = ClimateAgenda.At(firstDay, new TimeOnly(8, 0));
        await db.SaveChangesAsync(ct);
        var initialReceivable = await db.WorkshopReceivables.AsNoTracking().SingleAsync(row => row.OrderId == order, ct);

        var historical = await visits.SaveAsync(null, Visit(initial, today.AddDays(7)), ct);
        await MoveFixtureAsync(historical, priorMonth.AddDays(4));
        await visits.ChangeAsync(historical, new(1, "Visita histórica realizada"), false, ct);
        var futureDay = today.AddDays(10);
        var futureInput = Visit(historical, futureDay);
        var future = await visits.SaveAsync(null, futureInput, ct);
        var futureCode = (await visits.DetailAsync(future, ct)).Item.Code;
        var team = await routes.SaveResourceAsync(null, new(Guid.NewGuid(), "Equipe de teste", PestRouting.Team, techId, true, null), ct);
        var route = await routes.SaveRouteAsync(null, new(Guid.NewGuid(), futureDay, team, null, futureCode), ct);

        var input = new PestRecurringClosureInput(Guid.NewGuid(), today, "Cliente encerrou a recorrência de teste");
        Assert.Equal(order, Assert.Single((await recurring.ListAsync(null, PestRecurringContracts.Active, 1, ct)).Rows).Order);
        await Assert.ThrowsAsync<InvalidData>(() => recurring.PreviewAsync(order, input with { Through = today.AddDays(-1) }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => recurring.PreviewAsync(order, input, ct));
        Assert.Null((await visits.DetailAsync(future, ct)).Item.Visit.Cancelled);
        await routes.ChangeRouteAsync(route, true, new(1, "Retirar visita do roteiro de teste"), ct);

        var preview = await recurring.PreviewAsync(order, input, ct);
        Assert.Equal(future, Assert.Single(preview.Visits).Id);
        await visits.SaveAsync(future, futureInput with { Version = 1, Reason = "Atualização posterior à conferência" }, ct);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => recurring.EndAsync(order, input, preview.Fingerprint, ct));
        Assert.Null((await recurring.ReadAsync(order, ct)).Closure);
        Assert.Null((await visits.DetailAsync(future, ct)).Item.Visit.Cancelled);
        preview = await recurring.PreviewAsync(order, input, ct);
        Assert.Equal(input.Operation, await recurring.EndAsync(order, input, preview.Fingerprint, ct));
        Assert.Equal(input.Operation, await recurring.EndAsync(order, input, preview.Fingerprint, ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => recurring.EndAsync(order, input with { Operation = Guid.NewGuid() }, preview.Fingerprint, ct));
        Assert.Empty((await recurring.ListAsync(null, PestRecurringContracts.Active, 1, ct)).Rows);
        var ended = Assert.Single((await recurring.ListAsync(null, PestRecurringContracts.Ended, 1, ct)).Rows).Closure!;
        Assert.Equal((today, input.Reason, 1), (ended.Through, ended.Reason, ended.CancelledVisits));
        Assert.Equal(PestVisits.Cancelled, (await visits.DetailAsync(future, ct)).Item.Status);
        Assert.Equal(PestVisits.Completed, (await visits.DetailAsync(historical, ct)).Item.Status);
        Assert.Equal(PestVisits.Completed, (await visits.DetailAsync(initial, ct)).Item.Status);
        await Assert.ThrowsAsync<InvalidData>(() => visits.SaveAsync(null, Visit(historical, today.AddDays(11)), ct));
        var returned = await visits.SaveAsync(null, new(Guid.NewGuid(), order, client, techId, PestVisits.Return, "Local fictício",
            today.AddDays(12), new TimeOnly(9, 15), 30, "Retorno de garantia de teste", null, null, null), ct);
        Assert.Equal(PestVisits.Scheduled, (await visits.DetailAsync(returned, ct)).Item.Status);

        var charge = await receipts.SaveAsync(null, new(client, "Cobrança de competência anterior", null, "Pix", today, today.AddDays(5), 240m,
            ContractOrder: order, Period: priorMonth, Visit: historical, Operation: Guid.NewGuid()), ct);
        await receipts.ReceiveAsync(charge, new(Guid.NewGuid(), 1, today, 55m, "Pix", "Baixa de teste"), ct);
        Assert.Equal(initialReceivable.Amount, (await receipts.GetAsync(initialReceivable.Id, ct)).Header.Amount);
        var cash = await reports.ReadFinanceDashboardAsync(month.ToString("yyyy-MM"), "caixa", ct);
        Assert.Equal((1, 1, 1), (cash.RecurringLoss.OpeningContracts, cash.RecurringLoss.LostFromOpening, cash.RecurringLoss.TotalClosures));
        Assert.Equal(100m, cash.RecurringLoss.Rate);
        var lost = Assert.Single(cash.RecurringLoss.Latest);
        Assert.Equal((order, today, today, 55m), (lost.Order, lost.Through, lost.LastReceivedOn.GetValueOrDefault(), lost.LastReceived.GetValueOrDefault()));
        Assert.Empty(cash.AtRisk);
        Assert.True(await db.Audit.AnyAsync(row => row.CompanyId == company.Id && row.EntityId == future
            && row.Action == "dedet.visita_cancelar_recorrencia", ct));

        var (tech, techAudit) = await ResolveAsync(techId, main);
        var assigned = new PestRecurringContracts(db, tech, techAudit, product);
        Assert.Equal(order, (await assigned.ReadAsync(order, ct)).Order);
        await Assert.ThrowsAsync<AccessDenied>(() => assigned.PreviewAsync(order, input, ct));
        var (outside, outsideAudit) = await ResolveAsync(fixtureAdmin.User.Id, side);
        await Assert.ThrowsAsync<MissingRecord>(() => new PestRecurringContracts(db, outside, outsideAudit, product).ReadAsync(order, ct));
        await transaction.RollbackAsync(ct);

        PestVisitInput Visit(Guid preceding, DateOnly day) => new(Guid.NewGuid(), order, client, techId, PestVisits.Recurring,
            "Local fictício", day, new TimeOnly(9, 15), 30, "Visita recorrente fictícia", null, null, preceding);

        async Task MoveFixtureAsync(Guid id, DateOnly day)
        {
            var row = await db.PestVisits.SingleAsync(item => item.Id == id, ct);
            row.Starts = ClimateAgenda.At(day, new TimeOnly(9, 15));
            row.Ends = row.Starts.AddMinutes(30);
            await db.SaveChangesAsync(ct);
        }

        async Task<(Access Actor, AccessService Audit)> ResolveAsync(Guid account, Branch branch)
        {
            var actor = new Access();
            var log = new AccessService(db, actor);
            await log.ResolveLocalAsync(account, true, company.Id, branch.Id, ct);
            return (actor, log);
        }
    }
}
