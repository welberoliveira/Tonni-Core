using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record TeamAppliedAccessModel(Guid Id, Guid Branch, string Name, int Version);
public sealed record ClimateTeamDirectory(IReadOnlyList<TeamMember> Rows, int Active, int Inactive, int Total, int Page, int Size)
{
    public bool More => Page * Size < Total;
}

public sealed partial class TeamAdministration
{
    public static IReadOnlyList<int> ClimateTeamPageSizes { get; } = Array.AsReadOnly(new[] { 10, 25, 30, 50, 100 });
    public const int DefaultClimateTeamPageSize = 30;

    public async Task<ClimateTeamDirectory> ClimateUsersAsync(Guid? branch, string? search, string? role, bool? active,
        int? page, int? size, CancellationToken ct)
    {
        if (!IsClimate) throw new MissingRecord();
        var units = FilterUnits(branch);
        if (size.HasValue && !ClimateTeamPageSizes.Contains(size.Value)) throw new InvalidData("Selecione a quantidade de vínculos por página.");
        var limit = size ?? DefaultClimateTeamPageSize;
        var directory = FilterMembers(units, search, role);
        var counts = await directory.GroupBy(row => row.Active)
            .Select(group => new { Active = group.Key, Count = group.Count() }).ToDictionaryAsync(row => row.Active, row => row.Count, ct);
        var enabled = counts.GetValueOrDefault(true);
        var disabled = counts.GetValueOrDefault(false);
        var total = active is bool state ? counts.GetValueOrDefault(state) : enabled + disabled;
        var index = Math.Clamp(page ?? 1, 1, Math.Clamp((int)Math.Ceiling((double)total / limit), 1, 10_000));
        if (active.HasValue) directory = directory.Where(row => row.Active == active.GetValueOrDefault());
        var rows = await OrderedMembers(directory).Skip((index - 1) * limit).Take(limit).ToArrayAsync(ct);
        var result = await AttachClimateDetailsAsync(rows.Select(row => HideClinical(row, units)).ToArray(), units, ct);
        audit.Log(branch ?? CurrentBranch, "clima.equipe_usuarios_listar", branch: branch ?? CurrentBranch);
        await SaveAsync(ct);
        return new(result, enabled, disabled, total, index, limit);
    }

    private async Task<IReadOnlyList<TeamMember>> AttachClimateDetailsAsync(IReadOnlyList<TeamMember> rows,
        IReadOnlyList<TeamUnit> units, CancellationToken ct)
    {
        if (rows.Count == 0) return rows;
        var accounts = rows.Select(row => row.Account).Distinct().ToArray();
        var memberships = rows.Select(row => row.Id).ToArray();
        var modelUnits = units.Select(unit => unit.Id).ToArray();
        var logins = await db.IdentityAudits.AsNoTracking().Where(entry => entry.AccountId.HasValue
            && accounts.Contains(entry.AccountId.Value) && entry.Result == "permitida"
            && (entry.Action == "entrada" || entry.Action == "segundo_fator.configurar"))
            .GroupBy(entry => entry.AccountId!.Value)
            .Select(group => new { Account = group.Key, Last = group.Max(entry => entry.Created) })
            .ToDictionaryAsync(entry => entry.Account, entry => (DateTimeOffset?)entry.Last, ct);
        var applied = await (from member in db.Memberships.AsNoTracking()
                             join model in db.TeamAccessModels.AsNoTracking()
                                 on new { member.CompanyId, BranchId = member.AppliedAccessModelBranchId, Id = member.AppliedAccessModelId }
                                 equals new { model.CompanyId, BranchId = (Guid?)model.BranchId, Id = (Guid?)model.Id }
                             where member.CompanyId == access.CompanyId && memberships.Contains(member.Id) &&
                                 modelUnits.Contains(model.BranchId) && member.AppliedAccessModelVersion.HasValue
                             select new { member.Id, Model = new TeamAppliedAccessModel(model.Id, model.BranchId, model.Name, member.AppliedAccessModelVersion!.Value) })
            .ToDictionaryAsync(row => row.Id, row => row.Model, ct);
        return rows.Select(row => row with { LastLogin = logins.GetValueOrDefault(row.Account), AppliedModel = applied.GetValueOrDefault(row.Id) }).ToArray();
    }

    public static async Task AddAcceptedMembershipsAsync(TonniDb db, Invitation invite, Guid account, string[] permissions,
        IReadOnlyCollection<Guid> branches, CancellationToken ct)
    {
        var model = db.ProductSlug == "climatizacao"
            ? await db.TeamInvitationModels.IgnoreQueryFilters().AsNoTracking().SingleOrDefaultAsync(row =>
                row.CompanyId == invite.CompanyId && row.InvitationId == invite.Id && branches.Contains(row.BranchId), ct)
            : null;
        foreach (var branch in branches)
        {
            var member = AcceptedMembership(invite, branch, account, permissions);
            if (model is not null) SetAppliedModel(member, model.ModelId, model.BranchId, model.ModelVersion);
            db.Memberships.Add(member);
        }
    }

    private static void SetAppliedModel(Membership member, Guid? id, Guid? branch, int? version)
    {
        member.AppliedAccessModelId = id;
        member.AppliedAccessModelBranchId = branch;
        member.AppliedAccessModelVersion = version;
    }
}
