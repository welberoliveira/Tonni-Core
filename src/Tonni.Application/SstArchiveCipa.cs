using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record SstArchiveCipaChoice(Guid Id, Guid Employer, Guid Site, ushort Number, string Title, string EmployerName, string SiteName)
{
    public string Label => $"{RecordCode.Format(Number, "CI")} · {Title}";
}

public sealed partial class SstArchive
{
    private IQueryable<SstCipaCycle> VisibleCipaCycles => Local(db.SstCipaCycles)
        .Where(row => access.Unit.Administrator || row.OwnerId == Actor);

    public async Task<IReadOnlyList<SstArchiveCipaChoice>> CipaChoicesAsync(bool activeOnly, CancellationToken ct, Guid? id = null)
    {
        Require();
        return await (from cycle in VisibleCipaCycles.AsNoTracking()
                      join site in Local(db.SstEstablishments).AsNoTracking() on cycle.EstablishmentId equals site.Id
                      join employer in Local(db.ClientUnits).AsNoTracking() on site.ClientUnitId equals employer.Id
                      join client in db.Clients.AsNoTracking().Where(row => row.CompanyId == Company) on employer.ClientId equals client.Id
                      where (id == null || cycle.Id == id)
                          && (!activeOnly || site.Active && employer.Active && cycle.Active && cycle.Status != SstCipa.Canceled)
                      orderby cycle.Number descending
                      select new SstArchiveCipaChoice(cycle.Id, employer.Id, site.Id, cycle.Number, cycle.Title, client.Name, site.Name)).ToArrayAsync(ct);
    }
}
