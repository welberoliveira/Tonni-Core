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
    public async Task RentalManagementReportsReconcileAccrualsAndCashAndPreserveBranchAndReportPermissions()
    {
        var product = Products.Find("locacao")!;
        await using var db = Open(product.Slug);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var head = await SignIn(db, "admin");
        var branch = await new CompanyService(db, head, new(db, head)).AddBranchAsync("Filial fictícia para relatórios", "Contagem", ct);
        var access = await SignIn(db, "admin", head.CompanyId, branch);
        var audit = new AccessService(db, access);
        var company = new CompanyService(db, access, audit);
        var client = await company.AddClientAsync(new("Cliente fictício dos relatórios", null, "Rua de Teste", "", ""), ct);
        var cash = new WorkshopCash(db, access, audit, product);
        var receivables = new WorkshopReceivables(db, access, audit, product);
        var payables = new WorkshopPayables(db, access, audit, product);
        var supplier = await new WorkshopSuppliers(db, access, audit, product).SaveAsync(null, new("Fornecedor fictício dos relatórios"), ct);
        var work = new WorkService(db, access, audit, product);
        var date = RentalAvailability.Today;
        var start = date.AddDays(-20);
        var legacy = await work.CreateAsync(new("Ordem fictícia sem cobrança", client, null, date), ct);
        var closed = await db.Orders.SingleAsync(row => row.Id == legacy, ct);
        closed.Closed = DateTimeOffset.UtcNow;
        closed.Amount = 31m;
        await db.SaveChangesAsync(ct);
        var charge = await receivables.SaveAsync(null, new(client, "Cobrança fictícia", "", "Pix", start, date.AddDays(-1), 120m,
            Operation: Guid.NewGuid()), ct);
        var first = await receivables.ReceiveAsync(charge, new(Guid.NewGuid(), 1, date, 40m, "Pix", null), ct);
        await receivables.ReverseAsync(charge, first.Id, new(Guid.NewGuid(), 2, "Estorno fictício"), ct);
        await receivables.ReceiveAsync(charge, new(Guid.NewGuid(), 3, date, 60m, "Pix", null), ct);
        await payables.SaveAsync(null, new(supplier, null, "Conta fictícia", "", date, [new(date, 35m)], Operation: Guid.NewGuid()), ct);
        await cash.SaveAsync(null, new(Guid.NewGuid(), date, WorkshopCash.EntryOut, "Frete fictício", "", 15m, Category: "Frete"), ct);
        await cash.SaveAsync(null, new(Guid.NewGuid(), date, WorkshopCash.EntryIn, "Crédito fictício", "", 25m, Category: WorkshopCash.RentalIncome), ct);

        var service = RentalReports(db, access, product);
        var report = await service.ReadAsync(RentalManagementReports.Dre, start, date, null, null, null, false, ct);
        var overview = await cash.RentalOverviewAsync(start, date, ct);
        Assert.Equal(176m, Assert.Single(report.Sections[0].Rows, row => Equals(row.Cells[0], "Receita operacional bruta")).Cells[1]);
        Assert.Equal(-15m, Assert.Single(report.Sections[0].Rows, row => Equals(row.Cells[0], "Custos diretos")).Cells[1]);
        Assert.Equal(-35m, Assert.Single(report.Sections[0].Rows, row => Equals(row.Cells[0], "Despesas a classificar")).Cells[1]);
        Assert.Equal(overview.Result, report.Sections[2].Rows[^1].Cells[1]);
        Assert.Contains(report.Sections[1].Rows, row => Equals(row.Cells[1], "Ordens encerradas sem cobrança") && Equals(row.Cells[2], 31m));
        Assert.Contains(report.Sections[1].Rows, row => Equals(row.Cells[1], "Frete") && Equals(row.Cells[2], -15m));

        var revenue = await service.ReadAsync(RentalManagementReports.Revenue, start, date, null, null, null, true, ct);
        Assert.Equal(new object?[] { "Total", 151m, 25m, 176m, 60m }, revenue.Sections[0].Rows[^1].Cells);
        var aging = await service.ReadAsync(RentalManagementReports.Delinquency, start, date, null, null, null, false, ct);
        Assert.Equal(new object?[] { "Total vencido", 1, 60m, 0m, 60m }, aging.Sections[0].Rows[^1].Cells);
        Assert.Contains(await db.Audit.Where(row => row.CompanyId == head.CompanyId && row.BranchId == branch).Select(row => row.Action).ToListAsync(ct),
            action => action == "locacao.relatorio_exportar.receita");
        await Assert.ThrowsAsync<InvalidData>(() => service.ReadAsync(RentalManagementReports.Revenue, date.AddDays(-366), date, null, null, null, false, ct));

        var alternate = await SignIn(db, "admin", head.CompanyId, head.BranchId);
        var outside = await RentalReports(db, alternate, product).ReadAsync(RentalManagementReports.Dre, start, date, null, null, null, false, ct);
        Assert.DoesNotContain(outside.Sections[0].Rows, row => Equals(row.Cells[0], "Ordens encerradas sem cobrança") && Equals(row.Cells[1], 31m));
    }

    [Fact]
    public async Task RentalEquipmentReportUsesRecordedReturnsAndProtectsUnassignedBookingsAndPrices()
    {
        var product = Products.Find("locacao")!;
        await using var db = Open(product.Slug);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var technicianId = (await SignIn(db, "tecnico")).User.Id;
        var head = await SignIn(db, "admin");
        var branch = await new CompanyService(db, head, new(db, head)).AddBranchAsync("Filial fictícia de acervo", "Contagem", ct);
        var access = await SignIn(db, "admin", head.CompanyId, branch);
        var audit = new AccessService(db, access);
        var company = new CompanyService(db, access, audit);
        var client = await company.AddClientAsync(new("Cliente fictício do acervo", null, "Rua de Teste", "", ""), ct);
        var work = new WorkService(db, access, audit, product);
        var catalog = new CatalogService(db, access, audit, product);
        var pricing = new RentalPricing(db, access, audit, product);
        var bookings = new RentalBookings(db, access, audit, product, work, company, new(db, access, audit, work, company, pricing), pricing);
        var start = RentalAvailability.Today.AddDays(1);
        var ending = start.AddDays(3);
        var late = ending.AddDays(2);
        const string code = "BET-357";
        var asset = await catalog.CreateAsync(new(code, "Betoneira fictícia", "Teste", null, null), ct);
        db.Memberships.Add(new() { CompanyId = head.CompanyId, BranchId = branch, AccountId = technicianId, Role = Roles.Technician,
            Permissions = [Permission.Reports, Permission.Operations] });
        await db.SaveChangesAsync(ct);
        await work.ConfigureAsync(new([], product.CaseName), ct);
        var first = await bookings.SaveAsync(null, new(Guid.NewGuid(), client, null, [asset], start, ending, null, "200"), ct);
        var hidden = await bookings.SaveAsync(null, new(Guid.NewGuid(), client, null, [asset], start, ending, null, "100"), ct);
        var booked = await bookings.ConfirmAsync(first, 1, ct);
        var order = await work.GetAsync(booked.Order, false, ct);
        await work.EditAsync(booked.Order, new(order.Order.Title, client, technicianId, start, order.Order.Version), ct);
        await Advance("contratos", new() { ["contrato"] = "Contrato fictício", ["responsavel"] = "Recepção fictícia" });
        await Advance("saidas", new() { ["data"] = start.ToString("yyyy-MM-dd"), ["recebedor"] = "Recepção fictícia" });
        await Advance("devolucoes", new() { ["data"] = late.ToString("yyyy-MM-dd"), ["equipamentos_devolvidos"] = code });
        await Advance("vistorias", new() { ["equipamento"] = code, ["estado"] = "Adequada", ["destino"] = WorkService.AvailableStock });
        var maintenance = new RentalMaintenanceService(db, access, audit, work, product);
        await maintenance.SaveAsync(null, new(Guid.NewGuid(), asset, null, "Calibração fictícia", late.AddDays(1), late.AddDays(2),
            access.User.Id, null), ct);

        var service = RentalReports(db, access, product);
        var calendar = await service.ReadAsync(RentalManagementReports.Booked, start, ending, null, null, null, false, ct);
        Assert.Contains(calendar.Sections[1].Rows, row => row.Path == $"/reservas/{hidden:D}" && Equals(row.Cells[^1], 100m));
        var overlap = await service.ReadAsync(RentalManagementReports.Booked, ending, ending, null, null, null, false, ct);
        Assert.Empty(overlap.Sections[1].Rows);
        var history = await service.ReadAsync(RentalManagementReports.Equipment, late, late.AddDays(2), asset, null, null, false, ct);
        var returned = Assert.Single(history.Sections[0].Rows);
        Assert.Equal(late, returned.Cells[5]);
        Assert.Equal("Realizada", returned.Cells[6]);
        Assert.Equal("Adequada", returned.Cells[7]);
        Assert.Equal("Calibração fictícia", Assert.Single(history.Sections[2].Rows).Cells[^1]);

        var tech = await SignIn(db, "tecnico", head.CompanyId, branch);
        var limited = RentalReports(db, tech, product);
        Assert.Equal(new[] { RentalManagementReports.Booked, RentalManagementReports.Equipment, RentalManagementReports.Indicators,
            RentalManagementReports.Started, RentalManagementReports.Popular, RentalManagementReports.Duration, RentalManagementReports.LateReturns,
            RentalManagementReports.ActiveCustomers, RentalManagementReports.WeeklyReport },
            limited.Tabs().Select(tab => tab.Key));
        var own = await limited.ReadAsync(RentalManagementReports.Booked, start, ending, null, null, null, true, ct);
        Assert.Equal($"/reservas/{first:D}", Assert.Single(own.Sections[1].Rows).Path);
        Assert.DoesNotContain("Valor combinado (R$)", own.Sections[1].Columns);
        await Assert.ThrowsAsync<AccessDenied>(() => limited.ReadAsync(RentalManagementReports.Dre, start, ending, null, null, null, true, ct));
        var other = await SignIn(db, "admin", head.CompanyId, head.BranchId);
        await Assert.ThrowsAsync<MissingRecord>(() => RentalReports(db, other, product).ReadAsync(
            RentalManagementReports.Equipment, start, ending, asset, null, null, false, ct));

        async Task Advance(string stage, Dictionary<string, string?> values)
        {
            var current = await work.GetAsync(booked.Order, false, ct);
            await work.AdvanceAsync(booked.Order, new(Guid.NewGuid(), current.Order.Version, stage, values), false, ct);
        }
    }

    private static RentalManagementReports RentalReports(TonniDb db, Access access, Product product)
    {
        var audit = new AccessService(db, access);
        var work = new WorkService(db, access, audit, product);
        var company = new CompanyService(db, access, audit);
        var pricing = new RentalPricing(db, access, audit, product);
        return new(db, access, audit, product, new(db, access, audit, product), new(db, access, audit, product),
            new(db, access, audit, product, work, company, new(db, access, audit, work, company, pricing), pricing));
    }
}
