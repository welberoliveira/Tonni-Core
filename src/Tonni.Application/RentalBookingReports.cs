using Microsoft.EntityFrameworkCore;

namespace Tonni.Application;

internal sealed record RentalBookedReportRow(Guid Id, string Code, string Client, DateOnly Starts, DateOnly Ends, string Status, int Quantity,
    decimal? Amount, DateOnly? Returned = null, bool Inspected = false, string? Condition = null);
internal sealed record RentalBookedTotals(string Status, int Count, int Units, decimal? Amount);

public sealed partial class RentalBookings
{
    internal async Task<(RentalBookedReportRow[] Rows, RentalBookedTotals[] Totals)> ReportPeriodAsync(DateOnly from, DateOnly to, string? status,
        int offset, int limit, bool includeMoney, CancellationToken ct)
    {
        Require();
        var rows = Rows().Where(row => row.Booking.Starts <= to && row.Booking.Ends > from);
        if (!string.IsNullOrEmpty(status))
        {
            if (!States.Contains(status)) throw new InvalidData("Selecione uma situação disponível.");
            rows = rows.Where(row => row.Status == status);
        }
        var showMoney = includeMoney && Finance;
        var totals = await rows.GroupBy(row => row.Status).Select(group => new RentalBookedTotals(group.Key, group.Count(),
            group.Sum(row => row.Quantity), showMoney ? group.Sum(row => row.Booking.AgreedAmount) : null)).ToArrayAsync(ct);
        var page = await rows.OrderByDescending(row => row.Booking.Starts).ThenByDescending(row => row.Booking.Number)
            .Skip(offset).Take(limit)
            .Select(row => new { row.Booking.Id, row.Booking.Number, row.Client, row.Booking.Starts, row.Booking.Ends, row.Status, row.Quantity,
                Amount = showMoney ? row.Booking.AgreedAmount : null }).ToArrayAsync(ct);
        return (page.Select(row => new RentalBookedReportRow(row.Id, Code(row.Number), row.Client, row.Starts, row.Ends,
            row.Status, row.Quantity, row.Amount)).ToArray(), totals);
    }

    internal async Task<RentalBookedReportRow[]> ReportEquipmentAsync(Guid asset, string code, DateOnly start, DateOnly end,
        int offset, int limit, CancellationToken ct)
    {
        Require();
        var items = Items(db, Company, Branch).AsNoTracking().Where(item => item.AssetId == asset || (item.AssetId == null && item.Code == code));
        var reservations = db.Reservations.AsNoTracking().Where(row => row.CompanyId == Company && row.BranchId == Branch);
        var returned = db.RentalReturnedUnits.AsNoTracking().Where(row => row.CompanyId == Company && row.BranchId == Branch);
        var returns = from item in items
                      join booking in Local.AsNoTracking() on item.BookingId equals booking.Id
                      join unit in reservations on new { booking.OrderId, Asset = item.Code } equals new { OrderId = (Guid?)unit.OrderId, unit.Asset }
                      join entry in returned on unit.Id equals entry.Id
                      where entry.OrderId == unit.OrderId
                      select new { item.BookingId, entry.Id, entry.ReturnedOn, entry.InspectionEventId, entry.Condition };
        var page = await Rows().Where(row => items.Any(item => item.BookingId == row.Booking.Id)
                && ((row.Booking.Starts <= end && row.Booking.Ends > start) || returns
                    .Any(entry => entry.BookingId == row.Booking.Id && entry.ReturnedOn >= start && entry.ReturnedOn <= end)))
            .OrderByDescending(row => row.Booking.Starts).ThenByDescending(row => row.Booking.Number).Skip(offset).Take(limit)
            .Select(row => new { row.Booking.Id, row.Booking.Number, row.Client, row.Booking.Starts, row.Booking.Ends, row.Status, row.Quantity })
            .ToArrayAsync(ct);
        if (page.Length == 0) return [];

        var ids = page.Select(row => row.Id).ToArray();
        var entries = await returns.Where(entry => ids.Contains(entry.BookingId))
            .OrderByDescending(entry => entry.ReturnedOn).ThenByDescending(entry => entry.Id).ToArrayAsync(ct);
        var latest = entries.GroupBy(entry => entry.BookingId).ToDictionary(group => group.Key, group => group.First());
        return page.Select(row =>
        {
            var entry = latest.GetValueOrDefault(row.Id);
            return new RentalBookedReportRow(row.Id, Code(row.Number), row.Client, row.Starts, row.Ends, row.Status, row.Quantity,
                null, entry?.ReturnedOn, entry?.InspectionEventId is not null, entry?.Condition);
        }).ToArray();
    }
}
