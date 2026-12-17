using System.Data;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task RentalReportsByCustomerKeepActivityAndNetCashIndependentAndPreserveAbcTies()
    {
        await using var db = Open("locacao");
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var product = Products.Find("locacao")!;
        var ct = CancellationToken.None;
        var technician = (await SignIn(db, "tecnico")).User.Id;
        var matrix = await SignIn(db, "admin");
        var companyId = matrix.CompanyId;
        var branch = await new CompanyService(db, matrix, new(db, matrix)).AddBranchAsync("Filial fictícia de carteira", "Contagem", ct);
        var admin = await SignIn(db, "admin", companyId, branch);
        var audit = new AccessService(db, admin);
        var company = new CompanyService(db, admin, audit);
        var work = new WorkService(db, admin, audit, product);
        var receipts = new WorkshopReceivables(db, admin, audit, product);
        var adminReports = RentalReports(db, admin, product);
        var today = RentalAvailability.Today;
        var start = today.AddDays(-30);
        var previous = start.AddDays(-10);
        var yday = today.AddDays(-1);
        db.Memberships.Add(new Membership { CompanyId = companyId, BranchId = branch, AccountId = technician,
            Role = Roles.Technician, Permissions = [Permission.Operations, Permission.Reports] });
        await db.SaveChangesAsync(ct);

        var main = await Customer("Álamo");
        var beta = await Customer("Beta");
        var tie = await Customer("Cais");
        var middle = await Customer("Doca");
        var small = await Customer("Eco");
        var last = await Customer("Foz");
        var reversalOnly = await Customer("Giro");
        var zero = await Customer("Horizonte");
        var inactive = await Customer("Cliente que parou");
        var returned = await Customer("Cliente que retornou");
        var archived = await Customer("Cliente arquivado");
        await Customer("Cliente sem locação");

        var duplicate = await Dispatch(main, start, technician);
        db.WorkEvents.Add(Exit(duplicate, start, held: false));
        await Dispatch(main, yday);
        await Dispatch(beta, today.AddDays(-5));
        await Dispatch(inactive, previous);
        await Dispatch(inactive, yday, held: true);
        await Dispatch(returned, previous);
        await Dispatch(returned, today);
        await Dispatch(archived, previous);
        (await db.ClientUnits.SingleAsync(row => row.Id == archived, ct)).Active = false;
        await db.SaveChangesAsync(ct);

        var bill = await Charge(main, 85m);
        await receipts.ReceiveAsync(bill, new(Guid.NewGuid(), 1, start, 40m, "Pix", ""), ct);
        await receipts.ReceiveAsync(bill, new(Guid.NewGuid(), 2, yday, 30m, "Pix", ""), ct);
        await Payment(beta, 8m, start);
        await Payment(beta, 7m, start);
        var betaReversed = await Payment(beta, 3m, previous);
        await receipts.ReverseAsync(betaReversed.Title, betaReversed.Payment, new(Guid.NewGuid(), 2, "Estorno fictício"), ct);
        await Payment(tie, 12m, start);
        await Payment(middle, 4m, start);
        await Payment(small, 1m, start);
        await Payment(last, 1m, start);
        var only = await Payment(reversalOnly, 7m, previous);
        await receipts.ReverseAsync(only.Title, only.Payment, new(Guid.NewGuid(), 2, "Estorno de baixa anterior"), ct);
        var full = await Payment(zero, 5m, start);
        await receipts.ReverseAsync(full.Title, full.Payment, new(Guid.NewGuid(), 2, "Estorno integral fictício"), ct);
        var cash = new WorkshopCash(db, admin, audit, product);
        await cash.SaveAsync(null, new(Guid.NewGuid(), start, WorkshopCash.EntryIn, "Receita sem cliente", "", 500m), ct);

        var activity = await Read(RentalManagementReports.ActiveCustomers);
        Assert.Equal(new object?[] { "Álamo", 2, yday }, activity.Sections[0].Rows[0].Cells);
        Assert.Equal($"/clientes?id={main:D}", activity.Sections[0].Rows[0].Path);
        Assert.DoesNotContain(activity.Sections[0].Rows, row => Equals(row.Cells[0], "Cliente que parou"));

        var inactiveReport = await Read(RentalManagementReports.InactiveCustomers);
        var past = Assert.Single(inactiveReport.Sections[0].Rows);
        Assert.Equal(new object?[] { "Cliente que parou", previous, today.DayNumber - previous.DayNumber, 1 }, past.Cells);
        Assert.Equal($"/clientes?id={inactive:D}", past.Path);
        var historical = await Read(RentalManagementReports.InactiveCustomers, to: yday);
        Assert.Contains(historical.Sections[0].Rows, row => Equals(row.Cells[0], "Cliente que retornou"));
        var later = await adminReports.ReadAsync(RentalManagementReports.InactiveCustomers, today.AddDays(1), today.AddDays(6), null, null, null, false, ct);
        Assert.Empty(later.Sections[0].Rows);

        var revenue = await Read(RentalManagementReports.CustomerRevenue);
        Assert.Equal(new object?[] { 8, 108m, 15m, 93m }, Assert.Single(revenue.Sections[0].Rows).Cells);
        var betaRow = Assert.Single(revenue.Sections[1].Rows, row => Equals(row.Cells[0], "Beta"));
        Assert.Equal(new object?[] { "Beta", 2, 15m, 3m, 12m, 7.5m }, betaRow.Cells);
        var negative = Assert.Single(revenue.Sections[1].Rows, row => Equals(row.Cells[0], "Giro"));
        Assert.Equal(-7m, negative.Cells[4]);
        Assert.Null(negative.Cells[5]);
        Assert.Equal("Álamo", Assert.Single((await Read(RentalManagementReports.CustomerRevenue, search: "alamo")).Sections[1].Rows).Cells[0]);

        var abc = await Read(RentalManagementReports.CustomerAbc);
        Assert.Equal(new[] { 3, 1, 2 }, abc.Sections[0].Rows.Select(row => Assert.IsType<int>(row.Cells[1])));
        Assert.Equal(new[] { 94m, 4m, 2m }, abc.Sections[0].Rows.Select(row => Assert.IsType<decimal>(row.Cells[2])));
        Assert.Equal(new object?[] { 2, -7m }, Assert.Single(abc.Sections[2].Rows).Cells);
        var narrowed = await Read(RentalManagementReports.CustomerAbc, search: "cais", customerClass: " a ");
        Assert.Equal("A", narrowed.Filter.Selection?.CustomerClass);
        Assert.Equal(new object?[] { "Cais", "A", 12m, "12,0%", "94,0%" }, Assert.Single(narrowed.Sections[1].Rows).Cells);
        Assert.Equal(abc.Sections[0].Rows[0].Cells, narrowed.Sections[0].Rows[0].Cells);
        Assert.Empty((await Read(RentalManagementReports.CustomerAbc, search: "cais", customerClass: "C")).Sections[1].Rows);
        await Assert.ThrowsAsync<InvalidData>(() => Read(RentalManagementReports.CustomerAbc, customerClass: "Z"));
        Assert.Contains("Concentração por cliente", Encoding.UTF8.GetString(RentalManagementReportOutput.Csv(narrowed)));
        Assert.Contains("Concentração por cliente", Encoding.Latin1.GetString(RentalManagementReportOutput.Pdf(narrowed)));

        var schedule = new RentalReportSchedules(db, admin, audit, product, adminReports);
        var input = new RentalReportScheduleInput("Curva fictícia", RentalManagementReports.CustomerAbc, RentalReportSchedules.Monthly, 1,
            new(8, 0), "csv", admin.User.Id, Operation: Guid.NewGuid(), Selection: new(Search: "Cais", CustomerClass: " a "));
        var saved = await schedule.SaveAsync(null, input, ct);
        Assert.Equal(saved, await schedule.SaveAsync(null, input, ct));
        Assert.Equal(new RentalReportSelection(Search: "Cais", CustomerClass: "A"), (await schedule.ReadAsync(saved, 1, ct)).Input.Selection);

        var tech = await SignIn(db, "tecnico", companyId, branch);
        var limited = RentalReports(db, tech, product);
        var assigned = await limited.ReadAsync(RentalManagementReports.ActiveCustomers, start, today, null, null, null, true, ct);
        var assignedRow = Assert.Single(assigned.Sections[0].Rows);
        Assert.Equal(new object?[] { "Álamo", 1, start }, assignedRow.Cells);
        Assert.Null(assignedRow.Path);
        await Assert.ThrowsAsync<AccessDenied>(() => limited.ReadAsync(RentalManagementReports.InactiveCustomers, start, today, null, null, null, false, ct));
        await Assert.ThrowsAsync<AccessDenied>(() => limited.ReadAsync(RentalManagementReports.CustomerAbc, start, today, null, null, null, true, ct));
        var outside = await SignIn(db, "admin", companyId, matrix.BranchId);
        var other = await RentalReports(db, outside, product).ReadAsync(RentalManagementReports.CustomerRevenue, start, today,
            null, null, null, true, ct, selection: new(Search: "Álamo"));
        Assert.Empty(other.Sections[1].Rows);
        await tx.RollbackAsync(ct);

        Task<Guid> Customer(string name) => company.AddClientAsync(new(name, null, "Rua fictícia", "", ""), ct);

        async Task<Guid> Dispatch(Guid customer, DateOnly day, Guid? assignment = null, bool held = false)
        {
            var order = await work.CreateAsync(new("Ordem fictícia de locação", customer, assignment, today), ct);
            db.WorkEvents.Add(Exit(order, day, held));
            await db.SaveChangesAsync(ct);
            return order;
        }

        WorkEvent Exit(Guid order, DateOnly day, bool held) => new()
        {
            CompanyId = companyId, BranchId = branch, OrderId = order, ActorId = admin.User.Id, OperationId = Guid.NewGuid(),
            Stage = RentalDeliveries.StageKey, Created = DateTimeOffset.UtcNow, Held = held, ResultVersion = 1,
            Values = JsonSerializer.Serialize(new { data = day.ToString("yyyy-MM-dd") })
        };

        Task<Guid> Charge(Guid customer, decimal amount) => receipts.SaveAsync(null,
            new(customer, "Recebível fictício", null, "Pix", previous, today, amount, Operation: Guid.NewGuid()), ct);

        async Task<(Guid Title, Guid Payment)> Payment(Guid customer, decimal amount, DateOnly when)
        {
            var title = await Charge(customer, amount);
            var result = await receipts.ReceiveAsync(title, new(Guid.NewGuid(), 1, when, amount, "Pix", ""), ct);
            return (title, result.Id);
        }

        Task<RentalManagementReport> Read(string view, DateOnly? to = null, string? search = null, string? customerClass = null) =>
            adminReports.ReadAsync(view, start, to ?? today, null, null, null, false, ct,
                selection: new(Search: search, CustomerClass: customerClass));
    }
}
