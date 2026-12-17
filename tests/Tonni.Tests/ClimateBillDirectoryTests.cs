using System.Data;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task ClimateBillDirectoryPreservesClientOriginAndPeriodAcrossPagesAndExport()
    {
        var product = Products.Find("climatizacao")!;
        await using var db = Open(product.Slug);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var field = await SignIn(db, "tecnico");
        var admin = await SignIn(db, "admin", field.CompanyId, field.BranchId);
        var audit = new AccessService(db, admin);
        var clients = new CompanyService(db, admin, audit);
        var work = new WorkService(db, admin, audit, product);
        var billing = new ClimateBilling(db, admin, audit, product);
        var stamp = Guid.NewGuid().ToString("N")[..8];
        var client = await clients.AddClientAsync(new("Cliente lançamentos " + stamp, null, "Rua de teste, 100", "", ""), ct);
        var different = await clients.AddClientAsync(new("Outro cliente " + stamp, null, "Rua de teste, 20", "", ""), ct);
        var today = ClimateAgenda.LocalDay(DateTimeOffset.UtcNow);
        var month = new DateOnly(today.Year, today.Month, 1);
        var order = await work.CreateAsync(new("Ordem de despesas " + stamp, client, null, today), ct);
        var linked = await AddAsync(client, "Despesa vinculada", ClimateBilling.Expense, today, order);
        var prior = await AddAsync(client, "Cobrança do mês anterior", ClimateBilling.Income, month.AddDays(-1));
        var unrelated = await AddAsync(different, "Despesa de outro cliente", ClimateBilling.Expense, today);
        for (var index = 0; index < 11; index++)
            await AddAsync(client, $"Despesa avulsa {index}", ClimateBilling.Expense, today);
        await billing.PayAsync(linked, new(Guid.NewGuid(), 1, today, 30m, "Pix", null), ct);

        var filter = new ClimateBillFilter(stamp, ClimateBilling.Expense, Client: client, Period: "atual", Size: 10);
        var first = await billing.DirectoryAsync(filter, ct);
        var second = await billing.DirectoryAsync(filter with { Page = 2 }, ct);
        Assert.Equal(12, first.Total);
        Assert.Equal(2, first.Pages);
        Assert.Equal(month, first.Filter.From);
        Assert.Equal(month.AddMonths(1).AddDays(-1), first.Filter.To);
        Assert.Contains(first.Clients, item => item.Id == client);
        Assert.Equal(10, first.Rows.Count);
        Assert.Equal(2, second.Rows.Count);
        Assert.Empty(first.Rows.Select(row => row.Id).Intersect(second.Rows.Select(row => row.Id)));
        var exported = await billing.ReadListAsync(filter with { Page = 2 }, true, ct);
        Assert.Equal(first.Rows.Concat(second.Rows).Select(row => row.Id), exported.Select(row => row.Id));
        Assert.DoesNotContain(exported, row => row.Id == unrelated || row.Id == prior);
        Assert.True(await db.Audit.AnyAsync(row => row.Action == "clima.financeiro_exportar"
            && row.BranchId == admin.BranchId && row.ActorId == admin.User.Id, ct));

        var byOrder = await billing.DirectoryAsync(filter with { Order = order, Origin = "ordem" }, ct);
        var expense = Assert.Single(byOrder.Rows);
        Assert.Equal(linked, expense.Id);
        Assert.Equal("Parcial", expense.Status);
        Assert.Equal("Ordem de serviço", expense.OriginLabel);
        Assert.Equal(70m, expense.Balance);
        Assert.Empty((await billing.DirectoryAsync(filter with { Order = order, Origin = "manual" }, ct)).Rows);
        Assert.Equal(prior, Assert.Single((await billing.DirectoryAsync(filter with
        {
            Period = "passado", Kind = ClimateBilling.Income, State = "Vencido"
        }, ct)).Rows).Id);
        Assert.Empty(await billing.ReadListAsync(filter with { Page = 50 }, false, ct));
        Assert.Equal(2, (await billing.DirectoryAsync(filter with { Page = 50 }, ct)).Filter.Page);
        await Assert.ThrowsAsync<InvalidData>(() => billing.DirectoryAsync(filter with { Size = 24 }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => billing.DirectoryAsync(filter with { Period = null, From = today, To = today.AddDays(-1) }, ct));

        await db.ClientUnits.Where(row => row.Id == client).ExecuteUpdateAsync(update => update.SetProperty(row => row.Active, false), ct);
        Assert.Contains((await billing.DirectoryAsync(filter, ct)).Clients, item => item.Id == client);
        Assert.DoesNotContain(await billing.ClientsAsync(ct), item => item.Id == client);
        Assert.Contains(await billing.ClientsAsync(ct, client), item => item.Id == client);

        var technician = await SignIn(db, "tecnico", field.CompanyId, field.BranchId);
        var denied = new ClimateBilling(db, technician, new(db, technician), product);
        await Assert.ThrowsAsync<AccessDenied>(() => denied.DirectoryAsync(filter, ct));
        await Assert.ThrowsAsync<AccessDenied>(() => denied.ReadListAsync(filter, true, ct));

        var outsideUnit = admin.Units.First(unit => unit.Administrator && unit.BranchId != admin.BranchId);
        var outside = await SignIn(db, "admin", outsideUnit.CompanyId, outsideUnit.BranchId);
        var isolated = new ClimateBilling(db, outside, new(db, outside), product);
        var results = await isolated.DirectoryAsync(filter, ct);
        Assert.Empty(results.Rows);
        Assert.DoesNotContain(results.Clients, option => option.Id == client);
        await transaction.RollbackAsync(ct);

        async Task<Guid> AddAsync(Guid customer, string title, string kind, DateOnly due, Guid? origin = null) =>
            await billing.SaveAsync(null, new(Guid.NewGuid(), customer, null, origin, kind, $"{title} {stamp}", due, 100m), ct);
    }
}
