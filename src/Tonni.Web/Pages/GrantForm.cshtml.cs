using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class GrantFormModel(TeamAdministration team) : RecordForm
{
    [BindProperty] public TeamChange Input { get; set; } = new(null, [], true, 0, null);
    [BindProperty(SupportsGet = true, Name = "voltarEquipe")] public string? ReturnToUsers { get; set; }
    [BindProperty(SupportsGet = true, Name = "voltarTecnicos")] public string? ReturnToTechnicians { get; set; }
    public string? TechniciansUrl => team.HasSecurityTechnicians ? SecurityTechnicianRoutes.SafeReturn(Request, Url, ReturnToTechnicians) : null;
    public TeamMember Member { get; private set; } = null!;
    public string[] Options { get; private set; } = [];
    public string? Notice { get; private set; }
    public bool HasThirdPartyScope => team.HasUserDirectory;
    public bool HasModels => team.HasAccessModels;
    public bool UsesPermissionGroups => team.UsesPermissionGroups;
    public bool MaySetPermissions => team.MayManageRoles(Member.Branch);
    [BindProperty(Name = "modelo")] public string? SelectedModel { get; set; }
    public IReadOnlyList<TeamAccessModelChoice> Models { get; private set; } = [];
    public IReadOnlyList<SstChoice> ThirdParties { get; private set; } = [];
    public bool ShowWaterLogin => team.HasWaterUsers;
    public string? UsersUrl => team.HasUserDirectory || HasModels || team.HasWaterUsers ? TeamUserRoutes.SafeReturn(Request, Url, ReturnToUsers) : null;

    public async Task OnGetAsync([FromRoute] Guid id, CancellationToken ct)
    {
        await LoadAsync(id, ct);
        Input = new(Member.Role, Member.Permissions, Member.Active, Member.Version, null, Member.ThirdPartyId);
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] Guid id, CancellationToken ct)
    {
        await LoadAsync(id, ct);
        if (!ModelState.IsValid) return FormError("Confira os dados do vínculo.");
        try
        {
            var model = HasModels ? TeamModelFields.Parse(SelectedModel) : null;
            await team.UpdateMemberAsync(id, AccessChange() with { Model = model }, ct);
        }
        catch (Tonni.Application.InvalidData error) { return FormError(error.Message); }
        catch (ConcurrentEdit error) { return FormError(error.Message, 409); }
        TempData["RegistroSalvo"] = "Vínculo atualizado nesta unidade.";
        return RedirectToPage("/Grants", new { unidade = Member.Branch, pessoa = id, voltarEquipe = UsersUrl, voltarTecnicos = TechniciansUrl });
    }

    public async Task<IActionResult> OnPostPerfilAsync([FromRoute] Guid id, CancellationToken ct)
    {
        await LoadAsync(id, ct);
        try
        {
            if (HasModels && TeamModelFields.Parse(SelectedModel) is { } reference)
            {
                await LoadSelectedModelAsync(reference, ct);
                Notice = UsesPermissionGroups ? "Permissões do grupo carregadas. Confira antes de salvar." : "Permissões do modelo carregadas. Confira antes de salvar.";
            }
            else if (MaySetPermissions)
            {
                var profile = await team.ProfileAsync(Member.Branch, Input.Role, ct);
                Input = Input with { Permissions = profile.Permissions };
                Notice = "Permissões do perfil carregadas. Confira antes de salvar.";
            }
            else Input = AccessChange();
            return Page();
        }
        catch (Tonni.Application.InvalidData error) { return FormError(error.Message); }
        catch (ConcurrentEdit error) { return FormError(error.Message, 409); }
    }

    public async Task<IActionResult> OnPostRevisarAsync([FromRoute] Guid id, CancellationToken ct)
    {
        await LoadAsync(id, ct);
        try
        {
            if (HasModels && TeamModelFields.Parse(SelectedModel) is { } reference) await LoadSelectedModelAsync(reference, ct);
            else Input = AccessChange();
        }
        catch (Tonni.Application.InvalidData error) { return FormError(error.Message); }
        catch (ConcurrentEdit error) { return FormError(error.Message, 409); }
        if (!ModelState.IsValid || (Input.Permissions ?? []).Except(Options).Any()) return FormError("Confira as permissões do vínculo.");
        Notice = Input.Active ? Input.ThirdPartyId is Guid party && party != Guid.Empty ? "A conta usará a área restrita do prestador nesta unidade."
            : $"Acesso proposto para {Member.Unit}: {string.Join(", ", (Input.Permissions ?? []).Select(Ui.PermissionLabel))}."
            : $"O vínculo será inativado em {Member.Unit}.";
        return Page();
    }

    private async Task LoadSelectedModelAsync(TeamModelReference reference, CancellationToken ct)
    {
        var model = await team.PreviewAccessModelAsync(reference, [Member.Branch], ct);
        Input = Input with { Role = model.Role, Permissions = model.Permissions };
        ModelState.Remove("Input.Role");
    }

    private TeamChange AccessChange() => MaySetPermissions ? Input : Input with { Role = Member.Role, Permissions = Member.Permissions };

    private async Task LoadAsync(Guid id, CancellationToken ct)
    {
        Member = await team.MemberAsync(id, ct);
        if (!team.MayManageMember(Member)) throw new AccessDenied();
        Options = await team.MemberPermissionsForAsync(Member, ct);
        ThirdParties = await team.ThirdPartyOptionsAsync(Member.Branch, ct);
        Models = await team.AccessModelOptionsAsync(Member.Branch, ct);
    }
}
