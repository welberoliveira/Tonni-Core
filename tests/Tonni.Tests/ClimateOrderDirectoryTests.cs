using System.Data;
using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task ClimateOrderDirectoryCombinesOperationalFiltersAndTheExistingBillingFlow()
    {
        var product = Products.Find("climatizacao")!;
        await using var db = Open(product.Slug);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var technician = await SignIn(db, "tecnico");
        var admin = await SignIn(db, "admin", technician.CompanyId, technician.BranchId);
        var audit = new AccessService(db, admin);
        var work = new WorkService(db, admin, audit, product);
        var billing = new ClimateBilling(db, admin, audit, product);
        var board = new ClimateOrderBoard(db, admin, work, product);
        var directory = new ClimateOrderDirectory(db, admin, audit, work, board, billing, product);
        var customers = new CompanyService(db, admin, audit);
        var key = Guid.NewGuid().ToString("N")[..8];
        var client = await customers.AddClientAsync(new("Cliente carteira " + key, null, "Rua de teste, 5", "", ""), ct);
        var differentClient = await customers.AddClientAsync(new("Outro cliente " + key, null, "Rua de teste, 9", "", ""), ct);
        var day = ClimateAgenda.LocalDay(DateTimeOffset.UtcNow);
        var delayed = await work.CreateAsync(new("Com atraso " + key, client, technician.User.Id, day.AddDays(-1)), ct);
        var unassigned = await work.CreateAsync(new("Sem responsável " + key, client, null, day), ct);
        var archived = await work.CreateAsync(new("Arquivada " + key, client, null, day.AddDays(-1)), ct);
        await work.SetArchivedAsync(archived, true, 1, ct);
        await work.CreateAsync(new("Outro cliente com atraso " + key, differentClient, technician.User.Id, day.AddDays(-2)), ct);
        for (var i = 0; i < 8; i++)
            await work.CreateAsync(new($"Ordem em dia {i} {key}", client, technician.User.Id, day), ct);

        var first = await FinishAsync("Primeira pronta", 125, true);
        var second = await FinishAsync("Segunda pronta", 75, true);
        var billedOrder = await FinishAsync("Cobrança direta", 50, false);
        var directBill = await billing.ByOrderAsync(billedOrder, ct);
        Assert.NotNull(directBill);
        var filter = new ClimateOrderDirectoryFilter(key, Client: client, Size: 10);

        var all = await directory.ReadAsync(filter, ct);
        Assert.Equal(new ClimateOrderDirectoryCounts(13, 1, 3), all.Counts);
        Assert.Equal(2, all.Pages);
        Assert.Equal(10, all.Rows.Count);
        var next = await directory.ReadAsync(filter with { Page = 2 }, ct);
        Assert.Equal(3, next.Rows.Count);
        Assert.Empty(all.Rows.Select(row => row.Order.Id).Intersect(next.Rows.Select(row => row.Order.Id)));
        Assert.Contains(all.Clients, option => option.Id == client);
        Assert.Contains(all.Technicians, option => option.Id == technician.User.Id);
        var late = Assert.Single((await directory.ReadAsync(filter with
        { Status = ClimateOrderDirectory.Overdue, Technician = technician.User.Id }, ct)).Rows);
        Assert.Equal(delayed, late.Order.Id);
        Assert.True(late.Overdue);
        Assert.Equal("Aberta", late.Status);
        Assert.Equal(unassigned, Assert.Single((await directory.ReadAsync(filter with { Technician = Guid.Empty }, ct)).Rows).Order.Id);
        Assert.Equal(archived, Assert.Single((await directory.ReadAsync(filter with { Status = ClimateOrderDirectory.Archived }, ct)).Rows).Order.Id);
        Assert.Equal(late.Order.Id, Assert.Single((await directory.ReadAsync(filter with { Search = late.Order.Code }, ct)).Rows).Order.Id);
        await Assert.ThrowsAsync<InvalidData>(() => directory.ReadAsync(filter with { Size = 24 }, ct));

        var toBill = filter with { Status = ClimateOrderDirectory.ToBill };
        var pending = (await directory.ReadAsync(toBill, ct)).Rows;
        Assert.Equal(new[] { first, second }.Order(), pending.Where(row => row.ReadyForClosing).Select(row => row.Order.Id).Order());
        Assert.Equal(directBill, Assert.Single(pending, row => row.OutstandingBill.HasValue).OutstandingBill);
        var selected = await billing.ClosingOptionsAsync(client, null, null, ct, [first, second]);
        Assert.Equal(200, selected.Orders.Sum(row => row.Amount));
        var group = await billing.CloseOrdersAsync(new(Guid.NewGuid(), client, null, null, [first, second], 200, day, null), ct);
        var grouped = (await directory.ReadAsync(toBill, ct)).Rows.Where(row => row.OutstandingBill == group).ToArray();
        Assert.Equal(2, grouped.Length);
        Assert.All(grouped, row => Assert.False(row.ReadyForClosing));
        await billing.PayAsync(group, new(Guid.NewGuid(), 1, day, 200, "Pix", null), ct);
        Assert.Equal(billedOrder, Assert.Single((await directory.ReadAsync(toBill, ct)).Rows).Order.Id);
        Assert.True(await db.Audit.AnyAsync(row => row.Action == "clima.ordens_consultar_cobranca"
            && row.BranchId == admin.BranchId && row.ActorId == admin.User.Id && row.Detail == null, ct));

        var field = await SignIn(db, "tecnico", technician.CompanyId, technician.BranchId);
        var fieldAudit = new AccessService(db, field);
        var fieldWork = new WorkService(db, field, fieldAudit, product);
        var restricted = new ClimateOrderDirectory(db, field, fieldAudit, fieldWork, new(db, field, fieldWork, product),
            new(db, field, fieldAudit, product), product);
        var allowed = await restricted.ReadAsync(filter with { Size = 25 }, ct);
        Assert.Null(allowed.Counts.ToBill);
        Assert.DoesNotContain(allowed.Rows, row => row.Order.Id == unassigned);
        Assert.All(allowed.Rows, row => Assert.Null(row.OutstandingBill));
        await Assert.ThrowsAsync<AccessDenied>(() => restricted.ReadAsync(toBill, ct));

        var outsideUnit = admin.Units.First(unit => unit.Administrator && unit.BranchId != admin.BranchId);
        var outside = await SignIn(db, "admin", outsideUnit.CompanyId, outsideUnit.BranchId);
        var outsideAudit = new AccessService(db, outside);
        var outsideWork = new WorkService(db, outside, outsideAudit, product);
        var isolated = new ClimateOrderDirectory(db, outside, outsideAudit, outsideWork, new(db, outside, outsideWork, product),
            new(db, outside, outsideAudit, product), product);
        Assert.Empty((await isolated.ReadAsync(filter, ct)).Rows);
        await transaction.RollbackAsync(ct);

        async Task<Guid> FinishAsync(string title, decimal amount, bool deferred)
        {
            var id = await PrepareClimateClosingOrderAsync(work, client, technician.User.Id, $"{title} {key}", day, ct);
            var order = await work.GetAsync(id, false, ct);
            var values = new Dictionary<string, string?> { ["valor"] = amount.ToString("0.00", CultureInfo.InvariantCulture) };
            if (deferred) values[ClimateBillingMode.Field] = ClimateBillingMode.Deferred;
            else values["vencimento"] = day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            Assert.True((await work.AdvanceAsync(id, new(Guid.NewGuid(), order.Order.Version, "recebimentos", values), false, ct)).Completed);
            return id;
        }
    }
}
