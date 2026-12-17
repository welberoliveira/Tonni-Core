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
    public async Task PestReportsPreserveTheServicePlaceForVisitsInspectionsAndRecurringCharges()
    {
        var product = Products.Find("dedetizacao")!;
        await using var db = Open(product.Slug);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var access = await SignIn(db, "admin");
        var audit = new AccessService(db, access);
        var companies = new CompanyService(db, access, audit);
        var addressDirectory = new ClientDirectory(db, access, audit);
        var work = new WorkService(db, access, audit, product);
        var monitoring = new PestMonitoring(db, access, audit, product, work);
        var visits = new PestVisits(db, access, audit, product, work, monitoring);
        var sales = new PestCommercial(db, access, audit, product, monitoring, work);
        var reports = new PestReports(db, access, audit, product, sales);
        var receivables = new WorkshopReceivables(db, access, audit, product);
        var today = PestMonitoring.Today;
        var stamp = Guid.NewGuid().ToString("N")[..10];
        var client = await companies.AddClientAsync(new("Cliente fictício " + stamp, null, "Rua de cobrança", "", ""), ct);
        var outsider = await companies.AddClientAsync(new("Outro cliente " + stamp, null, "Rua de cobrança", "", ""), ct);
        var addressInput = new AddressInput(client, "Local de atendimento " + stamp, null, "Rua fictícia", "142", null,
            "João Pessoa", "PB", PestType: "Comercial");
        var address = await addressDirectory.SaveAddressAsync(null, addressInput, ct);
        var different = await addressDirectory.SaveAddressAsync(null, addressInput with { ClientId = outsider, Name = "Endereço externo" }, ct);
        var opportunityInput = new PestOpportunityInput(Guid.NewGuid(), client, null, "Indicação", null, "Formigas", "Inspeção", null, AddressId: address);
        await Assert.ThrowsAsync<InvalidData>(() => sales.SaveOpportunityAsync(null, opportunityInput with { AddressId = different }, ct));
        var opportunity = await sales.SaveOpportunityAsync(null, opportunityInput, ct);
        var submitted = (await sales.OpportunityAsync(opportunity, ct)).Record;
        Assert.NotNull(submitted.PlaceId);
        await addressDirectory.SaveAddressAsync(address, addressInput with { City = "Recife", State = "PE", PestType = "Industrial", Version = 1 }, ct);

        var quote = await sales.SaveQuoteAsync(null, new(Guid.NewGuid(), client, opportunity, null, "Manejo mensal", "Mensal", 240m, today.AddDays(20)), ct);
        Assert.Equal(submitted.PlaceId, (await sales.QuoteAsync(quote, ct)).Record.PlaceId);
        await sales.DecideQuoteAsync(quote, PestCommercial.Approved, new(1, "Aceite fictício"), ct);
        var order = await sales.ConvertAsync(quote, new(Guid.NewGuid(), 2, today.AddDays(38), access.User.Id), ct);
        var appointment = await visits.SaveAsync(null, new(Guid.NewGuid(), order, client, access.User.Id, PestVisits.Appointment, null,
            today.AddDays(38), new(9, 15), 30, "Primeiro atendimento", null, null, null), ct);
        Assert.Equal(submitted.PlaceId, (await visits.DetailAsync(appointment, ct)).Item.Visit.PlaceId);
        var past = new DateOnly(today.Year, today.Month, 1).AddMonths(-2).AddDays(4);
        await MoveFixtureScheduleAsync(appointment, past);
        await visits.ChangeAsync(appointment, new(1, "Atendimento fictício realizado"), false, ct);

        var application = await PreparePestApplicationAsync(db, access, audit, product, work, client);
        for (var step = 0; step < product.Stages.Length; step++)
        {
            var detail = await work.GetAsync(order, false, ct);
            if (detail.Next is not { } stage) break;
            var values = stage.Key switch
            {
                "oportunidades" or "orcamentos" => [],
                "visitas" => new Dictionary<string, string?> { ["parada"] = "1" },
                PestInventory.ApplicationStage => application,
                "recebiveis" => new Dictionary<string, string?>(Values(product.Slug, stage)) { ["valor"] = "240.00" },
                _ => Values(product.Slug, stage)
            };
            await work.AdvanceAsync(order, new(Guid.NewGuid(), detail.Order.Version, stage.Key, values), false, ct);
        }
        Assert.NotNull((await work.GetAsync(order, false, ct)).Order.Closed);
        var firstTitle = await db.WorkshopReceivables.AsNoTracking().SingleAsync(row => row.OrderId == order, ct);
        Assert.Equal(240m, firstTitle.Amount);

        var otherAddress = await addressDirectory.SaveAddressAsync(null, addressInput with { Name = "Unidade recorrente " + stamp,
            City = "Recife", State = "PE", PestType = "Industrial" }, ct);
        var occurrence = await visits.SaveAsync(null, new(Guid.NewGuid(), order, client, access.User.Id, PestVisits.Recurring, null,
            today.AddDays(39), new(9, 15), 30, "Atendimento mensal", null, null, appointment, AddressId: otherAddress), ct);
        var period = new DateOnly(today.Year, today.Month, 1).AddMonths(-1);
        await MoveFixtureScheduleAsync(occurrence, period.AddDays(2));
        await visits.ChangeAsync(occurrence, new(1, "Atendimento recorrente realizado"), false, ct);
        var recurring = await receivables.SaveAsync(null, new(client, "Cobrança recorrente", null, "Pix", today, today.AddDays(5), 240m,
            ContractOrder: order, Period: period, Visit: occurrence, Operation: Guid.NewGuid()), ct);
        using var storage = new S3ObjectStore("http://127.0.0.1:1", "teste", "teste", "teste");
        var expenses = new PestExpenses(db, access, audit, product, storage, new FileVerification(null, 0, false));
        var expense = await expenses.SaveAsync(null, new(Guid.NewGuid(), PestExpenses.Commission, "Pessoa fictícia", "Comissão da visita", null,
            today, today.AddDays(5), 25m, order, recurring), null, ct);

        var area = await monitoring.SaveAssetAsync(null, new(client, otherAddress, null, PestMonitoring.Area, "Área vistoriada", stamp, null), ct);
        var point = await monitoring.SaveAssetAsync(null, new(client, otherAddress, area, PestMonitoring.Point, "Ponto vistoriado", stamp, null), ct);
        var inspection = await monitoring.SaveInspectionAsync(null, new(point, null, order, "Indício fictício", today,
            PestMonitoring.EvidenceLevels[0], null, Operation: Guid.NewGuid()), ct);
        await monitoring.ChangeAsync(inspection, new(1, PestMonitoring.Registered, null), ct);

        var operations = new PestReportFilter(PestReports.Operations, today, today, stamp, null, null, null, order,
            City: "joao pessoa", State: "pb", SiteType: "Comercial", Status: PestVisits.Completed, DateBasis: PestReports.CompletedDate);
        var finished = await reports.ReadAsync(operations, 1, false, ct);
        var visit = Assert.Single(finished.Rows);
        Assert.Equal((appointment, today, "João Pessoa", "PB", "Comercial"), (visit.Id, visit.Day, visit.City, visit.State, visit.SiteType));
        Assert.Empty((await reports.ReadAsync(operations with { DateBasis = PestReports.ScheduledDate }, 1, false, ct)).Rows);
        Assert.Equal(appointment, Assert.Single((await reports.ReadAsync(operations with { From = past, To = past,
            DateBasis = PestReports.ScheduledDate }, 1, false, ct)).Rows).Id);
        var inspections = await reports.ReadAsync(operations with { City = "Recife", State = "PE", SiteType = "Industrial", Status = PestMonitoring.Registered }, 1, false, ct);
        Assert.Equal(inspection, Assert.Single(inspections.Rows).Id);

        var finance = new PestReportFilter(PestReports.Financial, today, today, stamp, null, null, null, order, City: "Recife", State: "PE", SiteType: "Industrial");
        var income = await reports.ReadAsync(finance, 1, false, ct);
        Assert.Equal(2, income.Count);
        Assert.Equal(recurring, Assert.Single(income.Rows, line => line.Kind == PestReports.Revenue).Id);
        Assert.Equal(expense, Assert.Single(income.Rows, line => line.Kind == PestReports.Expense).Id);
        Assert.Equal(240m, Assert.Single(income.Metrics, metric => metric.Label == "Receita faturada").Value);
        Assert.Equal(income.Rows, (await reports.ReadAsync(finance, null, true, ct)).Rows);
        Assert.Equal(firstTitle.Id, Assert.Single((await reports.ReadAsync(finance with { City = "João Pessoa", State = "PB", SiteType = "Comercial" }, 1, false, ct)).Rows).Id);

        var other = access.Units.First(unit => unit.CompanyId == access.CompanyId && unit.BranchId != access.BranchId);
        var sibling = await SignIn(db, "admin", other.CompanyId, other.BranchId);
        var siblingAudit = new AccessService(db, sibling);
        var siblingWork = new WorkService(db, sibling, siblingAudit, product);
        var siblingSales = new PestCommercial(db, sibling, siblingAudit, product, new(db, sibling, siblingAudit, product, siblingWork), siblingWork);
        await Assert.ThrowsAsync<MissingRecord>(() => new PestReports(db, sibling, siblingAudit, product, siblingSales).ReadAsync(finance, null, true, ct));
        await transaction.RollbackAsync(ct);

        async Task MoveFixtureScheduleAsync(Guid id, DateOnly day)
        {
            // Simula uma visita agendada em um mês anterior e concluída agora.
            var row = await db.PestVisits.SingleAsync(item => item.Id == id, ct);
            row.Starts = ClimateAgenda.At(day, new TimeOnly(9, 15));
            row.Ends = row.Starts.AddMinutes(30);
            await db.SaveChangesAsync(ct);
        }
    }
}
