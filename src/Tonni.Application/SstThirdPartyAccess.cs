using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public static class SstThirdPartyAccess
{
    public const string Path = "/area-terceirizada";

    internal static IQueryable<SstThirdParty> ActiveParties(TonniDb db, Guid company, Guid branch) =>
        from party in db.SstThirdParties.IgnoreQueryFilters().AsNoTracking()
        join employer in db.ClientUnits.IgnoreQueryFilters().AsNoTracking() on party.ClientUnitId equals employer.Id
        where party.CompanyId == company && party.BranchId == branch && party.Active
            && employer.CompanyId == company && employer.BranchId == branch && employer.Active
        select party;

    public static async Task ValidateInvitationAsync(TonniDb db, Invitation invite, IReadOnlyCollection<Guid> branches, CancellationToken ct)
    {
        if (invite.ThirdPartyId is not Guid party) return;
        if (db.ProductSlug != "sst" || branches.Count != 1 || !branches.Contains(invite.BranchId)
            || !await ActiveParties(db, invite.CompanyId, invite.BranchId).AnyAsync(row => row.Id == party, ct))
            throw new MissingRecord();
    }

    internal static async Task<SstThirdParty> RequireAsync(TonniDb db, Access access, bool writing, CancellationToken ct)
    {
        if (db.ProductSlug != "sst" || access.Current?.ThirdPartyId is not Guid id) throw new AccessDenied();
        if (writing && !await DbScope.LockActiveBranchAsync(db, access.CompanyId, access.BranchId, ct)) throw new AccessDenied();
        var party = await ActiveParties(db, access.CompanyId, access.BranchId).SingleOrDefaultAsync(row => row.Id == id
            && db.Memberships.Any(member => member.AccountId == access.User.Id && member.CompanyId == row.CompanyId
                && member.BranchId == row.BranchId && member.ThirdPartyId == row.Id && member.Active), ct);
        return party ?? throw new AccessDenied();
    }

    internal static IQueryable<SstWorker> OwnWorkers(TonniDb db, Access access, SstThirdParty party) =>
        db.SstWorkers.AsNoTracking().Where(worker => worker.CompanyId == party.CompanyId && worker.BranchId == party.BranchId
            && worker.ThirdPartyId == party.Id && worker.ThirdPartyAuthorId == access.User.Id
            && db.SstEstablishments.Any(site => site.CompanyId == party.CompanyId && site.BranchId == party.BranchId
                && site.Id == worker.EstablishmentId && site.ClientUnitId == party.ClientUnitId));
}
