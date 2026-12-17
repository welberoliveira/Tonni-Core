using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed partial class TeamAdministration
{
    public bool MayManageUsers(Guid? branch = null) => TeamAllows(ClimatePermissions.TeamManage, branch);
    public bool MayManageRoles(Guid? branch = null) => TeamAllows(ClimatePermissions.TeamRoles, branch);

    public bool MayManageMember(TeamMember member) => member.Account != access.User.Id && MayManageUsers(member.Branch)
        && (!IsClimate || member.Role == Roles.Technician || MayManageRoles(member.Branch));

    public bool MayRevokeInvite(TeamInvite invite) => invite.Branches.All(branch =>
        MayManageUsers(branch) && (!IsClimate || invite.Role == Roles.Technician || MayManageRoles(branch)));

    private bool TeamAllows(string action, Guid? branch)
    {
        if (!IsClimate)
            return access.Unit.Administrator && (!HasAccessModels || branch is null || ScopedUnits().Any(unit => unit.BranchId == branch && unit.Administrator));
        return ClimatePermissions.CanTeam(access.Unit, action) && ScopedUnits().Any(unit =>
            unit.BranchId == (branch ?? access.BranchId) && ClimatePermissions.CanTeam(unit, action));
    }

    private IEnumerable<AllowedUnit> ScopedUnits() => access.Units.Where(unit => unit.CompanyId == access.CompanyId
        && unit.Active && (unit.BranchId == access.BranchId || access.CanManageCompany));

    private TeamUnit ViewUnit(AllowedUnit unit) => new(unit.BranchId, unit.Branch, unit.IsHeadquarters,
        product.Slug == "sst" && unit.Can(Permission.Clinical) || product.Slug == "oticas" && unit.Administrator);

    public async Task<(string Name, string Email)> ClimateInvitationContactAsync(Guid id, CancellationToken ct)
    {
        if (!IsClimate || !MayManageUsers()) throw new AccessDenied();
        var row = await db.ClimateTechnicians.AsNoTracking().SingleOrDefaultAsync(item => item.CompanyId == access.CompanyId
            && item.BranchId == access.BranchId && item.Id == id, ct) ?? throw new MissingRecord();
        if (!row.Active || row.AccountId.HasValue || row.Email is null)
            throw new InvalidData("Adicione um e-mail a uma ficha ativa sem conta vinculada.");
        return (row.Name, row.Email);
    }

    internal async Task<AllowedUnit> LockClimateTechnicianChangeAsync(CancellationToken ct)
    {
        await LockTeamChangeAsync([access.BranchId], ClimatePermissions.TeamManage, ct);
        var sql = $"SELECT * FROM `{db.Table("vinculo")}` WHERE company_id = {{0}} AND branch_id = {{1}} AND account_id = {{2}} FOR UPDATE";
        var current = (await db.Memberships.FromSqlRaw(sql, access.CompanyId.ToString(), access.BranchId.ToString(), access.User.Id.ToString())
            .IgnoreQueryFilters().AsNoTracking().ToListAsync(ct)).Single();
        return access.Unit with { Permissions = current.Permissions };
    }

    private async Task<bool> LockTeamChangeAsync(IEnumerable<Guid> branches, string action, CancellationToken ct)
    {
        if (!IsClimate)
        {
            var targets = branches.ToArray();
            if (UsesPermissionGroups)
            {
                targets = targets.Append(access.BranchId).Distinct().ToArray();
                if (targets.Length > 1)
                {
                    var matrix = ScopedUnits().SingleOrDefault(unit => unit.IsHeadquarters && unit.Administrator) ?? throw new AccessDenied();
                    targets = targets.Append(matrix.BranchId).ToArray();
                }
            }
            await LockAsync(targets, ct);
            return true;
        }

        var scope = branches.Append(access.BranchId).Distinct().ToArray();
        if (scope.Any(branch => !TeamAllows(action, branch))) throw new AccessDenied();
        var headquarters = scope.Length > 1 ? access.Units.SingleOrDefault(unit => unit.CompanyId == access.CompanyId
            && unit.IsHeadquarters && unit.Active && unit.Administrator) : null;
        if (scope.Length > 1 && headquarters is null) throw new AccessDenied();
        var lockIds = headquarters is null ? scope : scope.Append(headquarters.BranchId).Distinct().ToArray();
        var company = access.CompanyId;
        var account = access.User.Id;
        var canSetRoles = true;
        var sql = $"SELECT * FROM `{db.Table("vinculo")}` WHERE company_id = {{0}} AND branch_id = {{1}} AND account_id = {{2}} FOR UPDATE";
        foreach (var branch in lockIds.Order())
        {
            if (!await DbScope.LockActiveBranchAsync(db, company, branch, ct)) throw new MissingRecord();
            var row = (await db.Memberships.FromSqlRaw(sql, company.ToString(), branch.ToString(), account.ToString())
                .IgnoreQueryFilters().AsNoTracking().ToListAsync(ct)).SingleOrDefault();
            var known = access.Units.Single(unit => unit.CompanyId == company && unit.BranchId == branch);
            if (row is not { Active: true, Role: Roles.Administrator, ThirdPartyId: null }) throw new AccessDenied();
            if (!scope.Contains(branch)) continue;
            var current = known with { Permissions = row.Permissions };
            if (!ClimatePermissions.CanTeam(current, action)) throw new AccessDenied();
            canSetRoles &= ClimatePermissions.CanTeam(current, ClimatePermissions.TeamRoles);
        }
        return canSetRoles;
    }

    private async Task<string[]> DelegatedInvitePermissionsAsync(Guid[] branches, TeamAccessModel? model, CancellationToken ct)
    {
        var expected = model?.Permissions;
        foreach (var branch in branches.Where(branch => branch != model?.BranchId))
        {
            var profile = await ProfileAsync(branch, Roles.Technician, ct);
            expected ??= profile.Permissions;
            if (!expected.ToHashSet(StringComparer.Ordinal).SetEquals(profile.Permissions))
                throw new InvalidData("As unidades selecionadas exigem padrões diferentes. Envie um convite para cada padrão.");
        }
        return expected ?? [];
    }
}

