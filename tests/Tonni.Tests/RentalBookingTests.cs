using System.Data;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task RentalBookingExpiryConfirmationAndCancellationKeepTheCalendarConsistent()
    {
        var product = Products.Find("locacao")!;
        await using var db = Open(product.Slug);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var access = await SignIn(db, "admin");
        var audit = new AccessService(db, access);
        var work = new WorkService(db, access, audit, product);
        var catalog = new CatalogService(db, access, audit, product);
        var company = new CompanyService(db, access, audit);
        var pricing = new RentalPricing(db, access, audit, product);
        var quotes = new RentalQuotes(db, access, audit, work, company, pricing);
        var bookings = new RentalBookings(db, access, audit, product, work, company, quotes, pricing);
        var calendar = new RentalAvailability(db, access, product);
        await work.ConfigureAsync(new([], product.CaseName), ct);
        var today = RentalAvailability.Today;
        var start = today.AddDays(7);
        var end = start.AddDays(3);
        var suffix = Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();
        var code = "RE-TST-" + suffix;
        var asset = await catalog.CreateAsync(new(code, "Betoneira de teste " + suffix, "Unidade de demonstração", null, null), ct);
        var client = (await company.OperationClientsAsync(ct)).First().LocalId;
        var context = new RentalAvailabilityInput(null, code, start, end);
        var input = new RentalBookingInput(Guid.NewGuid(), client, null, [asset], start, end, today.AddDays(2), "450,25");
        await Assert.ThrowsAsync<InvalidData>(() => bookings.SaveAsync(null, input with { AgreedAmount = null }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => bookings.SaveAsync(null, input with { ValidUntil = end }, ct));
        var booking = await bookings.SaveAsync(null, input, ct);
        Assert.Equal(booking, await bookings.SaveAsync(null, input, ct));
        Assert.Equal(1, (await bookings.PreviewAsync(booking, ct)).Quantity);
        Assert.Equal(1, (await calendar.ReadAsync(context, ct)).Available);
        await bookings.HoldAsync(booking, 1, ct);
        await bookings.HoldAsync(booking, 1, ct);
        var held = Assert.Single(Assert.Single((await calendar.ReadAsync(context, ct)).Items).Blocks);
        Assert.Equal(booking, held.Booking);
        Assert.Equal(input.ValidUntil, held.HoldUntil);
        var competitor = await bookings.SaveAsync(null, input with { Operation = Guid.NewGuid() }, ct);
        Assert.Equal(booking, Assert.Single((await bookings.PreviewAsync(competitor, ct)).Conflicts).Booking);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => bookings.HoldAsync(competitor, 1, ct));
        await Assert.ThrowsAsync<InvalidData>(() => catalog.SetActiveAsync(asset, false, 1, ct));

        var expired = await db.RentalBookings.SingleAsync(row => row.Id == booking, ct);
        expired.ValidUntil = today.AddDays(-1);
        await db.SaveChangesAsync(ct);
        Assert.Equal(RentalBookings.Expired, (await bookings.ReadAsync(booking, ct)).Summary.Status);
        Assert.Equal(1, (await calendar.ReadAsync(context, ct)).Available);
        await bookings.SaveAsync(booking, input with { Version = 2, ValidUntil = today.AddDays(3) }, ct);
        Assert.Null((await bookings.ReadAsync(booking, ct)).HeldSince);
        await bookings.HoldAsync(booking, 3, ct);
        var confirmed = await bookings.ConfirmAsync(booking, 4, ct);
        Assert.True(confirmed.Reserved);
        Assert.Equal("contratos", confirmed.NextStage);
        Assert.Equal(confirmed.Order, (await bookings.ConfirmAsync(booking, 4, ct)).Order);
        var recorded = await bookings.ReadAsync(booking, ct);
        Assert.Equal(RentalBookings.Confirmed, recorded.Summary.Status);
        Assert.Equal(450.25m, recorded.AgreedAmount);
        Assert.Equal(booking, Assert.Single((await bookings.ListAsync(code, RentalBookings.Confirmed, 1, ct)).Rows).Id);
        var operation = await work.GetAsync(confirmed.Order, false, ct);
        Assert.Equal("450.25", WorkService.Parse(Assert.Single(operation.History, item => item.Stage == "orcamentos").Values)["valor"]);
        Assert.Equal(1, (await bookings.PreviewCancelAsync(booking, ct)).Released);
        await bookings.CancelAsync(booking, recorded.Version, "Cliente fictício desistiu antes do contrato.", ct);
        await bookings.CancelAsync(booking, recorded.Version, "Cliente fictício desistiu antes do contrato.", ct);
        var closed = await bookings.ReadAsync(booking, ct);
        Assert.Equal(RentalBookings.Cancelled, closed.Summary.Status);
        Assert.Equal(access.User.Name, closed.CancelledBy);
        Assert.Equal(1, (await calendar.ReadAsync(context, ct)).Available);
        var archivedOrder = await work.GetAsync(confirmed.Order, false, ct);
        Assert.True(archivedOrder.Order.Archived);
        await Assert.ThrowsAsync<InvalidData>(() => work.SetArchivedAsync(confirmed.Order, false, archivedOrder.Order.Version, ct));

        await pricing.SaveAsync(null, new(Guid.NewGuid(), asset, today, "35", null, null, null, null), ct);
        var quoteInput = new RentalQuoteInput(Guid.NewGuid(), client, null, "Obra fictícia " + suffix, "Endereço de teste", start, end,
            [asset], null, null, null, false, null);
        var quote = await quotes.SaveAsync(null, quoteInput, ct);
        await quotes.ChangeAsync(quote, new(1, "aprovar", "Responsável fictício"), ct);
        var linked = await bookings.SaveAsync(null, input with { Operation = Guid.NewGuid(), Quote = quote, AgreedAmount = null }, ct);
        await bookings.HoldAsync(linked, 1, ct);
        Assert.Empty(await quotes.PreviewConversionAsync(quote, ct));
        Assert.Equal(linked, (await quotes.ReadAsync(quote, ct)).Booking);
        var quoted = await bookings.ConfirmAsync(linked, 2, ct);
        Assert.True(quoted.Reserved);
        Assert.Equal(quote, (await bookings.ReadAsync(linked, ct)).Quote);
        var current = await work.GetAsync(quoted.Order, false, ct);
        await work.AdvanceAsync(quoted.Order, new(Guid.NewGuid(), current.Order.Version, "contratos", Values(product.Slug, current.Next!)), false, ct);
        Assert.NotNull((await bookings.PreviewCancelAsync(linked, ct)).Problem);

        var membership = await db.Memberships.SingleAsync(row => row.CompanyId == access.CompanyId && row.BranchId == access.BranchId
            && row.AccountId == access.User.Id, ct);
        membership.Role = Roles.Technician;
        membership.Permissions = [Permission.Operations];
        await db.SaveChangesAsync(ct);
        var technician = await SignIn(db, "admin", access.CompanyId, access.BranchId);
        var technicianAudit = new AccessService(db, technician);
        var techWork = new WorkService(db, technician, technicianAudit, product);
        var techCompany = new CompanyService(db, technician, technicianAudit);
        var techPricing = new RentalPricing(db, technician, technicianAudit, product);
        var techQuotes = new RentalQuotes(db, technician, technicianAudit, techWork, techCompany, techPricing);
        var techBookings = new RentalBookings(db, technician, technicianAudit, product, techWork, techCompany, techQuotes, techPricing);
        Assert.Null((await techBookings.ReadAsync(booking, ct)).AgreedAmount);
        Assert.Null((await techBookings.ReadAsync(linked, ct)).Quote);
        await Assert.ThrowsAsync<AccessDenied>(() => techBookings.HoldAsync(competitor, 1, ct));
        await Assert.ThrowsAsync<AccessDenied>(() => techBookings.PreviewCancelAsync(competitor, ct));
    }
}
