using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

public sealed partial class RentalCalendar
{
    private IQueryable<RentalBooking> LocalBookings(Guid company, Guid branch) =>
        db.RentalBookings.AsNoTracking().IgnoreQueryFilters().Where(row => row.CompanyId == company && row.BranchId == branch);
    private IQueryable<RentalDelivery> LocalDeliveries(Guid company, Guid branch) =>
        db.RentalDeliveries.AsNoTracking().IgnoreQueryFilters().Where(row => row.CompanyId == company && row.BranchId == branch);

    private async Task<RentalCalendarEvent?> EventAsync(Guid company, Guid branch, Source source, CancellationToken ct)
    {
        if (source.Kind == Delivery)
        {
            var delivery = await (from row in LocalDeliveries(company, branch)
                join booking in LocalBookings(company, branch) on row.BookingId equals booking.Id
                where row.Id == source.Id && row.Cancelled == null && booking.Cancelled == null && booking.Confirmed != null
                select new { booking.Number, row.ScheduledAt, row.CompletedEventId }).SingleOrDefaultAsync(ct);
            if (delivery is null) return null;
            var deliveryTitle = delivery.CompletedEventId.HasValue ? "Entrega concluída" : "Entrega de locação";
            return new($"Tonni · {deliveryTitle} {RentalBookings.Code(delivery.Number)}", null, null,
                delivery.ScheduledAt, delivery.ScheduledAt.AddHours(1));
        }

        var item = await LocalBookings(company, branch).Where(row => row.Id == source.Id && row.Confirmed != null && row.Cancelled == null)
            .Select(row => new { row.Number, row.Starts, row.Ends, row.OrderId }).SingleOrDefaultAsync(ct);
        if (item is null) return null;
        var code = RentalBookings.Code(item.Number);
        if (source.Kind == Booking) return new($"Tonni · Locação {code}", item.Starts, item.Ends);

        if (item.OrderId is Guid order)
        {
            var total = await db.Reservations.AsNoTracking().CountAsync(row => row.CompanyId == company && row.BranchId == branch && row.OrderId == order, ct);
            var receipts = RentalReturnLedger.Confirmed(db, company, branch).Where(row => row.Order == order);
            if (total > 0 && await receipts.SumAsync(row => row.Quantity, ct) >= total && await receipts.MaxAsync(row => row.Day, ct) is DateTime day)
            {
                var date = DateOnly.FromDateTime(day);
                return new($"Tonni · Devolução concluída {code}", date, date.AddDays(1));
            }
        }
        return new($"Tonni · Devolução prevista {code}", item.Ends, item.Ends.AddDays(1));
    }
}
