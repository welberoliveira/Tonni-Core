using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;
using Tonni.Modules;

namespace Tonni.Web.Pages;

public sealed class TeamAccessModelFormModel(TeamAdministration team) : RecordForm
{
    [BindProperty] public TeamAccessModelInput Input { get; set; } = new(Guid.Empty, null, null, Roles.Technician, []);
    [BindProperty(SupportsGet = true, Name = "situacao")] public string? State { get; set; }
    [BindProperty(SupportsGet = true, Name = "detalhe")] public bool FromDetail { get; set; }
    public Guid? Id { get; private set; }
    public TeamAccessModelRow? Current { get; private set; }
    public TeamUnit[] Units { get; private set; } = [];
    public string[] Options => team.PermissionsFor(null);
    public bool UsesPermissionGroups => team.UsesPermissionGroups;
    public string Back => ListAddress(FromDetail ? Id : null);
    private string ListAddress(Guid? model) => QueryHelpers.AddQueryString($"{Request.PathBase}/perfis", new Dictionary<string, string?>
    {
        ["unidade"] = (Current?.Branch ?? Input.Branch).ToString("D"), ["modeloBusca"] = Search, ["situacao"] = State, ["modelo"] = model?.ToString("D"),
        ["p"] = PageNumber is > 1 ? PageNumber.Value.ToString(System.Globalization.CultureInfo.InvariantCulture) : null
    });
    public string FormAction => QueryHelpers.AddQueryString($"{Request.PathBase}{TeamAdministration.AccessModelsPath}" +
        (Id is Guid id ? $"/{id:D}/editar" : "/novo"), new Dictionary<string, string?>
        {
            ["q"] = Search, ["situacao"] = State, ["detalhe"] = FromDetail ? "true" : null,
            ["p"] = PageNumber is > 1 ? PageNumber.Value.ToString(System.Globalization.CultureInfo.InvariantCulture) : null
        });

    public async Task OnGetAsync([FromRoute] Guid? id, Guid? unidade, CancellationToken ct)
    {
        await LoadAsync(id, ct);
        if (Current is { } model)
            Input = new(model.Branch, model.Name, model.Description, model.Role, model.Permissions, model.Active, model.Version);
        else
        {
            var branch = unidade ?? team.CurrentBranch;
            if (!team.MayManageRoles(branch)) throw new AccessDenied();
            var baseline = await team.ProfileAsync(branch, Roles.Technician, ct);
            Input = Input with { Branch = branch, Permissions = baseline.Permissions };
        }
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        await LoadAsync(id, ct);
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os campos do modelo de acesso.");
            var saved = await team.SaveAccessModelAsync(id, Input, ct);
            TempData["RegistroSalvo"] = UsesPermissionGroups ? "Grupo de permissões salvo." : "Modelo de acesso salvo.";
            return LocalRedirect(ListAddress(saved));
        }
        catch (Tonni.Application.InvalidData error) { return FormError(error.Message); }
        catch (ConcurrentEdit error) { return FormError(error.Message, 409); }
    }

    private async Task LoadAsync(Guid? id, CancellationToken ct)
    {
        if (!team.HasAccessModels) throw new MissingRecord();
        Id = id;
        Units = team.Units().Where(unit => team.MayManageRoles(unit.Id)).ToArray();
        if (Units.Length == 0) throw new AccessDenied();
        if (id.HasValue)
        {
            Current = await team.AccessModelAsync(id.Value, ct);
            if (!team.MayManageRoles(Current.Branch)) throw new AccessDenied();
        }
    }
}
