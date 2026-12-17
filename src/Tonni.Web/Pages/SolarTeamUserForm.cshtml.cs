using Microsoft.AspNetCore.Mvc;
using Tonni.Application;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Web.Pages;

[RequestSizeLimit(1_200_000)]
public sealed class SolarTeamUserFormModel(TeamAdministration team, ProductSession session, FileVerification files) : RecordForm
{
    [BindProperty] public TeamInviteInput Input { get; set; } = new(null, Roles.Technician, [], Operation: Guid.NewGuid());
    [BindProperty] public SolarTeamProfile Profile { get; set; } = new(Address: new());
    [BindProperty] public bool Active { get; set; } = true;
    [BindProperty] public bool RemovePhoto { get; set; }
    [BindProperty] public IFormFile? Photo { get; set; }
    [BindProperty] public int Version { get; set; }
    [BindProperty(SupportsGet = true, Name = "voltarEquipe")] public string? ReturnToTeam { get; set; }

    public SolarTeamMember? Existing { get; private set; }
    public TeamUnit[] Units { get; private set; } = [];
    public bool ReadOnly => Existing?.Member.Account == team.CurrentUser;
    public string Back => TeamUserRoutes.SafeReturn(Request, Url, ReturnToTeam) ?? Request.PathBase + "/equipe";

    public async Task OnGetAsync([FromRoute] Guid? id, Guid? unidade, CancellationToken ct)
    {
        await LoadAsync(id, ct);
        if (Existing is { } row)
        {
            var member = row.Member;
            Input = new(member.Email, member.Role, member.Permissions, [member.Branch], member.Name);
            Profile = row.Profile with { Address = row.Profile.Address ?? new() };
            Active = member.Active;
            Version = member.Version;
        }
        else
        {
            var branch = unidade ?? team.CurrentBranch;
            var selected = await team.ProfileAsync(branch, Roles.Technician, ct);
            Input = Input with { Branches = [branch], Permissions = selected.Permissions };
        }
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        await LoadAsync(id, ct);
        if (!ModelState.IsValid) { ClearPostedCpf(); return FormError("Confira os dados da ficha e do acesso."); }
        await using var data = Photo?.OpenReadStream();
        var upload = data is null ? null : new Upload(Photo!.FileName, data, Photo.Length);
        try
        {
            if (id is Guid member)
            {
                await team.UpdateSolarMemberAsync(member,
                    new(Input.Name, new(Input.Role, Input.Permissions, Active, Version, Input.Message), Profile, RemovePhoto),
                    upload, files, ct);
                TempData["RegistroSalvo"] = "Ficha e acesso da filial atualizados.";
                return LocalRedirect(Back);
            }
            var origin = session.PublicOrigin ?? throw new InvalidOperationException("Configure a origem pública dos convites.");
            await team.InviteSolarAsync(new(Input with { Branches = Input.Branches ?? [] }, Profile, Active),
                origin + Request.PathBase + "/ativar", upload, files, ct);
            TempData["RegistroSalvo"] = "Ficha cadastrada. Convite incluído na fila de e-mail.";
            return RedirectToPage("/Team", new { aba = "convites", q = Input.Email });
        }
        catch (InvalidData error)
        {
            ClearPostedCpf();
            return FormError(error.Message);
        }
        catch (ConcurrentEdit error)
        {
            ClearPostedCpf();
            return FormError(error.Message, 409);
        }
    }

    private void ClearPostedCpf()
    {
        Profile = Profile with { Cpf = null };
        ModelState.Remove("Profile.Cpf");
    }

    private async Task LoadAsync(Guid? id, CancellationToken ct)
    {
        if (!team.HasSolarTeam) throw new MissingRecord();
        Units = team.Units();
        Existing = id is Guid member ? await team.SolarMemberAsync(member, ct) : null;
    }
}
