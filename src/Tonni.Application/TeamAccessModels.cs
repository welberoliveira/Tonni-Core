using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record TeamModelReference(Guid Id, int Version);
public sealed record TeamAccessModelInput(Guid Branch, string? Name, string? Description, string? Role, string[]? Permissions,
    bool Active = true, int Version = 0);
public sealed record TeamAppliedInviteModel(Guid Id, string Name, int Version);
public sealed record TeamAccessModelRow(Guid Id, Guid Branch, ushort Number, string Name, string Description, string Role,
    string[] Permissions, bool Active, int Version)
{
    public string Code => RecordCode.Format(Number, "PA");
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public int? ActiveMembers { get; init; }
}
public sealed record TeamAccessModelList(IReadOnlyList<TeamAccessModelRow> Rows, bool More)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public int? Total { get; init; }
}
public sealed record TeamAccessModelChoice(Guid Id, Guid Branch, string BranchName, string Name, string Role, string[] Permissions, int Version);

public sealed partial class TeamAdministration
{
    public const string AccessModelsPath = "/perfis/modelos";
    public bool IsClimate => product.Slug == "climatizacao";
    public bool HasAccessModels => SupportsAccessModels(product.Slug);
    public bool UsesPermissionGroups => product.Slug == "extintores";
    public static bool SupportsAccessModels(string? slug) => slug is "climatizacao" or "extintores";
    private const int AccessModelsPageSize = 25;

    private void RequireAccessModels()
    {
        if (!HasAccessModels) throw new MissingRecord();
        _ = Units();
    }

    private IQueryable<TeamAccessModel> AccessModels() =>
        db.TeamAccessModels.Where(row => row.CompanyId == access.CompanyId);

    public async Task<TeamAccessModelList> AccessModelsAsync(Guid branch, string? search, bool? active, int page, CancellationToken ct)
    {
        RequireAccessModels();
        FilterUnits(branch);
        var term = CompanyService.Text(search, "Busca", 120, false);
        var rows = AccessModels().AsNoTracking().Where(row => row.BranchId == branch);
        if (active.HasValue) rows = rows.Where(row => row.Active == active.Value);
        if (term.Length > 0)
        {
            var code = RecordCode.Parse(term, "PA");
            rows = rows.Where(row => row.Number == code || row.Name.Contains(term) || row.Description.Contains(term));
        }
        var records = await rows.OrderBy(row => row.Name).ThenBy(row => row.Number)
            .Skip((Math.Clamp(page, 1, 10_000) - 1) * AccessModelsPageSize).Take(AccessModelsPageSize + 1)
            .Select(row => new TeamAccessModelRow(row.Id, row.BranchId, row.Number, row.Name, row.Description,
                row.Role, row.Permissions, row.Active, row.Version)).ToArrayAsync(ct);
        if (UsesPermissionGroups)
        {
            audit.Log(Guid.Empty, "permissao.modelo_listar", branch: branch);
            await SaveAsync(ct);
        }
        var pageRows = records.Take(AccessModelsPageSize).ToArray();
        if (!IsClimate) return new(pageRows, records.Length > AccessModelsPageSize);
        return new(await WithModelMembersAsync(branch, pageRows, ct), records.Length > AccessModelsPageSize)
        {
            Total = await rows.CountAsync(ct)
        };
    }

    public async Task<TeamAccessModelRow> AccessModelAsync(Guid id, CancellationToken ct)
    {
        RequireAccessModels();
        var branches = Units().Select(unit => unit.Id).ToArray();
        var model = await AccessModels().AsNoTracking().Where(row => row.Id == id && branches.Contains(row.BranchId))
            .Select(row => new TeamAccessModelRow(row.Id, row.BranchId, row.Number, row.Name, row.Description,
                row.Role, row.Permissions, row.Active, row.Version)).SingleOrDefaultAsync(ct) ?? throw new MissingRecord();
        if (UsesPermissionGroups)
        {
            audit.Log(model.Id, "permissao.modelo_consultar", branch: model.Branch);
            await SaveAsync(ct);
        }
        return IsClimate ? (await WithModelMembersAsync(model.Branch, [model], ct)).Single() : model;
    }

    private async Task<TeamAccessModelRow[]> WithModelMembersAsync(Guid branch, TeamAccessModelRow[] rows, CancellationToken ct)
    {
        if (rows.Length == 0) return rows;
        var ids = rows.Select(row => row.Id).ToArray();
        var counts = await db.Memberships.AsNoTracking().Where(member => member.CompanyId == access.CompanyId
            && member.BranchId == branch && member.Active && member.AppliedAccessModelBranchId == branch
            && member.AppliedAccessModelId.HasValue && ids.Contains(member.AppliedAccessModelId.Value))
            .GroupBy(member => member.AppliedAccessModelId!.Value)
            .Select(group => new { Id = group.Key, Count = group.Count() }).ToDictionaryAsync(row => row.Id, row => row.Count, ct);
        return rows.Select(row => row with { ActiveMembers = counts.GetValueOrDefault(row.Id) }).ToArray();
    }

