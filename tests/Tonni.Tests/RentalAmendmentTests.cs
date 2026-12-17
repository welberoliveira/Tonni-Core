using System.Data;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task RentalContractChangesProtectAvailabilityCustodyAndOriginalPrice()
    {
        var product = Products.Find("locacao")!;
        await using var db = Open(product.Slug);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var admin = await SignIn(db, "admin");
        var audit = new AccessService(db, admin);
        var work = new WorkService(db, admin, audit, product);
        var company = new CompanyService(db, admin, audit);
        var pricing = new RentalPricing(db, admin, audit, product);
        var quotes = new RentalQuotes(db, admin, audit, work, company, pricing);
        var bookings = new RentalBookings(db, admin, audit, product, work, company, quotes, pricing);
        var directory = new RentalOperationsDirectory(db, admin, audit, bookings, quotes);
        var returns = new RentalDeliveries(db, admin, audit, product, work, new(db, admin, audit, product, new EphemeralDataProtectionProvider()));
        var changes = new RentalAmendments(db, admin, audit, product, bookings);
        var calendar = new RentalAvailability(db, admin, product);
        await work.ConfigureAsync(new([], product.CaseName), ct);
        var today = RentalAvailability.Today;
        var start = today.AddDays(8);
        var end = start.AddDays(3);
        var newEnd = end.AddDays(4);
        var later = newEnd.AddDays(2);
        var code = "ALT-TST-" + Guid.NewGuid().ToString("N")[..8];
        var asset = await new CatalogService(db, admin, audit, product).CreateAsync(new(code, "Equipamento fictício", "Teste de prorrogação", null, null), ct);
        var client = (await company.OperationClientsAsync(ct)).First().LocalId;
        var input = new RentalBookingInput(Guid.NewGuid(), client, null, [asset], start, end, today.AddDays(3), "450,25");
        var booking = await bookings.SaveAsync(null, input, ct);
        var reserving = await bookings.ConfirmAsync(booking, 1, ct);
        var extension = new RentalAmendmentInput(Guid.NewGuid(), reserving.Order, RentalAmendments.Extension, newEnd, "Novo prazo fictício.", "49,75");
        await Assert.ThrowsAsync<MissingRecord>(() => changes.PreviewDraftAsync(extension, ct));
        await AdvanceAsync(reserving.Order, "contratos");
        var orderCode = (await work.GetAsync(reserving.Order, false, ct)).Order.Number;
        Assert.Equal(end, Assert.Single((await directory.ListAsync(new(orderCode, null, null, null), ct)).Rows).Ends);
        Assert.Contains(await changes.EligibleAsync(null, ct), contract => contract.Order == reserving.Order);
        var preview = await changes.PreviewDraftAsync(extension, ct);
        Assert.True(preview.Ready);
        Assert.Equal(500m, preview.RevisedTotal);
        Assert.Equal(1, preview.Units);
        Assert.False((await changes.PreviewDraftAsync(extension with { NewEnd = start }, ct)).Ready);
        var id = await changes.SaveAsync(null, extension, ct);
        Assert.Equal(id, await changes.SaveAsync(null, extension, ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => changes.SaveAsync(null, extension with { Extra = "1" }, ct));
        var stale = await changes.SaveAsync(null, extension with { Operation = Guid.NewGuid(), NewEnd = later, Extra = "0" }, ct);
        await changes.SetArchivedAsync(id, 1, true, ct);
        Assert.Equal(id, Assert.Single((await changes.ListAsync(reserving.Order, null, RentalAmendments.Archived, 1, ct)).Rows).Id);
        await changes.SetArchivedAsync(id, 2, false, ct);
        await changes.SaveAsync(id, extension with { Version = 3, Reason = "Acordo fictício atualizado." }, ct);

        var competitor = await bookings.SaveAsync(null, input with { Operation = Guid.NewGuid(), Starts = end, Ends = newEnd }, ct);
        await bookings.HoldAsync(competitor, 1, ct);
        Assert.Equal(competitor, Assert.Single((await changes.PreviewSavedAsync(id, ct)).Conflicts).Booking);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => changes.ApplyAsync(id, 4, ct));
        Assert.Equal(end, (await bookings.ReadAsync(booking, ct)).Summary.Ends);
        await bookings.CancelAsync(competitor, 2, "Bloqueio fictício cancelado.", ct);
        await changes.ApplyAsync(id, 4, ct);
        await changes.ApplyAsync(id, 4, ct);
        Assert.Equal(newEnd, (await bookings.ReadAsync(booking, ct)).Summary.Ends);
        Assert.Equal(newEnd, Assert.Single((await directory.ListAsync(new(orderCode, null, newEnd, newEnd), ct)).Rows).Ends);
        Assert.Equal(0, (await calendar.ReadAsync(new(null, code, end, newEnd), ct)).Available);
        Assert.Equal(newEnd, Assert.Single(await db.Reservations.AsNoTracking().Where(row => row.OrderId == reserving.Order).ToArrayAsync(ct)).Ends);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => changes.ApplyAsync(stale, 1, ct));
        await Assert.ThrowsAsync<InvalidData>(() => changes.SetArchivedAsync(id, 5, true, ct));
        Assert.Equal(1, await db.Audit.CountAsync(row => row.Action == "locacao.contrato_prorrogar" && row.EntityId == id, ct));
        var detail = await changes.ReadAsync(id, ct);
        Assert.Equal(admin.User.Name, detail.Author);
        Assert.Equal(id, Assert.Single((await changes.ListAsync(reserving.Order, detail.Row.Code, RentalAmendments.Applied, 1, ct)).Rows).Id);

        var cancel = new RentalAmendmentInput(Guid.NewGuid(), reserving.Order, RentalAmendments.Cancellation, null, "Cancelamento fictício.", null);
        var lateCancellation = await changes.SaveAsync(null, cancel, ct);
        await AdvanceAsync(reserving.Order, "saidas", values => values["data"] = start.ToString("yyyy-MM-dd"));
        var pending = new RentalReturnDirectoryFilter(orderCode, RentalDeliveries.PendingReturn, newEnd, newEnd);
        Assert.Equal(newEnd, Assert.Single((await returns.ListReturnsAsync(pending, ct)).Rows).Due);
        Assert.False((await changes.PreviewSavedAsync(lateCancellation, ct)).Ready);
        await Assert.ThrowsAsync<InvalidData>(() => changes.ApplyAsync(lateCancellation, 1, ct));
        Assert.Equal(newEnd, (await work.BookingStageAsync(reserving.Order, "devolucoes", ct))!.Ends);
        await changes.SaveAsync(stale, extension with { NewEnd = later, Version = 1, Extra = "25" }, ct);
        Assert.Equal(525m, (await changes.PreviewSavedAsync(stale, ct)).RevisedTotal);
        await changes.ApplyAsync(stale, 2, ct);
        Assert.Empty((await returns.ListReturnsAsync(pending, ct)).Rows);
        Assert.Equal(later, Assert.Single((await returns.ListReturnsAsync(pending with { From = later, To = later }, ct)).Rows).Due);
        await AdvanceAsync(reserving.Order, "devolucoes", values => values["data"] = later.ToString("yyyy-MM-dd"));
        await AdvanceAsync(reserving.Order, "vistorias");
        var historical = await db.RentalBookings.SingleAsync(row => row.Id == booking, ct);
        historical.AgreedAmount = null;
        await db.SaveChangesAsync(ct);
        var source = await work.BookingStageAsync(reserving.Order, "receber", ct);
        Assert.Equal("450.25", source!.Fields["valor"]);
        Assert.Equal("74.75", source.Fields["acrescimo"]);
        await Assert.ThrowsAsync<InvalidData>(() => AdvanceAsync(reserving.Order, "receber", values =>
        {
            values.Remove("valor");
            values["acrescimo"] = "1";
        }));
        await AdvanceAsync(reserving.Order, "receber", values => values.Remove("valor"));
        var completed = await work.GetAsync(reserving.Order, false, ct);
        Assert.Equal(525m, completed.Order.Amount);
        Assert.Equal(end.ToString("yyyy-MM-dd"), WorkService.Parse(Assert.Single(completed.History, row => row.Stage == "reservas").Values)["fim"]);
        Assert.Equal(1, (await calendar.ReadAsync(new(null, code, end, newEnd), ct)).Available);

        var secondBooking = await bookings.SaveAsync(null, input with { Operation = Guid.NewGuid() }, ct);
        var second = await bookings.ConfirmAsync(secondBooking, 1, ct);
        await AdvanceAsync(second.Order, "contratos");
        var cancellation = await changes.SaveAsync(null, cancel with { Order = second.Order, Operation = Guid.NewGuid() }, ct);
        Assert.Equal(1, (await changes.PreviewSavedAsync(cancellation, ct)).Units);
        await changes.ApplyAsync(cancellation, 1, ct);
        await changes.ApplyAsync(cancellation, 1, ct);
        Assert.True((await work.GetAsync(second.Order, false, ct)).Order.Archived);
        Assert.Equal(RentalBookings.Cancelled, (await bookings.ReadAsync(secondBooking, ct)).Summary.Status);
        Assert.Equal(1, (await calendar.ReadAsync(new(null, code, start, end), ct)).Available);

        var other = admin.Units.First(unit => unit.BranchId != admin.BranchId);
        var outside = await SignIn(db, "admin", other.CompanyId, other.BranchId);
        var outsideChanges = new RentalAmendments(db, outside, new AccessService(db, outside), product, bookings);
        await Assert.ThrowsAsync<MissingRecord>(() => outsideChanges.ReadAsync(id, ct));
        await Assert.ThrowsAsync<MissingRecord>(() => outsideChanges.ApplyAsync(id, 4, ct));
        await SignIn(db, "admin", admin.CompanyId, admin.BranchId);
        var membership = await db.Memberships.SingleAsync(row => row.CompanyId == admin.CompanyId && row.BranchId == admin.BranchId
            && row.AccountId == admin.User.Id, ct);
        membership.Role = Roles.Technician;
        membership.Permissions = [Permission.Operations];
        await db.SaveChangesAsync(ct);
        var technician = await SignIn(db, "admin", admin.CompanyId, admin.BranchId);
        var technicianChanges = new RentalAmendments(db, technician, new AccessService(db, technician), product, bookings);
        Assert.Null((await technicianChanges.ReadAsync(id, ct)).Extra);
        await Assert.ThrowsAsync<AccessDenied>(() => technicianChanges.SaveAsync(null, extension, ct));
        var unassigned = await db.Orders.SingleAsync(row => row.Id == reserving.Order, ct);
        unassigned.AssignedId = null;
        await db.SaveChangesAsync(ct);
        await Assert.ThrowsAsync<MissingRecord>(() => technicianChanges.ReadAsync(id, ct));

        async Task AdvanceAsync(Guid order, string stage, Action<Dictionary<string, string?>>? fill = null)
        {
            var current = await work.GetAsync(order, false, ct);
            Assert.Equal(stage, current.Next?.Key);
            var values = Values(product.Slug, current.Next!);
            fill?.Invoke(values);
            await work.AdvanceAsync(order, new(Guid.NewGuid(), current.Order.Version, stage, values), false, ct);
        }
    }
}
