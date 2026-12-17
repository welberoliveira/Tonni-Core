using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

internal static class SstClinicalAccess
{
    internal static Task<Guid[]> RestrictedBranchesAsync(TonniDb db, Guid account, CancellationToken ct)
    {
        var today = SstTrainings.Today;
        return (from grant in db.SstClinicalGrants.AsNoTracking()
                join professional in db.SstProfessionals.IgnoreQueryFilters().AsNoTracking()
                    on new { grant.CompanyId, grant.BranchId, Id = grant.ProfessionalId }
                    equals new { professional.CompanyId, professional.BranchId, professional.Id }
                where grant.AccountId == account && (grant.RevokedAt != null || grant.ExpiresOn < today || !professional.Active
                    || professional.Category != SstClinicalGrant.ClinicalCategory || professional.ClientUnitId != null
                    || professional.Credential != grant.Credential || professional.ExpiresOn < today)
                select grant.BranchId).ToArrayAsync(ct);
    }
}
