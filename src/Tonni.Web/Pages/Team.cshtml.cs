using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class TeamModel(TeamAdministration team) : PageModel
{
    public TeamUnit[] Units { get; private set; } = [];
    public IReadOnlyList<TeamMember> Members { get; private set; } = [];
    public IReadOnlyList<TeamInvite> Invitations { get; private set; } = [];
    public Guid CurrentUser => team.CurrentUser;
    public bool CanRevokeBatch => team.CanRevokeBatch;
    public bool HasSecurityTechnicians => team.HasSecurityTechnicians;
    public bool HasSolarTeam => team.HasSolarTeam;
    public bool HasModels => team.HasAccessModels;
    public bool HasWorkshopEmployees => team.HasWorkshopEmployees;
    public Guid CurrentBranch => team.CurrentBranch;
    public bool MayInvite => team.MayManageUsers(Unit);
    public bool MayManage(TeamMember member) => team.MayManageMember(member);
    public bool MayRevoke(TeamInvite invite) => team.MayRevokeInvite(invite);
    public bool ShowUsers => team.HasUserDirectory && !Invites;
    public bool ShowClimateUsers => team.IsClimate && !Invites;
    public bool ShowWaterUsers => team.HasWaterUsers && !Invites;
    public bool PreserveGrantFilter => HasModels || ShowWaterUsers;
    public WaterUserDirectory? WaterUsers { get; private set; }
    public ClimateTeamDirectory? ClimateUsers { get; private set; }
    [BindProperty(SupportsGet = true, Name = "login")] public string? UserLogin { get; set; }
    [BindProperty(SupportsGet = true, Name = "nome")] public string? UserName { get; set; }
    [BindProperty(SupportsGet = true, Name = "empregador")] public string? UserEmployer { get; set; }
    [BindProperty(SupportsGet = true, Name = "ordem")] public string? UserOrder { get; set; }
    [BindProperty(SupportsGet = true, Name = "linhas")] public int? UserLineLimit { get; set; }
    public SstDirectoryPage<SstUserDirectoryFilter, SstUserDirectoryRow>? Users { get; private set; }
    public Guid? Unit { get; private set; }
    public string? Search { get; private set; }
    public string? Role { get; private set; }
    public string? Status { get; private set; }
    public bool Invites { get; private set; }
    public int Number { get; private set; }
    public bool HasNext { get; private set; }
    public string? Error { get; private set; }
    private const int Size = 25;

    public string UserListUrl(int? page = null, string? order = null, string? state = null) => Url.Page("/Team", new
    {
        aba = "vinculos", unidade = Unit, q = Search, perfil = Role, situacao = state ?? Status, p = page ?? Number,
        login = UserLogin, nome = UserName, empregador = UserEmployer, ordem = order ?? UserOrder, linhas = UserLineLimit
    })!;

    public string CurrentListUrl(int? page = null) => Invites
        ? Url.Page("/Team", new { aba = "convites", unidade = Unit, q = Search, situacao = Status, p = page ?? Number })!
        : UserListUrl(page);

    public string UserSortUrl(string column) => UserListUrl(1, (UserOrder ?? "nome") == column ? "-" + column : column);
    public string UserSortDirection(string column) => (UserOrder ?? "nome") == column ? "ascending"
        : UserOrder == "-" + column ? "descending" : "none";
    public string SolarEditUrl(Guid id) => QueryHelpers.AddQueryString($"{Request.PathBase}{TeamAdministration.SolarTeamPath}/{id:D}/editar", "voltarEquipe", UserListUrl());

    public string InviteUrl => HasSolarTeam ? QueryHelpers.AddQueryString($"{Request.PathBase}{TeamAdministration.SolarTeamPath}/novo",
        new Dictionary<string, string?> { ["unidade"] = Unit?.ToString("D"), ["voltarEquipe"] = UserListUrl() })
        : ShowUsers || HasModels || team.HasWaterUsers ? QueryHelpers.AddQueryString($"{Request.PathBase}/equipe/convites/novo",
        new Dictionary<string, string?> { ["unidade"] = Unit?.ToString("D"), ["voltarEquipe"] = CurrentListUrl() })
        : $"{Request.PathBase}/equipe/convites/novo";

    public async Task OnGetAsync(string? aba, Guid? unidade, string? q, string? perfil, string? situacao, int? p, CancellationToken ct)
    {
        Units = team.Units();
        Invites = aba == "convites";
        Unit = unidade;
        Search = q;
        Role = perfil;
        Status = situacao;
        Number = Math.Clamp(p ?? 1, 1, 10000);
        var offset = (Number - 1) * Size;
        if (Invites)
        {
            var rows = await team.InvitesAsync(Unit, Search, Status, offset, Size + 1, ct);
            HasNext = rows.Count > Size;
            Invitations = rows.Take(Size).ToArray();
        }
        else
        {
            var active = Status switch { "Ativo" => true, "Inativo" => (bool?)false, null or "" => null, _ => throw new Tonni.Application.InvalidData("Selecione uma situação de vínculo.") };
            if (ShowUsers)
            {
                try
                {
                    if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os filtros de usuários.");
                    Users = await team.SstUsersAsync(new(Unit, Search, UserLogin, UserName, UserEmployer, Role, active, UserOrder,
                        Number, UserLineLimit), ct);
                    Number = Users.Page;
                }
                catch (Tonni.Application.InvalidData error)
                {
                    Error = error.Message;
                    Response.StatusCode = StatusCodes.Status400BadRequest;
                }
            }
            else if (ShowClimateUsers)
            {
                Response.Headers.CacheControl = "no-store";
                if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os filtros dos vínculos.");
                var result = await team.ClimateUsersAsync(Unit, Search, Role, active, Number, UserLineLimit, ct);
                ClimateUsers = result;
                Members = result.Rows;
                Number = result.Page;
                HasNext = result.More;
            }
            else if (ShowWaterUsers)
            {
                Response.Headers.CacheControl = "no-store";
                if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os filtros dos usuários.");
                var result = await team.WaterUsersAsync(Unit, Search, Role, active, Number, Size, ct, UserLogin);
                WaterUsers = result;
                Members = result.Rows;
                Number = result.Page;
                HasNext = result.More;
            }
            else
            {
                var rows = await team.MembersAsync(Unit, Search, Role, active, offset, Size + 1, ct, UserLogin);
                HasNext = rows.Count > Size;
                Members = rows.Take(Size).ToArray();
            }
        }
    }

    public async Task<IActionResult> OnPostRevogarAsync(Guid id, Guid? unidade, string? q, string? situacao, int? p, CancellationToken ct)
    {
        await team.RevokeAsync(id, ct);
        TempData["RegistroSalvo"] = "Convite revogado.";
        return RedirectToPage(new { aba = "convites", unidade, q, situacao, p });
    }

    public async Task<IActionResult> OnPostRevogarSelecionadosAsync(Guid[] selected, Guid? unidade, string? q, string? situacao, int? p, CancellationToken ct)
    {
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira a seleção de convites.");
            var count = await team.RevokeBatchAsync(selected, ct);
            TempData["RegistroSalvo"] = count switch
            {
                0 => "Os convites selecionados já estavam revogados.",
                1 => "Um convite revogado.",
                _ => $"{count} convites revogados."
            };
            return RedirectToPage(new { aba = "convites", unidade, q, situacao, p });
        }
        catch (Tonni.Application.InvalidData error)
        {
            await OnGetAsync("convites", unidade, q, null, situacao, p, ct);
            Error = error.Message;
            Response.StatusCode = 400;
            return Page();
        }
    }

    public static string InviteStatus(TeamInvite row) => row.Accepted.HasValue ? "Aceito" : row.Revoked.HasValue ? "Revogado"
        : row.Expires <= DateTimeOffset.UtcNow ? "Expirado" : "Pendente";

    public string UnitNames(IEnumerable<Guid> ids) => string.Join(", ", Units.Where(unit => ids.Contains(unit.Id)).Select(unit => unit.Name));
}
