using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record TeamUnit(Guid Id, string Name, bool Headquarters, bool CanGrantClinical);
public sealed record TeamMember
{
    public Guid Id { get; init; }
    public Guid Account { get; init; }
    public Guid Branch { get; init; }
    public string Name { get; init; } = "";
    public string Email { get; init; } = "";
    public string Unit { get; init; } = "";
    public string Role { get; init; } = "";
    public string[] Permissions { get; init; } = [];
    public bool Active { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public DateTimeOffset? LastLogin { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public TeamAppliedAccessModel? AppliedModel { get; init; }
    public int Version { get; init; }
    public Guid? ThirdPartyId { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? Login { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public Guid? EmployeeId { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? EmployeeName { get; init; }
}
public sealed record WaterUserDirectory(IReadOnlyList<TeamMember> Rows, int Total, int Page, int Size)
{
    public bool More => Page * Size < Total;
}

public sealed record TeamInviteInput(string? Email, string? Role, string[]? Permissions, Guid[]? Branches = null,
    string? Name = null, string? Message = null, Guid? Operation = null, Guid? ThirdPartyId = null, TeamModelReference? Model = null,
    Guid? ClimateTechnicianId = null, Guid? WorkshopEmployeeId = null);
public sealed record TeamInvite(Guid Id, string Email, string? Name, string Role, Guid[] Branches, string? Message,
    DateTimeOffset Expires, DateTimeOffset? Accepted, DateTimeOffset? Revoked, Guid? ThirdPartyId = null,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] TeamAppliedInviteModel? Model = null);
public sealed record TeamChange(string? Role, string[]? Permissions, bool Active, int Version, string? Note, Guid? ThirdPartyId = null,
    TeamModelReference? Model = null);
public sealed record TeamProfile(string Role, Guid Branch, string[] Permissions, int Version)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public int? ActiveMembers { get; init; }
}
public sealed record TeamProfileChange(string[]? Permissions, int Version, string? Note);

public sealed partial class TeamAdministration(TonniDb db, Access access, AccessService audit, Product product, IDataProtectionProvider protection)
{
    public Guid CurrentBranch => access.BranchId;
    public Guid CurrentUser => access.User.Id;
    public bool CanRevokeBatch => product.Slug == "sst";
    public bool HasUserDirectory => product.Slug == "sst";
    public bool HasWaterUsers => product.Slug == "agua-e-gas";
    public bool HasSolarTeam => product.Slug == "energia-solar";
    public bool HasWorkshopEmployees => WorkshopEmployee.Supports(product.Slug);
    public static IReadOnlyList<string> RolesAvailable { get; } = [Roles.Administrator, Roles.Technician];

    public TeamUnit[] Units()
    {
        if (!IsClimate)
        {
            access.RequireAdmin();
            return ScopedUnits().Where(unit => unit.Administrator).Select(ViewUnit).ToArray();
        }
        if (!ClimatePermissions.CanTeam(access.Unit, ClimatePermissions.TeamRead)) throw new AccessDenied();
        return ScopedUnits().Where(unit => ClimatePermissions.CanTeam(unit, ClimatePermissions.TeamRead)).Select(ViewUnit).ToArray();
    }

    public string[] PermissionsFor(Guid? branch, bool individual = false)
    {
        FilterUnits(branch);
        return individual && product.Slug == "oticas" ? Permission.Grantable : PermissionOptions;
    }

    private string[] PermissionOptions => IsClimate ? [.. Permission.Standard, .. ClimatePermissions.Options]
        : product.Slug == "logistica" ? [.. Permission.Standard, Permission.DispatchCheck] : Permission.Standard;

    public async Task<string[]> MemberPermissionsForAsync(TeamMember member, CancellationToken ct) =>
        product.Slug == "oticas" ? Permission.Grantable : member.Permissions.Contains(Permission.Clinical) && product.Slug == "sst"
        && !await db.SstClinicalGrants.AnyAsync(grant => grant.CompanyId == access.CompanyId && grant.BranchId == member.Branch
            && grant.AccountId == member.Account, ct) ? Permission.Grantable : PermissionOptions;

    public Task<IReadOnlyList<TeamMember>> MembersAsync(Guid? branch, string? q, string? role, bool? active, int offset, int count, CancellationToken ct, string? login = null)
    {
        var units = FilterUnits(branch);
        var query = FilterMembers(units, q, role, active, login);
        return ReadMembersAsync(query, units, branch, Math.Max(0, offset), Math.Clamp(count, 1, 100), ct);
    }

    public async Task<WaterUserDirectory> WaterUsersAsync(Guid? branch, string? q, string? role, bool? active, int? page, int? size,
        CancellationToken ct, string? login = null)
    {
        if (!HasWaterUsers) throw new MissingRecord();
        var units = FilterUnits(branch);
        var query = FilterMembers(units, q, role, active, login);
        var total = await query.CountAsync(ct);
        var limit = Math.Clamp(size ?? 25, 1, 100);
        var last = total == 0 ? 1 : (total - 1) / limit + 1;
        var current = Math.Clamp(page ?? 1, 1, Math.Min(last, 10000));
        var rows = await ReadMembersAsync(query, units, branch, (current - 1) * limit, limit, ct);
        return new(rows, total, current, limit);
    }

    private async Task<IReadOnlyList<TeamMember>> ReadMembersAsync(IQueryable<TeamMember> query, TeamUnit[] units, Guid? branch,
        int offset, int count, CancellationToken ct)
    {
        var rows = await OrderedMembers(query).Skip(offset).Take(count).ToListAsync(ct);
        var result = await WithWorkshopEmployeesAsync(rows.Select(row => HideClinical(row, units)).ToArray(), ct);
        if (IsClimate) result = await AttachClimateDetailsAsync(result, units, ct);
        if (HasWorkshopEmployees)
        {
            var scope = branch ?? CurrentBranch;
            audit.Log(scope, HasWaterUsers ? "agua.equipe.usuarios_listar" : "oficina.equipe.usuarios_listar", branch: scope);
            await SaveAsync(ct);
        }
        return result;
    }

    private static IOrderedQueryable<TeamMember> OrderedMembers(IQueryable<TeamMember> rows) =>
        rows.OrderBy(row => row.Name).ThenBy(row => row.Unit).ThenBy(row => row.Id);

    private IQueryable<TeamMember> FilterMembers(IReadOnlyList<TeamUnit> units, string? q, string? role, bool? active = null, string? login = null)
    {
        var query = MemberRows(units);
        if (!string.IsNullOrWhiteSpace(q))
        {
            var term = CompanyService.Text(q, "Busca", 120);
            var loginTerm = term.ToLowerInvariant();
            query = HasWorkshopEmployees
                ? query.Where(row => row.Name.Contains(term) || row.Email.Contains(term) || row.Login != null && row.Login.Contains(loginTerm))
                : query.Where(row => row.Name.Contains(term) || row.Email.Contains(term));
        }
        if (!string.IsNullOrEmpty(role)) { RequireRole(role); query = query.Where(row => row.Role == role); }
        if (HasWorkshopEmployees && !string.IsNullOrWhiteSpace(login))
        {
            var term = CompanyService.Text(login, "Login", 254).ToLowerInvariant();
            query = query.Where(row => row.Login != null && row.Login.Contains(term));
        }
        if (active is bool selected) query = query.Where(row => row.Active == selected);
        return query;
    }

    public async Task<TeamMember> MemberAsync(Guid id, CancellationToken ct)
    {
        var units = Units();
        var row = await MemberRows(units).SingleOrDefaultAsync(item => item.Id == id, ct) ?? throw new MissingRecord();
        if (product.Slug == "sst")
            row = row with { ThirdPartyId = await db.Memberships.Where(member => member.Id == id && member.BranchId == row.Branch
                && member.CompanyId == access.CompanyId).Select(member => member.ThirdPartyId).SingleAsync(ct) };
        var scoped = HideClinical(row, units);
        if (IsClimate) return (await AttachClimateDetailsAsync([scoped], units, ct)).Single();
        return (await WithWorkshopEmployeesAsync([scoped], ct)).Single();
    }

    public async Task<IReadOnlyList<TeamMember>> AssigneesAsync(CancellationToken ct)
    {
        access.RequireAdmin();
        var units = new[] { ViewUnit(access.Unit) };
        var members = await MemberRows(units).Where(member => member.Active).OrderBy(member => member.Name).ToListAsync(ct);
        return await WithWorkshopEmployeesAsync(members.Where(member => member.Permissions.Contains(Permission.Operations))
            .Select(member => HideClinical(member, units)).ToArray(), ct);
    }

    public async Task<IReadOnlyList<TeamInvite>> InvitesAsync(Guid? branch, string? q, string? status, int offset, int count, CancellationToken ct)
    {
        var units = Units();
        if (branch.HasValue) FilterUnits(branch);
        var allowed = units.Select(unit => unit.Id).ToArray();
        var now = DateTimeOffset.UtcNow;
        var query = db.Invitations.AsNoTracking().Where(invite => invite.CompanyId == access.CompanyId && allowed.Contains(invite.BranchId)
            && !db.InvitationUnits.IgnoreQueryFilters().Any(unit => unit.CompanyId == access.CompanyId && unit.InvitationId == invite.Id
                && !allowed.Contains(unit.BranchId)));
        if (branch is Guid selected) query = query.Where(row => row.BranchId == selected || db.InvitationUnits.Any(unit => unit.InvitationId == row.Id && unit.BranchId == selected));
        if (!string.IsNullOrWhiteSpace(q))
        {
            var term = CompanyService.Text(q, "Busca", 120);
            query = query.Where(row => row.Email.Contains(term) || (row.InvitedName != null && row.InvitedName.Contains(term)));
        }
        query = status switch
        {
            null or "" => query,
            "Pendente" => query.Where(row => row.Accepted == null && row.Revoked == null && row.Expires > now),
            "Aceito" => query.Where(row => row.Accepted != null),
            "Revogado" => query.Where(row => row.Revoked != null),
            "Expirado" => query.Where(row => row.Accepted == null && row.Revoked == null && row.Expires <= now),
            _ => throw new InvalidData("Selecione uma situação de convite.")
        };
        var invites = await query.OrderByDescending(row => row.Expires).ThenBy(row => row.Id)
            .Skip(Math.Max(0, offset)).Take(Math.Clamp(count, 1, 100)).ToListAsync(ct);
        var ids = invites.Select(row => row.Id).ToArray();
        var scopes = (await db.InvitationUnits.AsNoTracking().Where(unit => unit.CompanyId == access.CompanyId && ids.Contains(unit.InvitationId)).ToListAsync(ct))
            .ToLookup(unit => unit.InvitationId, unit => unit.BranchId);
        var models = HasAccessModels && ids.Length != 0
            ? await db.TeamInvitationModels.AsNoTracking().Where(row => row.CompanyId == access.CompanyId
                && allowed.Contains(row.BranchId) && ids.Contains(row.InvitationId))
                .ToDictionaryAsync(row => row.InvitationId, row => new TeamAppliedInviteModel(row.ModelId, row.Name, row.ModelVersion), ct)
            : new Dictionary<Guid, TeamAppliedInviteModel>();
        return invites.Select(row => new TeamInvite(row.Id, row.Email, row.InvitedName, row.Role,
            scopes[row.Id].Prepend(row.BranchId).Distinct().ToArray(), row.Message, row.Expires, row.Accepted, row.Revoked, row.ThirdPartyId,
            models.GetValueOrDefault(row.Id))).ToArray();
    }

    public Task<Guid> InviteAsync(TeamInviteInput input, string inviteUrl, CancellationToken ct) =>
        InviteAsync(input, inviteUrl, null, ct);

    private async Task<Guid> InviteAsync(TeamInviteInput input, string inviteUrl, SolarTeamPrepared? solar, CancellationToken ct)
    {
        var units = Units();
        var chosen = input.Branches?.Distinct().ToArray() ?? [access.BranchId];
        if (chosen.Length == 0) throw new InvalidData("Selecione ao menos uma unidade.");
        var targets = units.Where(unit => chosen.Contains(unit.Id)).ToArray();
        if (targets.Length != chosen.Length) throw new AccessDenied();
        var thirdParty = input.ThirdPartyId == Guid.Empty ? null : input.ThirdPartyId;
        if (thirdParty.HasValue && (product.Slug != "sst" || chosen.Length != 1))
            throw new InvalidData("O convite de terceiro exige uma única filial de SST.");
        if (input.Model is not null && (!HasAccessModels || thirdParty.HasValue))
            throw new InvalidData("Selecione um modelo de acesso compatível com o convite.");
        var role = input.Model is not null ? "" : thirdParty.HasValue ? Roles.Technician : RequireRole(input.Role);
        var permissions = input.Model is not null || thirdParty.HasValue ? [] : ValidatePermissions(input.Permissions, targets, role);
        RequireClinicalWorkflow(permissions);
        var email = CompanyService.Email(input.Email);
        var name = Optional(input.Name, "Nome", 150);
        var message = Optional(input.Message, "Mensagem", 1000);
        var id = input.Operation ?? Guid.NewGuid();
        if (id == Guid.Empty) throw new InvalidData("Identifique o envio do convite.");
        var canSetRoles = await LockTeamChangeAsync(chosen, ClimatePermissions.TeamManage, ct);
        if (!canSetRoles && input.Model is null)
        {
            if (role != Roles.Technician) throw new AccessDenied();
            var approved = await DelegatedInvitePermissionsAsync(chosen, null, ct);
            if (permissions.Length > 0 && !permissions.ToHashSet(StringComparer.Ordinal).SetEquals(approved)) throw new AccessDenied();
            permissions = approved;
        }
        if (thirdParty is Guid scopedParty) await RequireActivePartyAsync(chosen.Single(), scopedParty, ct);
        if (input.ClimateTechnicianId.HasValue && (!IsClimate || chosen.Length != 1 || chosen[0] != access.BranchId))
            throw new AccessDenied();
        if (input.WorkshopEmployeeId.HasValue && (!HasWorkshopEmployees || chosen.Length != 1 || chosen[0] != access.BranchId))
            throw new AccessDenied();
        var existing = await DbScope.TeamInviteForUpdateAsync(db, access.CompanyId, id, ct);
        if (existing is not null)
        {
            if (!canSetRoles && existing.Role != Roles.Technician) throw new AccessDenied();
            var scope = await DbScope.InvitationBranchIdsAsync(db, existing, ct, current: true);
            var previous = HasAccessModels
                ? await db.TeamInvitationModels.AsNoTracking().SingleOrDefaultAsync(row => row.CompanyId == access.CompanyId && row.InvitationId == id, ct)
                : null;
            var sameAccess = input.Model is { } reference
                ? previous is not null && previous.ModelId == reference.Id && previous.ModelVersion == reference.Version
                : previous is null && existing.Role == role && existing.Permissions.ToHashSet().SetEquals(permissions);
            if (existing.Email != email || existing.InvitedName != name || existing.Message != message || existing.ThirdPartyId != thirdParty
                || !scope.ToHashSet().SetEquals(chosen) || !sameAccess || !SameSolarInvite(existing, solar)) throw new ConcurrentEdit();
            if (IsClimate)
            {
                var bound = await db.ClimateTechnicians.AsNoTracking().Where(row => row.CompanyId == access.CompanyId && row.InvitationId == id)
                    .Select(row => (Guid?)row.Id).SingleOrDefaultAsync(ct);
                if (bound != input.ClimateTechnicianId) throw new ConcurrentEdit();
            }
            if (HasWorkshopEmployees)
            {
                var staff = await db.WorkshopEmployees.AsNoTracking().Where(row => row.CompanyId == access.CompanyId && row.InvitationId == id)
                    .Select(row => (Guid?)row.Id).SingleOrDefaultAsync(ct);
                if (staff != input.WorkshopEmployeeId) throw new ConcurrentEdit();
            }
            return id;
        }
        var employee = await WorkshopInviteTargetAsync(input.WorkshopEmployeeId, email, ct);
        var technician = await ClimateInviteTargetAsync(input.ClimateTechnicianId, email, ct);
        var model = input.Model is { } selected ? await ResolveAccessModelAsync(selected, chosen, ct) : null;
        if (model is not null)
        {
            role = RequireRole(model.Role);
            permissions = ValidatePermissions(model.Permissions, targets, role);
            if (!canSetRoles)
            {
                if (role != Roles.Technician) throw new AccessDenied();
                _ = await DelegatedInvitePermissionsAsync(chosen, model, ct);
            }
            RequireClinicalWorkflow(permissions);
        }
        if (technician is not null && role != Roles.Technician) throw new InvalidData("A ficha exige um convite com perfil de técnico.");
        if (technician?.InvitationId is Guid current && await db.Invitations.AsNoTracking().AnyAsync(row => row.CompanyId == access.CompanyId && row.Id == current
            && row.Accepted == null && row.Revoked == null && row.Expires > DateTimeOffset.UtcNow, ct))
            throw new InvalidData("Já existe um convite pendente para a ficha.");
        var memberships = from member in db.Memberships.AsNoTracking() join account in db.Accounts.AsNoTracking() on member.AccountId equals account.Id
                          where member.CompanyId == access.CompanyId && chosen.Contains(member.BranchId) && account.Email == email select member.Id;
        if (await memberships.AnyAsync(ct)) throw new InvalidData("Já existe um vínculo deste e-mail em uma das unidades selecionadas. Revise as permissões na equipe.");
        var now = DateTimeOffset.UtcNow;
        var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        var anchor = chosen.Contains(access.BranchId) ? access.BranchId : targets[0].Id;
        var invite = new Invitation { Id = id, CompanyId = access.CompanyId, BranchId = anchor, Email = email, InvitedName = name,
            Message = message, Role = role, Permissions = permissions, ThirdPartyId = thirdParty,
            TokenHash = AccessService.Hash(token), Expires = now.AddDays(2) };
        if (solar is not null) SetSolarInvite(invite, solar);
        db.Invitations.Add(invite);
        if (technician is not null)
        {
            technician.InvitationId = id;
            technician.Version++;
        }
        if (employee is not null)
        {
            employee.InvitationId = id;
            employee.Version++;
            audit.Log(employee.Id, WorkshopEmployee.AuditAction(product.Slug, "convidar"), branch: anchor);
        }
        if (model is not null)
            db.TeamInvitationModels.Add(new() { InvitationId = id, CompanyId = invite.CompanyId, BranchId = model.BranchId,
                ModelId = model.Id, Name = model.Name, ModelVersion = model.Version });
        db.InvitationUnits.AddRange(targets.Select(unit => new InvitationUnit { CompanyId = access.CompanyId, BranchId = unit.Id, InvitationId = id }));
        var greeting = name is null ? "Olá." : $"Olá, {name}.";
        var body = $"{greeting}\n\nAceite o convite para acessar {string.Join(", ", targets.Select(unit => unit.Name))}.\n\n{inviteUrl}?codigo={token}";
        if (message is not null) body += "\n\nMensagem da empresa:\n" + message;
        IdentityOutbox.Add(db, protection, new IdentityMessage(email, "Convite para " + product.Name, body), invite.Expires, now, access.CompanyId);
        foreach (var unit in targets) audit.Log(id, "permissao.convidar", branch: unit.Id, detail: model is null ? null : ModelHistory(model));
        await SaveAsync(ct);
        return id;
    }

    private async Task<ClimateTechnician?> ClimateInviteTargetAsync(Guid? id, string email, CancellationToken ct)
    {
        if (id is null) return null;
        var row = await db.ClimateTechnicians.SingleOrDefaultAsync(item => item.CompanyId == access.CompanyId
            && item.BranchId == access.BranchId && item.Id == id, ct) ?? throw new MissingRecord();
        if (!row.Active || row.AccountId.HasValue || row.Email != email)
            throw new InvalidData("Confira a ficha ativa, o e-mail cadastrado e o vínculo do técnico.");
        return row;
    }

    public Task RevokeAsync(Guid id, CancellationToken ct) => RevokeInvitesAsync([id], ct);

    public Task<int> RevokeBatchAsync(Guid[]? ids, CancellationToken ct)
    {
        if (!CanRevokeBatch) throw new MissingRecord();
        access.RequireAdmin();
        if (ids is not { Length: >= 1 and <= 25 } || ids.Contains(Guid.Empty))
            throw new InvalidData("Selecione de 1 a 25 convites da página.");
        return RevokeInvitesAsync(ids.Distinct().ToArray(), ct);
    }

    private async Task<int> RevokeInvitesAsync(Guid[] ids, CancellationToken ct)
    {
        var allowed = Units().Select(unit => unit.Id).ToHashSet();
        var candidates = await db.Invitations.AsNoTracking().Where(row => row.CompanyId == access.CompanyId && ids.Contains(row.Id))
            .ToListAsync(ct);
        if (candidates.Count != ids.Length) throw new MissingRecord();
        var branchesByInvite = new Dictionary<Guid, Guid[]>();
        foreach (var candidate in candidates)
        {
            var branches = await DbScope.InvitationBranchIdsAsync(db, candidate, ct);
            if (branches.Any(branch => !allowed.Contains(branch))) throw new MissingRecord();
            branchesByInvite.Add(candidate.Id, branches);
        }
        var canSetRoles = await LockTeamChangeAsync(branchesByInvite.Values.SelectMany(branches => branches), ClimatePermissions.TeamManage, ct);

        var pending = new List<Invitation>();
        var now = DateTimeOffset.UtcNow;
        foreach (var id in ids.Order())
        {
            var invite = await DbScope.TeamInviteForUpdateAsync(db, access.CompanyId, id, ct) ?? throw new MissingRecord();
            if (!canSetRoles && invite.Role != Roles.Technician) throw new AccessDenied();
            if (invite.Accepted.HasValue) throw new InvalidData("O convite já foi aceito. Gerencie o vínculo na equipe.");
            if (invite.Revoked.HasValue) continue;
            if (invite.Expires <= now) throw new InvalidData("O convite expirou. Atualize a lista de convites.");
            pending.Add(invite);
        }
        foreach (var invite in pending)
        {
            invite.Revoked = now;
            foreach (var branch in branchesByInvite[invite.Id]) audit.Log(invite.Id, "permissao.revogar_convite", branch: branch);
        }
        if (pending.Count > 0) await SaveAsync(ct);
        return pending.Count;
    }

    public Task UpdateMemberAsync(Guid id, TeamChange change, CancellationToken ct) => UpdateMemberAsync(id, change, false, ct);

    public Task UpdateMemberAsync(Guid id, TeamChange change, bool legacy, CancellationToken ct) =>
        UpdateMemberAsync(id, change, legacy, null, ct);

    private async Task UpdateMemberAsync(Guid id, TeamChange change, bool legacy, Action<Membership>? updateSolar, CancellationToken ct)
    {
        var branches = Units();
        var target = await MemberAsync(id, ct);
        var unit = branches.Single(item => item.Id == target.Branch);
        if (target.Account == access.User.Id) throw new InvalidData("Peça a outro administrador para alterar o seu vínculo.");
        var note = Optional(change.Note, "Observação da concessão", 500);
        var canSetRoles = await LockTeamChangeAsync([unit.Id], ClimatePermissions.TeamManage, ct);
        var row = await db.Memberships.SingleOrDefaultAsync(item => item.CompanyId == access.CompanyId && item.BranchId == unit.Id && item.Id == id, ct)
            ?? throw new MissingRecord();
        if (!legacy && row.Version != change.Version) throw new ConcurrentEdit();
        var thirdParty = change.ThirdPartyId ?? row.ThirdPartyId;
        if (thirdParty == Guid.Empty) thirdParty = null;
        if (change.ThirdPartyId.HasValue && product.Slug != "sst") throw new InvalidData("O vínculo com prestador está disponível em SST.");
        if (thirdParty is Guid scopedParty && (change.Active || thirdParty != row.ThirdPartyId))
            await RequireActivePartyAsync(unit.Id, scopedParty, ct);
        if (change.Model is not null && (!HasAccessModels || thirdParty.HasValue))
            throw new InvalidData("Selecione um modelo de acesso compatível com o vínculo.");
        var model = change.Model is { } selected ? await ResolveAccessModelAsync(selected, [unit.Id], ct) : null;
        var role = thirdParty.HasValue ? Roles.Technician : RequireRole(model?.Role ?? change.Role ?? (!canSetRoles ? row.Role : null));
        var proposed = thirdParty.HasValue ? [] : ValidatePermissions(model?.Permissions ?? change.Permissions ?? (!canSetRoles ? row.Permissions : null), [unit], role);
        if (legacy && IsClimate && model is null)
        {
            var submitted = change.Permissions ?? [];
            if (!submitted.Any(ClimatePermissions.ClientModes.Contains))
                proposed = [.. proposed, .. row.Permissions.Where(ClimatePermissions.ClientModes.Contains)];
            if (!submitted.Any(ClimatePermissions.QuoteModes.Contains))
                proposed = [.. proposed, .. row.Permissions.Where(ClimatePermissions.QuoteModes.Contains)];
            if (!submitted.Any(ClimatePermissions.StockModes.Contains))
                proposed = [.. proposed, .. row.Permissions.Where(ClimatePermissions.StockModes.Contains)];
            if (!submitted.Any(ClimatePermissions.IoTOptions.Contains))
                proposed = [.. proposed, .. row.Permissions.Where(ClimatePermissions.IoTOptions.Contains)];
            if (!submitted.Any(ClimatePermissions.FinanceModes.Contains))
                proposed = [.. proposed, .. row.Permissions.Where(ClimatePermissions.FinanceModes.Contains)];
            if (!submitted.Any(ClimatePermissions.TeamOptions.Contains))
                proposed = [.. proposed, .. row.Permissions.Where(ClimatePermissions.TeamOptions.Contains)];
            if (!submitted.Any(ClimatePermissions.AuditModes.Contains))
                proposed = [.. proposed, .. row.Permissions.Where(ClimatePermissions.AuditModes.Contains)];
            if (!submitted.Any(ClimatePermissions.SettingsModes.Contains))
                proposed = [.. proposed, .. row.Permissions.Where(ClimatePermissions.SettingsModes.Contains)];
            if (!submitted.Any(ClimatePermissions.SubscriptionModes.Contains))
                proposed = [.. proposed, .. row.Permissions.Where(ClimatePermissions.SubscriptionModes.Contains)];
            if (!submitted.Any(ClimatePermissions.FiscalOptions.Contains))
                proposed = [.. proposed, .. row.Permissions.Where(ClimatePermissions.FiscalOptions.Contains)];
            if (!submitted.Any(ClimatePermissions.AssetModes.Contains))
                proposed = [.. proposed, .. row.Permissions.Where(ClimatePermissions.AssetModes.Contains)];
            if (!submitted.Any(ClimatePermissions.OrderOptions.Contains))
                proposed = [.. proposed, .. row.Permissions.Where(ClimatePermissions.OrderOptions.Contains)];
            if (!submitted.Any(ClimatePermissions.AgendaModes.Contains))
                proposed = [.. proposed, .. row.Permissions.Where(ClimatePermissions.AgendaModes.Contains)];
            if (!submitted.Any(ClimatePermissions.PmocApprovalModes.Contains))
                proposed = [.. proposed, .. row.Permissions.Where(ClimatePermissions.PmocApprovalModes.Contains)];
        }
        if (!canSetRoles && (row.Role != Roles.Technician || role != Roles.Technician
            || model is null && !proposed.ToHashSet(StringComparer.Ordinal).SetEquals(row.Permissions))) throw new AccessDenied();
        if (!thirdParty.HasValue && !row.Permissions.Contains(Permission.Clinical)) RequireClinicalWorkflow(proposed);
        else if (!thirdParty.HasValue && (!unit.CanGrantClinical || product.Slug == "sst" && await db.SstClinicalGrants.AnyAsync(grant =>
            grant.CompanyId == access.CompanyId && grant.BranchId == unit.Id && grant.AccountId == row.AccountId, ct)))
        {
            if (!unit.CanGrantClinical && change.Active && !row.Active) throw new AccessDenied();
            proposed = [.. proposed.Where(permission => permission != Permission.Clinical), Permission.Clinical];
        }
        if (IsClimate)
        {
            if (model is not null) SetAppliedModel(row, model.Id, model.BranchId, model.Version);
            else if (row.Role != role || !proposed.ToHashSet(StringComparer.Ordinal).SetEquals(row.Permissions))
                SetAppliedModel(row, null, null, null);
        }
        row.Role = role;
        row.Permissions = proposed;
        var changedScope = row.ThirdPartyId != thirdParty;
        row.ThirdPartyId = thirdParty;
        row.Active = change.Active;
        updateSolar?.Invoke(row);
        row.Version++;
        audit.Log(id, change.Active ? "permissao.alterar" : "permissao.revogar", branch: unit.Id, detail: note);
        if (model is not null) audit.Log(id, "permissao.modelo_aplicar", branch: unit.Id, detail: ModelHistory(model));
        if (changedScope) audit.Log(id, "permissao.vincular_terceiro", branch: unit.Id, detail: thirdParty?.ToString("D"));
        await SaveAsync(ct);
    }

    public async Task<IReadOnlyList<SstChoice>> ThirdPartyOptionsAsync(Guid? branch, CancellationToken ct)
    {
        if (product.Slug != "sst") return [];
        var options = new List<SstChoice>();
        foreach (var unit in FilterUnits(branch))
        {
            var rows = await SstThirdPartyAccess.ActiveParties(db, access.CompanyId, unit.Id).OrderBy(row => row.Name).ThenBy(row => row.Id)
                .Select(row => new { row.Id, row.Name, row.SequenceNumber }).ToArrayAsync(ct);
            options.AddRange(rows.Select(row => new SstChoice(row.Id,
                $"{RecordCode.Format(row.SequenceNumber, "TR")} · {row.Name} · {unit.Name}", unit.Id)));
        }
        return options;
    }

    private async Task RequireActivePartyAsync(Guid branch, Guid party, CancellationToken ct)
    {
        if (!await SstThirdPartyAccess.ActiveParties(db, access.CompanyId, branch).AnyAsync(row => row.Id == party, ct))
            throw new InvalidData("Selecione um prestador ativo da filial autorizada.");
    }

    public async Task<TeamProfile> ProfileAsync(Guid branch, string? role, CancellationToken ct)
    {
        var unit = FilterUnits(branch).Single();
        var chosen = RequireRole(role);
        var row = await Profiles(branch).AsNoTracking().SingleOrDefaultAsync(item => item.Role == chosen, ct);
        var permissions = row?.Permissions ?? Defaults(chosen);
        int? activeMembers = IsClimate ? await db.Memberships.CountAsync(member => member.CompanyId == access.CompanyId
            && member.BranchId == branch && member.Role == chosen && member.Active, ct) : null;
        return new(chosen, branch, permissions.Where(permission => permission != Permission.Clinical).ToArray(), row?.Version ?? 0)
        {
            ActiveMembers = activeMembers
        };
    }

    public async Task SaveProfileAsync(Guid branch, string? role, TeamProfileChange input, CancellationToken ct)
    {
        var unit = FilterUnits(branch).Single();
        var chosen = RequireRole(role);
        var permissions = ValidatePermissions(input.Permissions, [unit], chosen);
        RequireClinicalWorkflow(permissions, individual: false);
        var note = Optional(input.Note, "Observação da concessão", 500);
        await LockTeamChangeAsync([branch], ClimatePermissions.TeamRoles, ct);
        var row = await Profiles(branch).SingleOrDefaultAsync(item => item.Role == chosen, ct);
        if ((row?.Version ?? 0) != input.Version) throw new ConcurrentEdit();
        if (row is null)
        {
            row = new PermissionProfile { CompanyId = access.CompanyId, BranchId = branch, Role = chosen };
            db.PermissionProfiles.Add(row);
        }
        else row.Version++;
        row.Permissions = permissions;
        audit.Log(branch, "permissao.perfil_alterar", branch: branch, detail: note);
        await SaveAsync(ct);
    }

    private IQueryable<PermissionProfile> Profiles(Guid branch) => db.PermissionProfiles.Where(row => row.CompanyId == access.CompanyId && row.BranchId == branch);

    private IQueryable<TeamMember> MemberRows(IReadOnlyList<TeamUnit> units)
    {
        var ids = units.Select(unit => unit.Id).ToArray();
        var scoped = from member in db.Memberships.AsNoTracking() join account in db.Accounts.AsNoTracking() on member.AccountId equals account.Id
                     join branch in db.Branches.AsNoTracking() on member.BranchId equals branch.Id
                     where member.CompanyId == access.CompanyId && ids.Contains(member.BranchId)
                     select new { member, account, branch };
        var names = HasSolarTeam
            ? scoped.Select(row => new { row.member, row.account, row.branch, Name = row.member.SolarTeamName ?? row.account.Name })
            : scoped.Select(row => new { row.member, row.account, row.branch, row.account.Name });
        var includeLogin = HasWorkshopEmployees;
        return names.Select(row => new TeamMember
        {
            Login = includeLogin ? db.Credentials.Where(item => item.AccountId == row.account.Id).Select(item => item.Login).FirstOrDefault() : null,
            Id = row.member.Id, Account = row.account.Id, Name = row.Name, Email = row.account.Email, Branch = row.branch.Id, Unit = row.branch.Name,
            Role = row.member.Role, Permissions = row.member.Permissions, Active = row.member.Active, Version = row.member.Version
        });
    }

    private TeamUnit[] FilterUnits(Guid? branch)
    {
        var units = Units();
        if (branch is Guid id) units = units.Where(unit => unit.Id == id).ToArray();
        if (units.Length == 0) throw new MissingRecord();
        return units;
    }

    private async Task LockAsync(IEnumerable<Guid> branches, CancellationToken ct)
    {
        foreach (var id in branches.Distinct().Order())
        {
            if (!await DbScope.LockActiveBranchAsync(db, access.CompanyId, id, ct)
                || !await DbScope.BranchAdministratorAsync(db, access.CompanyId, id, access.User.Id, ct)) throw new MissingRecord();
        }
    }

    private static TeamMember HideClinical(TeamMember row, IReadOnlyList<TeamUnit> units) => units.Single(unit => unit.Id == row.Branch).CanGrantClinical ? row
        : row with { Permissions = row.Permissions.Where(permission => permission != Permission.Clinical).ToArray() };

    private static string RequireRole(string? role) => role is Roles.Administrator or Roles.Technician ? role : throw new InvalidData("Selecione um perfil válido.");

    private string[] ValidatePermissions(string[]? values, IReadOnlyList<TeamUnit> units, string role)
    {
        var selected = values?.Distinct(StringComparer.Ordinal).ToArray() ?? [];
        var allowed = IsClimate ? Permission.Grantable.Concat(ClimatePermissions.Options)
            : product.Slug == "logistica" ? PermissionOptions : Permission.Grantable;
        if (selected.Except(allowed).Any()) throw new InvalidData("Há permissões desconhecidas.");
        if (selected.Contains(Permission.DispatchCheck) && (role != Roles.Technician
            || selected.Any(value => value is Permission.Operations or Permission.Reports)))
            throw new InvalidData("Para a conferência cega de saída, use o perfil Técnico e desmarque Operações e Relatórios nesta filial.");
        if (selected.Contains(Permission.Clinical) && units.Any(unit => !unit.CanGrantClinical)) throw new AccessDenied();
        return IsClimate ? ClimatePermissions.Validate(selected) : selected;
    }

    private void RequireClinicalWorkflow(string[] permissions, bool individual = true)
    {
        if (!permissions.Contains(Permission.Clinical)) return;
        if (product.Slug == "oticas")
        {
            if (individual) return;
            throw new InvalidData("Conceda o acesso clínico individualmente pelo vínculo ou convite da equipe.");
        }
        throw new InvalidData("Registre a nova concessão em Autorizações clínicas de SST.");
    }

    private static string[] Defaults(string role) => role == Roles.Administrator ? [.. Permission.Standard] : [Permission.Clients, Permission.Operations, Permission.Reports];

    private static string? Optional(string? value, string label, int length) => CompanyService.Text(value, label, length, false) is { Length: > 0 } text ? text : null;

    private async Task SaveAsync(CancellationToken ct)
    {
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException) { throw new ConcurrentEdit(); }
        catch (DbUpdateException error) when (error.InnerException is MySql.Data.MySqlClient.MySqlException { Number: 1062 }) { throw new ConcurrentEdit(); }
    }
}
