using System.Globalization;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class AccessProfilesModel(TeamAdministration team) : PageModel
{
    public TeamUnit[] Units { get; private set; } = [];
    public Guid Unit { get; private set; }
    public IReadOnlyList<TeamProfile> Profiles { get; private set; } = [];
    public bool HasModels => team.HasAccessModels;
    public bool ShowsModelUsage => team.IsClimate;
    public bool UsesPermissionGroups => team.UsesPermissionGroups;
    public bool MayManageModels => team.MayManageRoles(Unit);
    public bool MayInvite(TeamAccessModelRow row) => team.MayManageUsers(row.Branch)
        && (row.Role == Tonni.Modules.Roles.Technician || team.MayManageRoles(row.Branch));
    public TeamAccessModelList? Models { get; private set; }
    public TeamAccessModelRow? Selected { get; private set; }
    public string? ModelSearch { get; private set; }
    public string? ModelStateFilter { get; private set; }
    public int Index { get; private set; }
    private string Root => Request.PathBase + "/perfis";

    public string DirectoryLink(int? page = null, Guid? model = null) => QueryHelpers.AddQueryString(Root, new Dictionary<string, string?>
    {
        ["unidade"] = Unit.ToString("D"), ["modeloBusca"] = ModelSearch, ["situacao"] = ModelStateFilter,
        ["p"] = (page ?? Index) > 1 ? (page ?? Index).ToString(CultureInfo.InvariantCulture) : null,
        ["modelo"] = model?.ToString("D")
    });

    public string FormLink(Guid? model = null) => QueryHelpers.AddQueryString(Request.PathBase + TeamAdministration.AccessModelsPath
        + (model is Guid id ? $"/{id:D}/editar" : "/novo"), new Dictionary<string, string?>
        {
            ["unidade"] = Unit.ToString("D"), ["q"] = ModelSearch, ["situacao"] = ModelStateFilter,
            ["p"] = Index > 1 ? Index.ToString(CultureInfo.InvariantCulture) : null, ["detalhe"] = Selected is null ? null : "true"
        });

    public string InviteLink(TeamAccessModelRow model) => QueryHelpers.AddQueryString(Request.PathBase + "/equipe/convites/novo",
        new Dictionary<string, string?> { ["unidade"] = model.Branch.ToString("D"),
            ["modelo"] = string.Create(CultureInfo.InvariantCulture, $"{model.Id:D}:{model.Version}") });

    public async Task OnGetAsync(Guid? unidade, string? modeloBusca, string? situacao, int? p, Guid? modelo, CancellationToken ct)
    {
        Units = team.Units();
        if (!HasModels)
        {
            Unit = unidade ?? team.CurrentBranch;
            await LoadDefaultsAsync(ct);
            return;
        }

        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os filtros dos modelos de acesso.");
        if (modelo is Guid selected) Selected = await team.AccessModelAsync(selected, ct);
        Unit = unidade ?? Selected?.Branch ?? team.CurrentBranch;
        if (Selected is not null && Selected.Branch != Unit) throw new MissingRecord();
        ModelSearch = modeloBusca;
        ModelStateFilter = situacao;
        Index = Math.Clamp(p ?? 1, 1, 10_000);
        await LoadDefaultsAsync(ct);
        if (Selected is null)
        {
            var active = situacao switch
            {
                "ativos" => (bool?)true, "inativos" => false, null or "" => null,
                _ => throw new Tonni.Application.InvalidData("Selecione uma situação válida.")
            };
            Models = await team.AccessModelsAsync(Unit, ModelSearch, active, Index, ct);
        }
    }

    private async Task LoadDefaultsAsync(CancellationToken ct)
    {
        var profiles = new List<TeamProfile>();
        foreach (var role in TeamAdministration.RolesAvailable) profiles.Add(await team.ProfileAsync(Unit, role, ct));
        Profiles = profiles;
    }
}
