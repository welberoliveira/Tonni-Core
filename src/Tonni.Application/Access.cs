using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record AllowedUnit(Guid CompanyId, string Company, Guid BranchId, string Branch, string Role, string[] Permissions,
    bool IsHeadquarters, bool Active = true, Guid? ThirdPartyId = null)
{
    public bool Administrator => ThirdPartyId is null && Role == Roles.Administrator;
    public bool Can(string permission) => ThirdPartyId is null && Permissions.Contains(permission, StringComparer.Ordinal);
}

public sealed class Access
{
    public Account? Account { get; internal set; }
    public IReadOnlyList<AllowedUnit> Units { get; internal set; } = [];
    public AllowedUnit? Current { get; internal set; }
    public bool Support { get; internal set; }
    internal IReadOnlySet<string>? DisabledRentalModules { get; set; }
    internal IReadOnlySet<string>? EnabledSolarModules { get; set; }
    internal string VerifiedEmail { get; set; } = "";
    public Account User => Account ?? throw new AccessDenied();
    public AllowedUnit Unit => Current ?? throw new AccessDenied();
    public Guid CompanyId => Unit.CompanyId;
    public Guid BranchId => Unit.BranchId;
    public bool CanManageCompany => Current is { Administrator: true } current
        && Units.Any(unit => unit.CompanyId == current.CompanyId && unit.Active && unit.Administrator && unit.IsHeadquarters);
    public bool RentalModuleEnabled(string key) => DisabledRentalModules?.Contains(key) != true;
    public bool SolarModuleEnabled(string key) => EnabledSolarModules?.Contains(key) != false;
    public bool CanReadSettings(string segment, bool companyOnly = false)
    {
        if (segment != "climatizacao") return companyOnly ? CanManageCompany : Unit.Administrator;
        if (!ClimatePermissions.CanReadSettings(Unit)) return false;
        var headquarters = Units.FirstOrDefault(unit => unit.CompanyId == CompanyId && unit.IsHeadquarters && unit.Active);
        return companyOnly ? headquarters is not null && ClimatePermissions.CanReadSettings(headquarters)
            : headquarters?.Can(ClimatePermissions.SettingsDenied) != true;
    }

    public bool CanManageSettings(string segment, bool companyOnly = false)
    {
        if (segment != "climatizacao") return companyOnly ? CanManageCompany : Unit.Administrator;
        if (!ClimatePermissions.CanManageSettings(Unit)) return false;
        var headquarters = Units.FirstOrDefault(unit => unit.CompanyId == CompanyId && unit.IsHeadquarters && unit.Active);
        if (headquarters?.Administrator == true) return ClimatePermissions.CanManageSettings(headquarters);
        return !companyOnly && headquarters?.Can(ClimatePermissions.SettingsDenied) != true;
    }

    public void RequireSettings(string segment, bool manage = false, bool companyOnly = false)
    {
        if (!(manage ? CanManageSettings(segment, companyOnly) : CanReadSettings(segment, companyOnly))) throw new AccessDenied();
    }

    public bool CanAccessClients(string segment, bool manage = false) =>
        CanAccessClients(Unit, segment, manage);

    public static bool CanAccessClients(AllowedUnit unit, string segment, bool manage = false) =>
        segment == "climatizacao"
            ? (manage ? ClimatePermissions.CanManageClients(unit) : ClimatePermissions.CanReadClients(unit))
            : unit.Can(Permission.Clients);

    public void RequireClients(string segment, bool manage = false)
    {
        if (!CanAccessClients(segment, manage)) throw new AccessDenied();
    }

    public void Require(string permission)
    {
        if (!Unit.Can(permission)) throw new AccessDenied();
    }
    public void RequireAdmin()
    {
        if (!Unit.Administrator) throw new AccessDenied();
    }
}

public sealed class AccessDenied : Exception;
public sealed class MissingRecord : Exception;
public sealed class InvalidData(string message) : Exception(message);
public sealed class ConcurrentEdit(string message = "O registro foi atualizado. Consulte a versão atual e reenvie a operação.") : Exception(message);

public sealed class AccessService(TonniDb db, Access access)
{
    public async Task ResolveAsync(string issuer, string subject, string name, string email, bool support,
        Guid? company, Guid? branch, CancellationToken ct)
    {
        DbScope.Identity(db, issuer, subject);
        var user = await db.Accounts.SingleOrDefaultAsync(account => account.Issuer == issuer && account.Subject == subject, ct);
        if (user is null)
        {
            user = new Account { Issuer = issuer, Subject = subject, Name = name, Email = email };
            db.Accounts.Add(user);
            await db.SaveChangesAsync(ct);
        }
        await SetScopeAsync(user, email, support, true, company, branch, ct);
    }

