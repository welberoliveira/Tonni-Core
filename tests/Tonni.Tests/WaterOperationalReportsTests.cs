using System.Data;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Infrastructure;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task WaterOperationalReportsReconcileOpenPartsReceiptsReversalsAndCash()
    {
        var product = Products.Find("agua-e-gas")!;
        await using var db = Open(product.Slug);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var initial = await SignIn(db, "admin");
        var branch = await new CompanyService(db, initial, new(db, initial))
            .AddBranchAsync("Filial fictícia dos relatórios " + Guid.NewGuid().ToString("N")[..8], "Contagem", ct);
        var admin = await SignIn(db, "admin", initial.CompanyId, branch);
        var audit = new AccessService(db, admin);
        var company = new CompanyService(db, admin, audit);
        var work = new WorkService(db, admin, audit, product);
        var receivables = new WorkshopReceivables(db, admin, audit, product);
        var payables = new WorkshopPayables(db, admin, audit, product);
        var cash = new WorkshopCash(db, admin, audit, product);
        var reports = new WaterOperationalReports(db, admin, audit, product, receivables, payables, cash,
            new(db, admin, audit, product, work), company);
        var baseline = await reports.SummaryAsync(ct);
        var today = WorkshopPayables.Today;
        var tag = Guid.NewGuid().ToString("N")[..9];
        var client = await company.AddClientAsync(new("Cliente " + tag, null, "Rua de teste, 10", "Compras", "teste@example.invalid"), ct);
        var supplier = await new WaterPurchasing(db, admin, audit, new(db, admin, audit, product))
            .SaveSupplierAsync(null, new("Fornecedor " + tag, null), ct);

        var previousMonth = WorkshopCash.MonthOf(today).AddDays(-1);
        var historical = await receivables.SaveAsync(null, new(client, "Cobrança de período anterior " + tag, null, "Pix",
            previousMonth, previousMonth, 7m, Operation: Guid.NewGuid()), ct);
        await receivables.ReceiveAsync(historical, new(Guid.NewGuid(), 1, previousMonth, 7m, "Pix", tag), ct);
        var income = await receivables.SaveAsync(null, new(client, "Cobrança " + tag, tag, "Pix", today, today, 120m,
            Parts: [new(today, 80), new(today.AddDays(2), 40)], Operation: Guid.NewGuid()), ct);
        await receivables.ReceiveAsync(income, new(Guid.NewGuid(), 1, today, 30m, "Pix", tag, 1), ct);
        var toReverse = await receivables.ReceiveAsync(income, new(Guid.NewGuid(), 2, today, 20m, "Pix", tag, 1), ct);
        await receivables.ReverseAsync(income, toReverse.Id, new(Guid.NewGuid(), 3, "Estorno fictício"), ct);
        var payable = await payables.SaveAsync(null, new(supplier, null, "Conta " + tag, tag, today,
            [new(today.AddDays(1), 90m)], Operation: Guid.NewGuid()), ct);
        await payables.PayAsync(payable, 1, new(Guid.NewGuid(), 1, today, 35m, "Pix", tag), ct);
        var cancelled = await payables.SaveAsync(null, new(supplier, null, "Cancelada " + tag, tag, today,
            [new(today, 44m)], Operation: Guid.NewGuid()), ct);
        await payables.CancelAsync(cancelled, 1, "Cancelamento fictício", ct);
        await cash.SaveAsync(null, new(Guid.NewGuid(), today, WorkshopCash.EntryIn, "Avulso " + tag, null, 10m), ct);

        var open = await reports.ReadAsync(WaterOperationalReports.Receivable, new(null, null, tag), false, ct);
        Assert.Equal(2, open.Count);
        Assert.Equal(new[] { 50m, 40m }, open.Rows.Select(row => row.Cells.Last().Amount!.Value));
        Assert.Equal(90m, open.Metrics.Last().Amount);
        Assert.Equal(WorkshopPayables.Partial, open.Rows[0].Cells[4].Text);
        var day = await reports.ReadAsync(WaterOperationalReports.Receivable, new(today, today, tag), true, ct);
        Assert.Equal(50m, day.Metrics.Last().Amount);
        Assert.Single(day.Rows);
        var outgoing = await reports.ReadAsync(WaterOperationalReports.Payable, new(null, null, tag), false, ct);
        Assert.Equal(55m, Assert.Single(outgoing.Rows).Cells.Last().Amount);
        Assert.Equal(55m, outgoing.Metrics.Last().Amount);

        var received = await reports.ReadAsync(WaterOperationalReports.Received, new(today, today, tag), false, ct);
        Assert.Equal(3, received.Count);
        Assert.Equal(new[] { 50m, 20m, 30m }, received.Metrics.Select(metric => metric.Amount));
        Assert.Contains(received.Rows, row => row.Cells[2].Text == WorkshopCash.ReverseReceipt && row.Cells.Last().Amount == -20m);
        var ledger = await reports.ReadAsync(WaterOperationalReports.Cash, new(today, today, tag), true, ct);
        Assert.Equal(5, ledger.Count);
        Assert.Equal(5m, ledger.Rows.Sum(row => row.Cells[^2].Amount));
        Assert.Equal(60m, ledger.Metrics[1].Amount);
        Assert.Equal(55m, ledger.Metrics[2].Amount);
        var summary = await reports.SummaryAsync(ct);
        Assert.Equal((37m, 90m, 55m, 12m),
            (summary.Received - baseline.Received, summary.Receivable - baseline.Receivable,
             summary.Payable - baseline.Payable, summary.Cash - baseline.Cash));

        foreach (var report in new[] { open, outgoing, received, ledger })
        {
            var pdf = Encoding.Latin1.GetString(await reports.PdfAsync(report, ct));
            Assert.StartsWith("%PDF-", pdf);
            Assert.Contains(tag, pdf);
        }
        await Assert.ThrowsAsync<InvalidData>(() => reports.ReadAsync(WaterOperationalReports.Cash, new(today, today.AddDays(-1), null), false, ct));
        Assert.Contains(await db.Audit.Where(row => row.Action == "agua.relatorio_exportar" && row.BranchId == admin.BranchId).ToListAsync(ct),
            row => row.Detail == WaterOperationalReports.Cash);
        await transaction.RollbackAsync(ct);
    }

    [Fact]
    public async Task WaterOperationalReportsKeepPagePrintAndPdfScopedToFilialAndPermission()
    {
        var product = Products.Find("agua-e-gas")!;
        await using var db = Open(product.Slug);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var technician = await SignIn(db, "tecnico");
        var admin = await SignIn(db, "admin", technician.CompanyId, technician.BranchId);
        var audit = new AccessService(db, admin);
        var company = new CompanyService(db, admin, audit);
        var work = new WorkService(db, admin, audit, product);
        var reports = For(admin);
        var day = WorkshopPayables.Today.AddDays(1);
        var tag = Guid.NewGuid().ToString("N")[..9];
        var client = await company.AddClientAsync(new("Cliente " + tag, null, "Rua de teste, 10", "Setor de compras", "cliente@example.invalid"), ct);
        var first = await work.CreateAsync(new("Instalação " + tag, client, technician.User.Id, day,
            WaterAppointment: new(day, new TimeOnly(10, 35))), ct);
        for (var i = 1; i <= 25; i++)
            await work.CreateAsync(new($"Atendimento {tag} {i:D2}", client, null, day), ct);

        Assert.Equal(6, WaterOperationalReports.Available(admin.Unit).Count);
        var page = await reports.ReadAsync(WaterOperationalReports.Agenda, new(null, null, tag), false, ct);
        var next = await reports.ReadAsync(WaterOperationalReports.Agenda, new(null, null, tag, 2), false, ct);
        var all = await reports.ReadAsync(WaterOperationalReports.Agenda, new(null, null, tag, 2), true, ct);
        Assert.Equal((26, 25, 1, 26, 1), (page.Count, page.Rows.Count, next.Rows.Count, all.Rows.Count, all.Filter.Page));
        Assert.Equal(page.Rows.Concat(next.Rows).Select(row => row.Source), all.Rows.Select(row => row.Source));
        var byDay = await reports.ReadAsync(WaterOperationalReports.Agenda, new(day, day, tag), true, ct);
        Assert.Equal($"/ordens/{first:D}", Assert.Single(byDay.Rows).Source);
        Assert.Contains("10:35", Encoding.Latin1.GetString(await reports.PdfAsync(byDay, ct)));

        var directory = await reports.ReadAsync(WaterOperationalReports.Clients, new(null, null, tag), false, ct);
        Assert.Equal("cliente@example.invalid", Assert.Single(directory.Rows).Cells[2].Text);
        Assert.Contains(tag, Encoding.Latin1.GetString(await reports.PdfAsync(directory, ct)));
        var alternate = admin.Units.First(unit => unit.CompanyId == admin.CompanyId && unit.BranchId != admin.BranchId);
        var outside = await SignIn(db, "admin", alternate.CompanyId, alternate.BranchId);
        Assert.Empty((await For(outside).ReadAsync(WaterOperationalReports.Clients, new(null, null, tag), true, ct)).Rows);
        Assert.Empty((await For(outside).ReadAsync(WaterOperationalReports.Agenda, new(null, null, tag), false, ct)).Rows);

        await SignIn(db, "admin", admin.CompanyId, admin.BranchId);
        var membership = await db.Memberships.SingleAsync(row => row.CompanyId == admin.CompanyId
            && row.BranchId == admin.BranchId && row.AccountId == technician.User.Id, ct);
        membership.Permissions = [Permission.Operations, Permission.Reports];
        membership.Version++;
        await db.SaveChangesAsync(ct);
        technician = await SignIn(db, "tecnico", admin.CompanyId, admin.BranchId);
        Assert.Equal(WaterOperationalReports.Agenda, Assert.Single(WaterOperationalReports.Available(technician.Unit)).Key);
        var assigned = await For(technician).ReadAsync(WaterOperationalReports.Agenda, new(null, null, tag), true, ct);
        Assert.Equal($"/ordens/{first:D}", Assert.Single(assigned.Rows).Source);
        foreach (var key in new[] { WaterOperationalReports.Clients, WaterOperationalReports.Cash, WaterOperationalReports.Receivable,
                     WaterOperationalReports.Payable, WaterOperationalReports.Received })
            await Assert.ThrowsAsync<AccessDenied>(() => For(technician).ReadAsync(key, new(null, null, null), true, ct));
        await transaction.RollbackAsync(ct);

        WaterOperationalReports For(Access context)
        {
            var security = new AccessService(db, context);
            return new(db, context, security, product, new(db, context, security, product), new(db, context, security, product),
                new(db, context, security, product), new(db, context, security, product, new(db, context, security, product)),
                new(db, context, security));
        }
    }
}
