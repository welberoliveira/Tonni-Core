using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public static class WaterDocumentBrand
{
    internal static IQueryable<WaterDocumentBrandRevision> Revisions(TonniDb db, Guid company) =>
        db.WaterDocumentBrandRevisions.Where(row => row.CompanyId == company).OrderByDescending(row => row.Version);

    internal static Task<int?> CurrentVersionAsync(TonniDb db, Guid company, CancellationToken ct) =>
        Revisions(db, company).AsNoTracking().Select(row => row.Logo == null ? null : (int?)row.Version).FirstOrDefaultAsync(ct);

    internal static async Task<ReportBrand?> CurrentAsync(TonniDb db, Guid company, string name, CancellationToken ct)
    {
        var bytes = await Revisions(db, company).AsNoTracking().Select(row => row.Logo).FirstOrDefaultAsync(ct);
        return Brand(name, bytes);
    }

    public static async Task<ReportBrand?> ForVersionAsync(TonniDb db, Guid company, int? version, string name, CancellationToken ct)
    {
        if (version is null) return null;
        var bytes = await Revisions(db, company).AsNoTracking().Where(row => row.Version == version)
            .Select(row => row.Logo).SingleOrDefaultAsync(ct);
        return Brand(name, bytes);
    }

    private static ReportBrand? Brand(string name, byte[]? bytes) =>
        bytes is not null && ReportImage.Normalize(bytes, 600) is { } logo
            ? new(name, new(22, 121, 173), "", logo, new(255, 140, 72))
            : null;
}
