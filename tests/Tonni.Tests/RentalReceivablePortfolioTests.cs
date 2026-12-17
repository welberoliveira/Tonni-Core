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
    public async Task RentalReceivablePortfolioUsesConfirmedEquipmentAndReconcilesTheSameOpenInstallmentsAfterReversal()
    {
        var product = Products.Find("locacao")!;
        await using var db = Open(product.Slug);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var matrix = await SignIn(db, "admin");
        var branch = await new CompanyService(db, matrix, new(db, matrix))
            .AddBranchAsync("Carteira fictícia " + Guid.NewGuid().ToString("N")[..8], "Contagem", ct);
        var admin = await SignIn(db, "admin", matrix.CompanyId, branch);
        var audit = new AccessService(db, admin);
        var company = new CompanyService(db, admin, audit);
        var work = new WorkService(db, admin, audit, product);
        var pricing = new RentalPricing(db, admin, audit, product);
        var quotes = new RentalQuotes(db, admin, audit, work, company, pricing);
        var reservations = new RentalBookings(db, admin, audit, product, work, company, quotes, pricing);
        var receivables = new WorkshopReceivables(db, admin, audit, product);
        await work.ConfigureAsync(new([], product.CaseName), ct);
        var today = WorkshopPayables.Today;
        var month = new DateOnly(today.Year, today.Month, 1);
        var last = month.AddMonths(1).AddDays(-1);
        var client = await company.AddClientAsync(new("Cliente fictício da carteira", null, "Rua de Teste", "", ""), ct);
        var asset = await new CatalogService(db, admin, audit, product).CreateAsync(
            new("BE-001", "Betoneira original fictícia", null, null, null), ct);
        var booking = await reservations.SaveAsync(null, new(Guid.NewGuid(), client, null, [asset], today.AddDays(1),
            today.AddDays(3), today.AddDays(1), "200"), ct);
        var confirmed = await reservations.ConfirmAsync(booking, 1, ct);
        var order = await db.Orders.SingleAsync(row => row.Id == confirmed.Order, ct);
        var detail = await db.Catalog.SingleAsync(row => row.Id == asset, ct);
        detail.Name = "Betoneira renomeada";
        order.Amount = 200m;
        var eventRow = new WorkEvent
        {
            CompanyId = admin.CompanyId, BranchId = admin.BranchId, OrderId = order.Id, ActorId = admin.User.Id,
            Stage = "receber", OperationId = Guid.NewGuid(), ResultVersion = order.Version + 1, Created = DateTimeOffset.UtcNow
        };
        db.WorkEvents.Add(eventRow);
        var linked = await WorkshopReceivables.AddFromBillingAsync(db, order, eventRow,
            new Dictionary<string, string> { ["vencimento"] = today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) }, ct);
        await db.SaveChangesAsync(ct);

        var overdue = await ChargeAsync("Título vencido", month.AddDays(-1), 120m);
        var paid = await ChargeAsync("Título liquidado", today, 80m);
        var cancelled = await ChargeAsync("Título cancelado", today, 25m);
        var part = await receivables.ReceiveAsync(overdue, new(Guid.NewGuid(), 1, today, 40m, "Pix", null), ct);
        await receivables.ReceiveAsync(paid, new(Guid.NewGuid(), 1, today.AddDays(-1), 80m, "Pix", null), ct);
        await receivables.SetCancelledAsync(cancelled, 1, true, "Registro fictício cancelado", ct);

        var portfolio = await receivables.RentalPortfolioAsync(null, client, month, ct);
        Assert.Equal(new RentalReceivableBalance(1, 200m), portfolio.DueInMonth);
        Assert.Equal(new RentalReceivableBalance(1, 80m), portfolio.Overdue);
        var matching = await receivables.RentalPortfolioAsync("original fictícia", null, month, ct);
        Assert.Equal(new RentalReceivableBalance(1, 200m), matching.DueInMonth);
        Assert.Equal(linked, Assert.Single(await ListAsync("original fictícia", WorkshopReceivables.WithBalance, month, last)).Id);
        Assert.Equal(linked, Assert.Single(await ListAsync(RecordCode.Format(order.SequenceNumber, RecordCode.OrderPrefix), null, null, null)).Id);
        Assert.Equal(paid, Assert.Single(await ListAsync(null, WorkshopPayables.Settled, month, last)).Id);
        Assert.Equal(overdue, Assert.Single(await ListAsync(null, WorkshopPayables.Overdue, null, null)).Id);
        Assert.Equal(new[] { linked, overdue }, (await ListAsync(null, WorkshopReceivables.WithBalance, null, null, RentalReceivableOrder.Amount)).Select(row => row.Id));
        Assert.Equal(new[] { overdue, paid }, (await ListAsync(null, null, null, null, RentalReceivableOrder.Payment)).Take(2).Select(row => row.Id));
        await Assert.ThrowsAsync<InvalidData>(() => ListAsync(null, null, null, null, "inexistente"));

        await receivables.ReverseAsync(overdue, part.Id, new(Guid.NewGuid(), 2, "Recebimento fictício estornado"), ct);
        Assert.Equal(new RentalReceivableBalance(1, 120m), (await receivables.RentalPortfolioAsync(null, client, month, ct)).Overdue);
        var afterReturn = Assert.Single(await ListAsync(null, WorkshopPayables.Overdue, null, null));
        Assert.Equal(120m, afterReturn.Balance);
        Assert.Null(afterReturn.LastPayment);
        Assert.True(await db.Audit.AnyAsync(row => row.BranchId == branch && row.Action == "locacao.recebiveis_indicadores", ct));

        var other = await SignIn(db, "admin", matrix.CompanyId, matrix.BranchId);
        var outside = new WorkshopReceivables(db, other, new(db, other), product);
        Assert.Equal(0, (await outside.RentalPortfolioAsync("original fictícia", client, month, ct)).DueInMonth.Count);
        await Assert.ThrowsAsync<MissingRecord>(() => outside.GetAsync(linked, ct));
        var membership = await db.Memberships.SingleAsync(row => row.CompanyId == admin.CompanyId && row.BranchId == admin.BranchId &&
            row.AccountId == admin.User.Id, ct);
        membership.Role = Roles.Technician;
        membership.Permissions = [Permission.Operations];
        await db.SaveChangesAsync(ct);
        var tech = await SignIn(db, "admin", admin.CompanyId, admin.BranchId);
        var restricted = new WorkshopReceivables(db, tech, new(db, tech), product);
        await Assert.ThrowsAsync<AccessDenied>(() => restricted.RentalPortfolioAsync(null, null, month, ct));
        await transaction.RollbackAsync(ct);

        Task<Guid> ChargeAsync(string description, DateOnly dueOn, decimal amount) => receivables.SaveAsync(null,
            new(client, description, null, "Pix", month.AddDays(-10), dueOn, amount, Operation: Guid.NewGuid()), ct);

        Task<IReadOnlyList<ReceivableRow>> ListAsync(string? query, string? status, DateOnly? from, DateOnly? to, string? sort = null) =>
            receivables.ListAsync(query, status, from, to, 1, 25, false, ct, byPart: true, client: client, rentalSort: sort);
    }
}