    public async Task ResolveLocalAsync(Guid accountId, bool allowsClinicalSession, Guid? company, Guid? branch, CancellationToken ct)
    {
        DbScope.Actor(db, accountId, false, "");
        var credential = await db.Credentials.AsNoTracking().SingleOrDefaultAsync(row => row.AccountId == accountId && row.PasswordHash != null, ct)
            ?? throw new AccessDenied();
        var account = await db.Accounts.AsNoTracking().SingleOrDefaultAsync(row => row.Id == accountId, ct) ?? throw new AccessDenied();
        var preferred = company is null && branch is null ? await db.AccountPreferences.AsNoTracking().Where(row => row.AccountId == accountId)
            .Select(row => row.PreferredBranchId).SingleOrDefaultAsync(ct) : null;
        await SetScopeAsync(account, credential.EmailVerified ? credential.Email ?? "" : "", credential.Support, allowsClinicalSession, company, branch, ct, preferred);
    }

    internal async Task ResolveSenderAsync(Guid actor, Guid company, Guid branch, CancellationToken ct)
    {
        if (!SenderDomain.Supports(db.ProductSlug)) throw new AccessDenied();
        DbScope.Actor(db, actor, false, "");
        var account = await db.Accounts.AsNoTracking().SingleOrDefaultAsync(row => row.Id == actor && row.Active, ct)
            ?? throw new AccessDenied();
        // O processamento da fila só consulta os vínculos administrativos do autor na filial e na matriz.
        // A seleção da sessão interativa também consulta chamados de suporte, fora do escopo deste serviço.
        var units = await (from member in db.Memberships.AsNoTracking()
                           join business in db.Companies.IgnoreQueryFilters().AsNoTracking() on member.CompanyId equals business.Id
                           join location in db.Branches.IgnoreQueryFilters().AsNoTracking() on member.BranchId equals location.Id
                           where member.AccountId == actor && member.CompanyId == company && location.CompanyId == company
                               && member.Active && location.Active && member.Role == Roles.Administrator
                               && (location.Id == branch || location.Headquarters)
                           select new AllowedUnit(business.Id, business.Name, location.Id, location.Name, member.Role,
                               member.Permissions, location.Headquarters, location.Active)).ToArrayAsync(ct);
        var current = units.SingleOrDefault(u => u.BranchId == branch);
        if (current == null || !units.Any(u => u.IsHeadquarters)) throw new AccessDenied();
        access.Account = account;
        access.Current = current;
        access.Units = units;
        DbScope.Context(db, company, [branch], null);
    }

    internal async Task ResolveBranchAutomationAsync(Guid owner, Guid company, Guid branch, CancellationToken ct,
        bool requireFinance = false, bool requireOperations = true)
    {
        DbScope.Actor(db, owner, false, "");
        var account = await db.Accounts.AsNoTracking().SingleOrDefaultAsync(row => row.Id == owner && row.Active, ct) ?? throw new AccessDenied();
        var unit = await (from member in db.Memberships.AsNoTracking()
                          join business in db.Companies.IgnoreQueryFilters().AsNoTracking() on member.CompanyId equals business.Id
                          join location in db.Branches.IgnoreQueryFilters().AsNoTracking() on member.BranchId equals location.Id
                          where member.AccountId == owner && member.CompanyId == company && member.BranchId == branch
                              && location.CompanyId == company && member.Active && member.Role == Roles.Administrator && location.Active
                          select new AllowedUnit(business.Id, business.Name, location.Id, location.Name, member.Role, member.Permissions,
                              location.Headquarters, location.Active)).SingleOrDefaultAsync(ct);
        if (unit is null || requireOperations && !unit.Can(Permission.Operations) || requireFinance && !unit.Can(Permission.Finance))
            throw new AccessDenied();
        access.Account = account;
        access.Current = unit;
        access.Units = [unit];
        DbScope.Context(db, company, [branch], null);
    }

