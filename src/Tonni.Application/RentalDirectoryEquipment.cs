using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record RentalEquipmentReference(string Code, string? Name);

public sealed partial class RentalDeliveries
{
    private IQueryable<Reservation> DirectoryReservations => db.Reservations.AsNoTracking()
        .Where(row => row.CompanyId == Company && row.BranchId == Branch);
    private IQueryable<CatalogItem> DirectoryCatalog => db.Catalog.AsNoTracking()
        .Where(row => row.CompanyId == Company && row.BranchId == Branch);
    private IQueryable<RentalBookingItem> DirectoryBookingItems => RentalBookings.Items(db, Company, Branch).AsNoTracking();

    private (IQueryable<Guid> Orders, IQueryable<Guid> Bookings) FindDirectoryEquipment(string search)
    {
        var catalog = DirectoryCatalog;
        var orders = DirectoryReservations.Where(item => item.Asset.Contains(search)
            || catalog.Any(asset => asset.Code == item.Asset && asset.Name.Contains(search))).Select(item => item.OrderId);
        var bookings = DirectoryBookingItems.Where(item => item.Code.Contains(search) || item.Name.Contains(search)).Select(item => item.BookingId);
        return (orders, bookings);
    }

    private async Task<Dictionary<Guid, RentalEquipmentReference[]>> ReadDirectoryEquipmentAsync(
        (Guid Order, Guid? Booking)[] entries, CancellationToken ct)
    {
        var orderIds = entries.Select(row => row.Order).ToArray();
        var bookingIds = entries.Where(row => row.Booking.HasValue).Select(row => row.Booking!.Value).ToArray();
        var preserved = (await DirectoryBookingItems.Where(row => bookingIds.Contains(row.BookingId)).Select(row => new
            { row.BookingId, Asset = new RentalEquipmentReference(row.Code, row.Name) }).ToArrayAsync(ct)).ToLookup(row => row.BookingId, row => row.Asset);
        var recorded = (await (from unit in DirectoryReservations
                               where orderIds.Contains(unit.OrderId)
                               join asset in DirectoryCatalog on unit.Asset equals asset.Code into matches
                               from asset in matches.DefaultIfEmpty()
                               select new { unit.OrderId, Asset = new RentalEquipmentReference(unit.Asset, asset == null ? null : asset.Name) })
                        .ToArrayAsync(ct)).ToLookup(row => row.OrderId, row => row.Asset);
        return entries.ToDictionary(row => row.Order, row => (row.Booking.HasValue ? preserved[row.Booking.Value] : []).Concat(recorded[row.Order])
            .DistinctBy(asset => asset.Code, StringComparer.OrdinalIgnoreCase).OrderBy(asset => asset.Code, StringComparer.OrdinalIgnoreCase).ToArray());
    }
}
