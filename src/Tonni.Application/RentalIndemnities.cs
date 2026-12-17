using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record RentalIndemnity(string Code, decimal Damage, decimal Cleaning);

public static class RentalIndemnities
{
    public const string CleaningRequired = "limpeza_necessaria";
    public const string Confirmed = "confirmar_indenizacoes";

    private static IQueryable<Reservation> Units(TonniDb db, WorkOrder order) => db.Reservations.Where(row =>
        row.CompanyId == order.CompanyId && row.BranchId == order.BranchId && row.OrderId == order.Id);

    internal static async Task CaptureAsync(TonniDb db, WorkOrder order, CancellationToken ct)
    {
        var units = await Units(db, order).Where(row => row.Active).ToArrayAsync(ct);
        var codes = units.Select(unit => unit.Asset).Distinct().ToArray();
        if (codes.Length == 0) return;
        var fees = await (from asset in db.Catalog.AsNoTracking()
                          join profile in db.RentalAssetProfiles.AsNoTracking() on asset.Id equals profile.Id
                          where asset.CompanyId == order.CompanyId && asset.BranchId == order.BranchId && codes.Contains(asset.Code)
                          select new { asset.Code, profile.DamageFee, profile.CleaningFee })
            .ToDictionaryAsync(row => row.Code, StringComparer.OrdinalIgnoreCase, ct);
        foreach (var unit in units)
        {
            if (!fees.TryGetValue(unit.Asset, out var fee)) continue;
            unit.DamageFee = fee.DamageFee;
            unit.CleaningFee = fee.CleaningFee;
        }
    }

    internal static Task<RentalIndemnity[]> ContractAsync(TonniDb db, WorkOrder order, CancellationToken ct) =>
        Units(db, order).AsNoTracking().Where(row => row.DamageFee > 0 || row.CleaningFee > 0).OrderBy(row => row.Asset)
            .Select(row => new RentalIndemnity(row.Asset, row.DamageFee, row.CleaningFee)).ToArrayAsync(ct);

    internal static Task<RentalIndemnity[]> AssessedAsync(TonniDb db, WorkOrder order, CancellationToken ct) =>
        (from unit in Units(db, order).AsNoTracking()
         join returned in db.RentalReturnedUnits.AsNoTracking() on unit.Id equals returned.Id
         where returned.CompanyId == order.CompanyId && returned.BranchId == order.BranchId
             && returned.OrderId == order.Id && returned.InspectionEventId != null
             && (returned.Condition == WorkService.DamagedUnit && unit.DamageFee > 0 || returned.CleaningRequired && unit.CleaningFee > 0)
         orderby unit.Asset
         select new RentalIndemnity(unit.Asset, returned.Condition == WorkService.DamagedUnit ? unit.DamageFee : 0m,
             returned.CleaningRequired ? unit.CleaningFee : 0m)).ToArrayAsync(ct);
}