    public async Task<Guid> SaveAccessModelAsync(Guid? id, TeamAccessModelInput input, CancellationToken ct)
    {
        RequireAccessModels();
        var unit = FilterUnits(input.Branch).Single();
        var role = RequireRole(input.Role);
        var permissions = ValidatePermissions(input.Permissions, [unit], role);
        RequireClinicalWorkflow(permissions);
        var name = CompanyService.Text(input.Name, "Nome do modelo", 120);
        var description = CompanyService.Text(input.Description, "Descrição do modelo", 500, false);
        if (name.Any(char.IsControl)) throw new InvalidData("Informe o nome do modelo em uma única linha.");
        await LockTeamChangeAsync([unit.Id], ClimatePermissions.TeamRoles, ct);

        var rows = AccessModels().Where(row => row.BranchId == unit.Id);
        var row = id.HasValue ? await rows.SingleOrDefaultAsync(item => item.Id == id.Value, ct) ?? throw new MissingRecord() : null;
        if (input.Version != (row?.Version ?? 0)) throw new ConcurrentEdit();
        if (await rows.AnyAsync(item => item.Id != id && item.Name == name, ct))
            throw new InvalidData("Já existe um modelo com esse nome na filial.");
        if (row is null)
        {
            var last = await rows.MaxAsync(item => (ushort?)item.Number, ct) ?? 0;
            if (last == ushort.MaxValue) throw new InvalidData("A sequência de modelos de acesso da filial atingiu o limite.");
            row = new() { Id = Guid.NewGuid(), CompanyId = access.CompanyId, BranchId = unit.Id, Number = (ushort)(last + 1) };
            db.TeamAccessModels.Add(row);
        }
        else row.Version++;
        row.Name = name;
        row.Description = description;
        row.Role = role;
        row.Permissions = permissions;
        row.Active = input.Active;
        audit.Log(row.Id, id.HasValue ? "permissao.modelo_editar" : "permissao.modelo_criar", branch: unit.Id,
            detail: ModelHistory(row));
        await SaveAsync(ct);
        return row.Id;
    }

    public async Task<IReadOnlyList<TeamAccessModelChoice>> AccessModelOptionsAsync(Guid? branch, CancellationToken ct)
    {
        if (!HasAccessModels) return [];
        var units = FilterUnits(branch).Where(unit => MayManageUsers(unit.Id)).ToArray();
        var allowedAdminModels = units.Where(unit => MayManageRoles(unit.Id)).Select(unit => unit.Id).ToArray();
        var ids = units.Select(unit => unit.Id).ToArray();
        var rows = await AccessModels().AsNoTracking().Where(row => row.Active && ids.Contains(row.BranchId)
                && (row.Role == Roles.Technician || allowedAdminModels.Contains(row.BranchId)))
            .OrderBy(row => row.Name).ThenBy(row => row.Id).Select(row => new { row.Id, row.BranchId, row.Name, row.Role, row.Permissions, row.Version })
            .ToArrayAsync(ct);
        var names = units.ToDictionary(unit => unit.Id, unit => unit.Name);
        return rows.Select(row => new TeamAccessModelChoice(row.Id, row.BranchId, names[row.BranchId],
            row.Name, row.Role, row.Permissions, row.Version)).ToArray();
    }

    public async Task<TeamAccessModelChoice> PreviewAccessModelAsync(TeamModelReference reference, IReadOnlyList<Guid> branches, CancellationToken ct)
    {
        RequireAccessModels();
        var units = Units();
        if (branches.Count == 0 || branches.Any(branch => !units.Any(unit => unit.Id == branch)))
            throw new InvalidData("Selecione as filiais autorizadas para carregar o modelo.");
        if (branches.Any(branch => !MayManageUsers(branch))) throw new AccessDenied();
        var row = await ResolveAccessModelAsync(reference, branches.ToArray(), ct);
        if (branches.Any(branch => !MayManageRoles(branch)))
        {
            if (row.Role != Roles.Technician) throw new AccessDenied();
            _ = await DelegatedInvitePermissionsAsync(branches.ToArray(), row, ct);
        }
        return new(row.Id, row.BranchId, units.Single(unit => unit.Id == row.BranchId).Name,
            row.Name, row.Role, row.Permissions, row.Version);
    }

    private async Task<TeamAccessModel> ResolveAccessModelAsync(TeamModelReference reference, Guid[] branches, CancellationToken ct)
    {
        RequireAccessModels();
        if (UsesPermissionGroups && branches.Length != 1)
            throw new InvalidData("Selecione apenas a unidade do grupo de permissões.");
        var row = await AccessModels().AsNoTracking().SingleOrDefaultAsync(item => item.Id == reference.Id && branches.Contains(item.BranchId), ct);
        if (row is null) throw new MissingRecord();
        if (row.Version != reference.Version) throw new ConcurrentEdit();
        if (!row.Active) throw new InvalidData("Selecione um modelo de acesso ativo.");
        return row;
    }

    private static string ModelHistory(TeamAccessModel row) =>
        $"{RecordCode.Format(row.Number, "PA")} · Revisão {row.Version} · {row.Name} · {row.Role} · {(row.Active ? "Ativo" : "Inativo")} · {string.Join(", ", row.Permissions)}";
}
