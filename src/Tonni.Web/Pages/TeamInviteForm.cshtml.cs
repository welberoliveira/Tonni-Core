using Microsoft.AspNetCore.Mvc;
using Tonni.Application;
using Tonni.Modules;

namespace Tonni.Web.Pages;

public sealed class TeamInviteFormModel(TeamAdministration team, ProductSession session) : RecordForm
{
    [BindProperty] public TeamInviteInput Input { get; set; } = new(null, Roles.Technician, [], Operation: Guid.NewGuid());
    [BindProperty(SupportsGet = true, Name = "voltarEquipe")] public string? ReturnToUsers { get; set; }
    [BindProperty(SupportsGet = true, Name = "voltarTecnicos")] public string? ReturnToTechnicians { get; set; }
    public string? TechniciansUrl => team.HasSecurityTechnicians ? SecurityTechnicianRoutes.SafeReturn(Request, Url, ReturnToTechnicians) : null;
    public string? ClimateTechnicianUrl => team.IsClimate && Input.ClimateTechnicianId is Guid id
        ? Request.PathBase + ClimateTechnicians.Path + $"/{id:D}" : null;
    public string? WorkshopEmployeeUrl => team.HasWorkshopEmployees && Input.WorkshopEmployeeId is Guid employee
        ? Request.PathBase + WorkshopEmployees.Path + $"/{employee:D}" : null;
    public TeamUnit[] Units { get; private set; } = [];
    public string[] Permissions { get; private set; } = [];
    public string? Preview { get; private set; }
    public IReadOnlyList<SstChoice> ThirdParties { get; private set; } = [];
    public bool HasThirdPartyScope => team.HasUserDirectory;
    public bool HasModels => team.HasAccessModels;
    public bool UsesPermissionGroups => team.UsesPermissionGroups;
    public bool MaySetPermissions => !HasModels || (Input.Branches is { Length: > 0 } branches
        ? branches.All(branch => team.MayManageRoles(branch)) : team.MayManageRoles());
    [BindProperty(SupportsGet = true, Name = "modelo")] public string? SelectedModel { get; set; }
    public IReadOnlyList<TeamAccessModelChoice> Models { get; private set; } = [];
    public string? UsersUrl => team.HasUserDirectory || HasModels || team.HasWaterUsers
        ? TeamUserRoutes.SafeReturn(Request, Url, ReturnToUsers, allowInvites: HasModels || team.HasWaterUsers) : null;

