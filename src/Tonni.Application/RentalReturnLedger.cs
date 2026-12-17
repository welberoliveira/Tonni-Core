using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;

namespace Tonni.Application;

internal sealed class RentalLedgerReceipt
{
    public Guid Id { get; init; }
    public Guid Order { get; init; }
    public int? Quantity { get; init; }
    public DateTime? Day { get; init; }
}

internal static class RentalReturnLedger
{
    public static IQueryable<RentalLedgerReceipt> Confirmed(TonniDb db, Guid company, Guid branch) => db.WorkEvents.AsNoTracking()
        .Where(row => row.CompanyId == company && row.BranchId == branch && row.Stage == WorkService.RentalReturnStage && !row.Held)
        .Select(row => new RentalLedgerReceipt
        {
            Id = row.Id, Order = row.OrderId, Quantity = TonniDb.JsonInteger(row.Values, "$.quantidade"),
            Day = TonniDb.TextDate(TonniDb.JsonText(row.Values, "$.data"))
        });
}
