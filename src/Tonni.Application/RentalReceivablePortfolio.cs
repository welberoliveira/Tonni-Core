using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record RentalReceivableBalance(int Count, decimal Principal);
public sealed record RentalReceivablePortfolio(DateOnly Month, RentalReceivableBalance DueInMonth, RentalReceivableBalance Overdue);

public static class RentalReceivableOrder
{
    public const string Due = "vencimento";
    public const string Payment = "pagamento";
    public const string Recent = "recentes";
    public const string Client = "cliente";
    public const string Amount = "valor";
    public static IReadOnlyList<(string Value, string Label)> Options { get; } =
        [(Due, "Vencimento mais próximo"), (Payment, "Pagamento mais recente"), (Recent, "Mais recentes"),
            (Client, "Cliente de A a Z"), (Amount, "Maior valor")];

    public static DateOnly Month(string? value, DateOnly fallback)
    {
        if (string.IsNullOrEmpty(value)) return new(fallback.Year, fallback.Month, 1);
        if (value.Length != 7 || !DateOnly.TryParseExact(value + "-01", "yyyy-MM-dd", CultureInfo.InvariantCulture,
                DateTimeStyles.None, out var month) || month.Year is < 1001 or > 9998)
            throw new InvalidData("Informe um mês de vencimento válido.");
        return month;
    }
}

public sealed partial class WorkshopReceivables
{
    public async Task<RentalReceivablePortfolio> RentalPortfolioAsync(string? search, Guid? client, DateOnly month, CancellationToken ct)
    {
        if (!IsRental) throw new MissingRecord();
        Require();
        var today = WorkshopPayables.Today;
        var first = new DateOnly(month.Year, month.Month, 1);
        var last = first.AddMonths(1).AddDays(-1);
        var open = Schedule(search, WithBalance, null, null, true, null, client, null, today);
        var totals = await open.GroupBy(_ => 1).Select(group => new
        {
            DueCount = group.Count(row => row.DueOn >= first && row.DueOn <= last),
            DuePrincipal = group.Sum(row => row.DueOn >= first && row.DueOn <= last ? row.Amount - row.Received : 0m),
            OverdueCount = group.Count(row => row.DueOn < today),
            OverduePrincipal = group.Sum(row => row.DueOn < today ? row.Amount - row.Received : 0m)
        }).SingleOrDefaultAsync(ct);
        audit.Log(Branch, "locacao.recebiveis_indicadores");
        await db.SaveChangesAsync(ct);
        return new(first, new(totals?.DueCount ?? 0, totals?.DuePrincipal ?? 0), new(totals?.OverdueCount ?? 0, totals?.OverduePrincipal ?? 0));
    }

    private IQueryable<WorkshopReceivable> RentalSearch(IQueryable<WorkshopReceivable> titles, string search, ushort titleNumber, ushort orderNumber)
    {
        var reserved = db.Reservations.AsNoTracking().Where(row => row.CompanyId == Company && row.BranchId == Branch);
        var catalog = db.Catalog.AsNoTracking().Where(row => row.CompanyId == Company && row.BranchId == Branch);
        var legacyMatches = reserved.Where(row => row.Asset.Contains(search)
            || catalog.Any(asset => asset.Code == row.Asset && asset.Name.Contains(search))).Select(row => (Guid?)row.OrderId);
        var bookingMatches = from booking in RentalBookings.Within(db, Company, Branch).AsNoTracking()
                             join item in RentalBookings.Items(db, Company, Branch).AsNoTracking() on booking.Id equals item.BookingId
                             where booking.OrderId != null && (item.Code.Contains(search) || item.Name.Contains(search))
                             select booking.OrderId;
        var orderMatches = Orders.Where(row => row.SequenceNumber == orderNumber).Select(row => (Guid?)row.Id);
        return titles.Where(row => row.SequenceNumber == titleNumber || row.ClientName.Contains(search) ||
            row.Description.Contains(search) || row.Reference.Contains(search) || row.OrderId != null &&
            (bookingMatches.Contains(row.OrderId) || legacyMatches.Contains(row.OrderId) || orderMatches.Contains(row.OrderId)));
    }
}