    public async Task<IActionResult> OnGetAsync(Guid? unidade, Guid? terceiro, Guid? tecnico, Guid? funcionario, CancellationToken ct)
    {
        if (team.HasSolarTeam) return LocalRedirect(Request.PathBase + TeamAdministration.SolarTeamPath + "/novo");
        await LoadAsync(ct);
        if (tecnico is Guid id)
        {
            var contact = await team.ClimateInvitationContactAsync(id, ct);
            var profile = await team.ProfileAsync(team.CurrentBranch, Roles.Technician, ct);
            Input = Input with { ClimateTechnicianId = id, Name = contact.Name, Email = contact.Email,
                Branches = [team.CurrentBranch], Permissions = profile.Permissions };
            SelectedModel = null;
            return Page();
        }
        if (funcionario is Guid employee)
        {
            var contact = await team.WorkshopInvitationContactAsync(employee, ct);
            var profile = await team.ProfileAsync(team.CurrentBranch, Roles.Technician, ct);
            Input = Input with { WorkshopEmployeeId = employee, Name = contact.Name, Email = contact.Email,
                Branches = [team.CurrentBranch], Permissions = profile.Permissions };
            SelectedModel = null;
            return Page();
        }
        var party = ThirdParties.SingleOrDefault(party => party.Id == terceiro);
        var branch = party?.Establishment ?? ((HasModels || UsersUrl is not null || TechniciansUrl is not null) && unidade is Guid requested
            ? requested : team.CurrentBranch);
        if (!Units.Any(unit => unit.Id == branch)) throw new AccessDenied();
        Input = Input with { Branches = [branch], ThirdPartyId = party?.Id,
            Permissions = party is null ? (await team.ProfileAsync(branch, Input.Role, ct)).Permissions : [] };
        if (HasModels && !string.IsNullOrWhiteSpace(SelectedModel)) return await LoadPermissionsAsync(ct);
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        await LoadAsync(ct);
        if (!ModelState.IsValid || string.IsNullOrWhiteSpace(Input.Name) || Input.Operation is null) return FormError("Informe o nome e confira os dados do convite.");
        if (TechniciansUrl is not null && Input.Role != Roles.Technician) return FormError("Selecione o perfil de técnico.");
        var origin = session.PublicOrigin ?? throw new InvalidOperationException("Configure a origem pública dos convites.");
        try
        {
            var model = HasModels ? TeamModelFields.Parse(SelectedModel) : null;
            await team.InviteAsync(Input with { Branches = Input.Branches ?? [], Model = model }, origin + Request.PathBase + "/ativar", ct);
        }
        catch (Tonni.Application.InvalidData error) { return FormError(error.Message); }
        catch (ConcurrentEdit error) { return FormError(error.Message, 409); }
        TempData["RegistroSalvo"] = "Convite incluído na fila de e-mail.";
        var branch = (HasModels || team.HasWaterUsers) && Input.Branches is { Length: 1 } ? Input.Branches[0] : (Guid?)null;
        return (WorkshopEmployeeUrl ?? ClimateTechnicianUrl ?? TechniciansUrl) is { } back ? LocalRedirect(back) : RedirectToPage("/Team", new { aba = "convites", q = Input.Email, unidade = branch });
    }

    public async Task<IActionResult> OnPostPerfilAsync(CancellationToken ct)
    {
        await LoadAsync(ct);
        return await LoadPermissionsAsync(ct);
    }

    private async Task<IActionResult> LoadPermissionsAsync(CancellationToken ct)
    {
        try
        {
            if (HasModels && TeamModelFields.Parse(SelectedModel) is { } reference)
            {
                var model = await team.PreviewAccessModelAsync(reference, Input.Branches ?? [], ct);
                Input = Input with { Role = model.Role, Permissions = model.Permissions };
                ModelState.Remove("Input.Role");
                var label = UsesPermissionGroups ? "Grupo" : "Modelo";
                Preview = $"{label} {model.Name} · Revisão {model.Version} · {model.Role}. Confira as permissões antes de enviar.";
            }
            else
            {
                var unit = Units.FirstOrDefault(row => row.Id == team.CurrentBranch && Input.Branches?.Contains(row.Id) == true)
                    ?? Units.FirstOrDefault(row => Input.Branches?.Contains(row.Id) == true);
                if (unit is null) return FormError("Selecione uma unidade para carregar o perfil.");
                var profile = await team.ProfileAsync(unit.Id, MaySetPermissions ? Input.Role : Roles.Technician, ct);
                var allowed = Units.Where(row => Input.Branches!.Contains(row.Id)).All(row => row.CanGrantClinical);
                Input = Input with { Permissions = profile.Permissions.Where(item => item != Permission.Clinical || allowed).ToArray() };
                Preview = "Permissões do perfil de " + unit.Name + " carregadas. Confira antes de enviar.";
            }
            return Page();
        }
        catch (Tonni.Application.InvalidData error) { return FormError(error.Message); }
        catch (ConcurrentEdit error) { return FormError(error.Message, 409); }
    }

    private async Task LoadAsync(CancellationToken ct)
    {
        Units = team.Units().Where(unit => team.MayManageUsers(unit.Id)).ToArray();
        if (Units.Length == 0) throw new AccessDenied();
        Permissions = team.PermissionsFor(null, individual: true);
        ThirdParties = await team.ThirdPartyOptionsAsync(null, ct);
        Models = await team.AccessModelOptionsAsync(null, ct);
    }
}
