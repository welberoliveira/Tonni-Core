using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record SstEmployerSiteOption(Guid Id, Guid EmployerId, string Employer, string? EmployerGroup, string Name);

internal static class SstEmployerScope
{
    internal static IQueryable<SstEstablishment> Sites(TonniDb db, Access access, Guid? employer, string? employerGroup, Guid? site = null)
    {
        var locations = SstEsocialProfiles.Scope(db.SstEstablishments.AsNoTracking(), access.CompanyId, access.BranchId);
        var affiliations = SstEsocialProfiles.Scope(db.ClientUnits.AsNoTracking(), access.CompanyId, access.BranchId);
        var groupName = CompanyService.Text(employerGroup, "Grupo do empregador", 100, false);
        if (site.HasValue) locations = locations.Where(location => location.Id == site);
        if (!employer.HasValue && groupName.Length == 0) return locations;
        return from location in locations
               join unit in affiliations on location.ClientUnitId equals unit.Id
               where (!employer.HasValue || unit.Id == employer) && (groupName == "" || unit.EmployerGroup == groupName)
               select location;
    }
}
