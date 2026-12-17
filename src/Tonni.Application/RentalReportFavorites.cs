using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed partial class RentalManagementReports
{
    private IQueryable<RentalReportFavorite> MyFavorites() => db.RentalReportFavorites
        .Where(row => row.CompanyId == access.CompanyId && row.BranchId == access.BranchId && row.AccountId == access.User.Id);

    public async Task<string[]> FavoritesAsync(CancellationToken ct)
    {
        var allowed = Tabs().Select(item => item.Key).ToArray();
        return await MyFavorites().Where(row => allowed.Contains(row.View)).OrderBy(row => row.View)
            .Select(row => row.View).ToArrayAsync(ct);
    }

    public async Task SetFavoriteAsync(string view, bool favorite, CancellationToken ct)
    {
        var tabs = Tabs();
        if (!Views.Any(tab => tab.Key == view)) throw new MissingRecord();
        if (!tabs.Any(tab => tab.Key == view)) throw new AccessDenied();
        if (!await DbScope.LockActiveBranchAsync(db, access.CompanyId, access.BranchId, ct)) throw new MissingRecord();

        var row = await MyFavorites().SingleOrDefaultAsync(item => item.View == view, ct);
        if (favorite && row is null)
            db.RentalReportFavorites.Add(new RentalReportFavorite
            {
                CompanyId = access.CompanyId, BranchId = access.BranchId, AccountId = access.User.Id, View = view
            });
        else if (!favorite && row is not null)
            db.RentalReportFavorites.Remove(row);
        else
            return;

        await db.SaveChangesAsync(ct);
    }
}
