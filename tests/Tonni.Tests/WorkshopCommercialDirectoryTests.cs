using System.Data;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task WorkshopCommercialSalesUseIndependentPeriodsAndSumOnlyConfirmedSalesInTheBranch()
    {
        var product = Products.Find("extintores")!;
        await using var db = Open(product.Slug);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var matrix = await SignIn(db, "admin");
        var branch = await new CompanyService(db, matrix, new(db, matrix)).AddBranchAsync("Filial comercial fictícia", "Belo Horizonte", ct);
        var admin = await SignIn(db, "admin", matrix.CompanyId, branch);
        var audit = new AccessService(db, admin);
        var counter = new WorkshopCounter(db, admin, audit, product);
        var stamp = "QA-COM-" + Guid.NewGuid().ToString("N")[..8];
        var client = await new CompanyService(db, admin, audit).AddClientAsync(new("Cliente fictício " + stamp, null, "Rua de teste, 1", "31999990000", "cliente@example.invalid"), ct);
        var addresses = new ClientDirectory(db, admin, audit);
        await addresses.SaveAddressAsync(null, new(client, "A recepção", null, "Rua de teste", "10", "Centro", "Contagem", "MG"), ct);
        await addresses.SaveAddressAsync(null, new(client, "Z oficina", null, "Rua fictícia", "20", "Centro", "Belo Horizonte", "MG"), ct);

        var confirmed = await CreateAsync("120");
        var cancelled = await CreateAsync("50");
        var draft = await CreateAsync("300");
        await counter.PostAsync(confirmed, 1, ct);
        await counter.PostAsync(cancelled, 1, ct);
        await counter.CancelAsync(cancelled, 2, "Cancelamento de teste", ct);
        var today = (await counter.DetailAsync(confirmed, ct)).Sale.Day;
        var yesterday = today.AddDays(-1);
        var midnight = new DateTimeOffset(today.ToDateTime(TimeOnly.MinValue), TimeSpan.FromHours(-3));
        await db.WorkshopCounterSales.Where(row => row.Id == confirmed)
            .ExecuteUpdateAsync(update => update.SetProperty(row => row.Created, midnight.AddMinutes(-1)), ct);

        var all = await counter.DirectoryAsync(new(stamp, City: "Contagem", Sort: "valor"), ct);
        Assert.Equal((3, 1, 120m, 120m), (all.Count, all.ValuedCount, all.Total, all.Average!.Value));
        Assert.Equal(new[] { cancelled, confirmed, draft }, all.Rows.Select(row => row.Sale.Id));
        Assert.All(all.Rows, row => Assert.Equal(("Rua de teste, 10, Centro", "Contagem"), (row.Address, row.City)));
        Assert.Empty((await counter.DirectoryAsync(new(stamp, City: "Horizonte"), ct)).Rows);
        Assert.Equal("Contagem", (await counter.DetailAsync(confirmed, ct)).Location!.City);

        var sold = await counter.DirectoryAsync(new(stamp, BusinessFrom: today, BusinessTo: today), ct);
        Assert.Equal((2, 1, 120m), (sold.Count, sold.ValuedCount, sold.Total));
        Assert.All(sold.Rows, row => Assert.Equal(today, row.SoldOn));
        var created = await counter.DirectoryAsync(new(stamp, CreatedFrom: yesterday, CreatedTo: yesterday,
            BusinessFrom: today, BusinessTo: today, Sort: "cidade"), ct);
        var source = Assert.Single(created.Rows);
        Assert.Equal((confirmed, yesterday, today), (source.Sale.Id, source.CreatedOn, source.SoldOn!.Value));
        var drafts = await counter.DirectoryAsync(new(stamp, WorkshopCounter.Draft), ct);
        Assert.Equal(draft, Assert.Single(drafts.Rows).Sale.Id);
        Assert.Equal(0, drafts.Total);
        Assert.Null(drafts.Average);
        await Assert.ThrowsAsync<InvalidData>(() => counter.DirectoryAsync(new(stamp, CreatedFrom: today, CreatedTo: yesterday), ct));
        await Assert.ThrowsAsync<InvalidData>(() => counter.DirectoryAsync(new(stamp, BusinessTo: new DateOnly(9999, 12, 31)), ct));

        var outside = new WorkshopCounter(db, matrix, new(db, matrix), product);
        Assert.Empty((await outside.DirectoryAsync(new(stamp), ct)).Rows);
        await Assert.ThrowsAsync<MissingRecord>(() => outside.DetailAsync(confirmed, ct));
        var technician = await SignIn(db, "tecnico");
        db.Memberships.Add(new() { CompanyId = admin.CompanyId, BranchId = branch, AccountId = technician.User.Id,
            Role = Roles.Technician, Permissions = [Permission.Operations, Permission.Finance], Active = true });
        await db.SaveChangesAsync(ct);
        technician = await SignIn(db, "tecnico", admin.CompanyId, branch);
        var restricted = new WorkshopCounter(db, technician, new(db, technician), product);
        var restrictedResult = await restricted.DirectoryAsync(new(stamp), ct);
        Assert.False(restrictedResult.ShowLocations);
        Assert.Equal(3, restrictedResult.Count);
        Assert.All(restrictedResult.Rows, row => { Assert.Null(row.City); Assert.Null(row.Address); });
        Assert.Null((await restricted.DetailAsync(confirmed, ct)).Location);
        await Assert.ThrowsAsync<AccessDenied>(() => restricted.DirectoryAsync(new(stamp, City: "Contagem"), ct));
        await Assert.ThrowsAsync<AccessDenied>(() => restricted.DirectoryAsync(new(stamp, Sort: "cidade-desc"), ct));
        await transaction.RollbackAsync(ct);

        Task<Guid> CreateAsync(string amount) => counter.SaveAsync(null, new(Guid.NewGuid(), client, stamp, "Pix", null,
            [new(null, "Serviço avulso fictício", "1", amount)]), ct);
    }
}
