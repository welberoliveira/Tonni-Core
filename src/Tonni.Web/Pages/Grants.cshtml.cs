using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Tonni.Application;
using Tonni.Modules;

namespace Tonni.Web.Pages;

public sealed class GrantsModel(TeamAdministration team) : PageModel
{
    public bool IsClimate => team.IsClimate;
    [BindProperty] public TeamProfileChange Input { get; set; } = new([], 0, null);
    [BindProperty(SupportsGet = true, Name = "voltarEquipe")] public string? ReturnToUsers { get; set; }
    [BindProperty(SupportsGet = true, Name = "voltarTecnicos")] public string? ReturnToTechnicians { get; set; }
    public string? TechniciansUrl => team.HasSecurityTechnicians ? SecurityTechnicianRoutes.SafeReturn(Request, Url, ReturnToTechnicians) : null;
    public TeamUnit[] Units { get; private set; } = [];
    public TeamMember? Member { get; private set; }
    public TeamProfile? Profile { get; private set; }
    public Guid Unit { get; private set; }
    public bool MayEditMember => Member is not null && team.MayManageMember(Member);
    public bool MayEditProfile => team.MayManageRoles(Unit);
    public string[] Options { get; private set; } = [];
    public string? Error { get; private set; }
    public bool Reviewing { get; private set; }
    public string[] Selected => Member?.Permissions ?? Input.Permissions ?? [];
    public bool ShowWaterLogin => team.HasWaterUsers;
    public string? UsersUrl => team.HasUserDirectory || team.HasAccessModels || team.HasWaterUsers
        ? TeamUserRoutes.SafeReturn(Request, Url, ReturnToUsers) : null;

    public async Task OnGetAsync(Guid? unidade, Guid? pessoa, string? perfil, CancellationToken ct)
    {
        await LoadAsync(unidade, pessoa, perfil, ct);
        if (Profile is not null) Input = new(Profile.Permissions, Profile.Version, null);
    }

    public async Task<IActionResult> OnPostAsync(Guid unidade, string perfil, CancellationToken ct)
    {
        await LoadAsync(unidade, null, perfil, ct);
        if (!MayEditProfile) throw new AccessDenied();
        if (!ModelState.IsValid) return Fail("Confira o perfil, a unidade e a versão.");
        try { await team.SaveProfileAsync(unidade, perfil, Input, ct); }
        catch (Tonni.Application.InvalidData error) { return Fail(error.Message); }
        catch (ConcurrentEdit error) { return Fail(error.Message, 409); }
        TempData["RegistroSalvo"] = "Padrão do perfil atualizado nesta unidade.";
        return RedirectToPage(new { unidade, perfil });
    }

    public async Task<IActionResult> OnPostRevisarAsync(Guid unidade, string perfil, CancellationToken ct)
    {
        await LoadAsync(unidade, null, perfil, ct);
        if (!MayEditProfile) throw new AccessDenied();
        if (!ModelState.IsValid || (Input.Permissions ?? []).Except(Options).Any()) return Fail("Confira as permissões selecionadas.");
        Reviewing = true;
        return Page();
    }

    private async Task LoadAsync(Guid? branch, Guid? person, string? role, CancellationToken ct)
    {
        Units = team.Units();
        if (person is Guid id) Member = await team.MemberAsync(id, ct);
        Unit = branch ?? Member?.Branch ?? team.CurrentBranch;
        if (Member is not null && Member.Branch != Unit) throw new MissingRecord();
        Options = team.PermissionsFor(Unit, individual: Member is not null);
        if (Member is null) Profile = await team.ProfileAsync(Unit, role ?? Roles.Technician, ct);
    }

    private IActionResult Fail(string message, int code = 400)
    {
        Error = message;
        Response.StatusCode = code;
        return Page();
    }
}