    private async Task SetScopeAsync(Account user, string email, bool support, bool clinical, Guid? company, Guid? branch, CancellationToken ct, Guid? preferred = null)
    {
        if (!user.Active) throw new AccessDenied();
        access.Account = user;
        access.Support = support;
        access.Current = null;
        access.VerifiedEmail = email.Trim().ToLowerInvariant();
        DbScope.Actor(db, user.Id, support, access.VerifiedEmail);
        var companies = db.Companies.AsNoTracking();
        if (db.ProductSlug == "energia-solar")
        {
            DbScope.Context(db, Guid.Empty, [], null);
            companies = companies.Where(row => row.SolarClosedAt == null);
        }
        if (db.ProductSlug == "locacao") companies = companies.Where(row => row.RentalClosedAt == null);
        var units = from membership in db.Memberships.AsNoTracking()
            join item in companies on membership.CompanyId equals item.Id
            join unit in db.Branches.AsNoTracking() on membership.BranchId equals unit.Id
            where membership.AccountId == user.Id && membership.Active
            orderby item.Name, unit.Headquarters descending, unit.Name
            select new { membership, item, unit };
        access.Units = db.ProductSlug == "sst"
            ? await units.Where(row => row.membership.ThirdPartyId == null ||
                (from party in db.SstThirdParties.IgnoreQueryFilters()
                 join employer in db.ClientUnits.IgnoreQueryFilters() on party.ClientUnitId equals employer.Id
                 where party.CompanyId == row.item.Id && party.BranchId == row.unit.Id && party.Id == row.membership.ThirdPartyId
                     && party.Active && employer.CompanyId == party.CompanyId && employer.BranchId == party.BranchId && employer.Active
                 select party.Id).Any())
              .Select(row => new AllowedUnit(row.item.Id, row.item.Name, row.unit.Id, row.unit.Name, row.membership.Role,
                  row.membership.Permissions, row.unit.Headquarters, row.unit.Active, row.membership.ThirdPartyId)).ToListAsync(ct)
            : await units.Select(row => new AllowedUnit(row.item.Id, row.item.Name, row.unit.Id, row.unit.Name, row.membership.Role,
                row.membership.Permissions, row.unit.Headquarters, row.unit.Active, null)).ToListAsync(ct);
        if (access.Units.Any(unit => unit.ThirdPartyId.HasValue))
            access.Units = access.Units.Select(unit => unit.ThirdPartyId.HasValue ? unit with { Role = Roles.Technician, Permissions = [] } : unit).ToArray();

        var restricted = clinical && db.ProductSlug == "sst" && access.Units.Any(unit => unit.Can(Permission.Clinical))
            ? await SstClinicalAccess.RestrictedBranchesAsync(db, user.Id, ct) : [];
        if (!clinical || restricted.Length > 0)
            access.Units = access.Units.Select(item => !clinical || restricted.Contains(item.BranchId)
                ? item with { Permissions = item.Permissions.Where(p => p != Permission.Clinical).ToArray() } : item).ToArray();
        var selected = company.HasValue || branch.HasValue
            ? access.Units.FirstOrDefault(item => item.Active && item.CompanyId == company && item.BranchId == branch)
            : access.Units.FirstOrDefault(item => item.Active && item.BranchId == preferred) ?? access.Units.FirstOrDefault(item => item.Active);
        if (selected is null) return;
        access.Current = selected;
        DbScope.Context(db, selected.CompanyId,
            access.Units.Where(item => item.CompanyId == selected.CompanyId).Select(item => item.BranchId),
            selected.Can(Permission.Clinical) ? selected.BranchId : null);
    }

    public void Log(Guid record, string action, string result = "permitido", Guid? company = null, Guid? branch = null, string? detail = null)
    {
        db.Audit.Add(new Audit { CompanyId = company ?? access.CompanyId, BranchId = branch ?? access.BranchId,
            ActorId = access.User.Id, EntityId = record, Action = action, Result = result, Detail = detail, Created = DateTimeOffset.UtcNow });
    }

    public async Task AcceptAsync(string token, CancellationToken ct)
    {
        if (token.Length is <40 or >150 || access.VerifiedEmail == "") throw new MissingRecord();
        var hash = Hash(token);
        DbScope.Invitation(db, hash);
        var invite = await db.Invitations.SingleOrDefaultAsync(item => item.TokenHash == hash && item.Email == access.VerifiedEmail, ct);
        if (invite is null || invite.Accepted.HasValue || invite.Revoked.HasValue || invite.Expires < DateTimeOffset.UtcNow)
            throw new MissingRecord();
        var branches = await DbScope.InvitationBranchIdsAsync(db, invite, ct);
        foreach (var branch in branches.Order())
            if (!await DbScope.LockActiveBranchAsync(db, invite.CompanyId, branch, ct)) throw new MissingRecord();
        await SstThirdPartyAccess.ValidateInvitationAsync(db, invite, branches, ct);
        if (await db.Memberships.AnyAsync(item => item.AccountId == access.User.Id && branches.Contains(item.BranchId) && item.CompanyId == invite.CompanyId, ct))
            throw new InvalidData("Já existe um vínculo em uma das unidades. Solicite a revisão ao administrador.");
        var permissions = db.ProductSlug == "sst" ? invite.Permissions.Where(permission => permission != Permission.Clinical).ToArray() : invite.Permissions;
        await TeamAdministration.AddAcceptedMembershipsAsync(db, invite, access.User.Id, permissions, branches, ct);
        await ClimateTechnicians.AttachAcceptedAsync(db, invite, access.User.Id, branches, ct);
        await WorkshopEmployees.AttachAcceptedAsync(db, this, invite, access.User.Id, branches, ct);
        invite.Accepted = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);
    }

    public static string Hash(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
}
