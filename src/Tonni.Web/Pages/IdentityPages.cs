using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Tonni.Application;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Web.Pages;

public abstract class IdentityPage(ProductSession scope) : PageModel
{
    protected ProductSession Scope { get; } = scope;
    public Product Product => Scope.Product;
    public bool TwoFactorEnabled => Scope.TwoFactorEnabled;
    public string? Message { get; protected set; }
    protected string Origin => HttpContext.Connection.RemoteIpAddress?.ToString() ?? "indefinida";
    protected LocalSession? Session => LocalSession.From(HttpContext);
    protected string Home(string? target) => LocalAuthentication.Destination(Product, target);
    protected IActionResult Login(string? target = null) =>
        LocalRedirect(Product.Prefix + "/login" + (target is null ? "" : "?voltar=" + Uri.EscapeDataString(Home(target))));

    private string ChallengeName => "tonni-" + Product.Slug + ".desafio";
    protected string? PendingChallenge => Request.Cookies[ChallengeName];
    protected void SetChallenge(string token) => Response.Cookies.Append(ChallengeName, token, ChallengeOptions());
    protected void ClearChallenge() => Response.Cookies.Delete(ChallengeName, ChallengeOptions());
    private CookieOptions ChallengeOptions() => new()
    {
        Path = Product.Prefix + "/login", Secure = Request.IsHttps, HttpOnly = true, SameSite = SameSiteMode.Lax,
        MaxAge = TimeSpan.FromMinutes(5)
    };
}

[AllowAnonymous]
public sealed class LoginModel(ProductSession scope, LocalAuthentication auth) : IdentityPage(scope)
{
    public string Destination { get; private set; } = "";
    public IActionResult OnGet(string? voltar)
    {
        Destination = Home(voltar);
        return Session is null ? Page() : LocalRedirect(Destination);
    }

    public async Task<IActionResult> OnPostAsync(string? usuario, string? senha, string? voltar, CancellationToken ct)
    {
        Destination = Home(voltar);
        if (Session is not null) return LocalRedirect(Destination);
        var result = await auth.StartAsync(usuario, senha, Origin, Request.Headers.UserAgent.ToString(), ct);
        if (result?.Session is { } session)
        {
            await LocalCookieEvents.SignInAsync(HttpContext, Scope, session);
            return LocalRedirect(Destination);
        }
        if (result?.Challenge is { } token)
        {
            SetChallenge(token);
            return LocalRedirect(Product.Prefix + "/login/verificacao?voltar=" + Uri.EscapeDataString(Destination));
        }
        Message = "Acesso indisponível. Confira os dados ou tente novamente mais tarde.";
        return Page();
    }
}

[AllowAnonymous]
public sealed class SecondFactorModel(ProductSession scope, LocalAuthentication auth) : IdentityPage(scope)
{
    public string? SetupKey { get; private set; }
    public string[] RecoveryCodes { get; private set; } = [];
    public string Destination { get; private set; } = "";

    public async Task<IActionResult> OnGetAsync(string? voltar, CancellationToken ct)
    {
        if (!TwoFactorEnabled)
        {
            ClearChallenge();
            return Login(voltar);
        }
        if (PendingChallenge is null) return Login(voltar);
        Destination = Home(voltar);
        SetupKey = await auth.SetupKeyAsync(PendingChallenge, ct);
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(string? codigo, string? voltar, CancellationToken ct)
    {
        if (!TwoFactorEnabled)
        {
            ClearChallenge();
            return Login(voltar);
        }
        Destination = Home(voltar);
        var result = await auth.CompleteAsync(PendingChallenge, codigo, Origin, Request.Headers.UserAgent.ToString(), ct);
        if (result is null)
        {
            SetupKey = await auth.SetupKeyAsync(PendingChallenge, ct);
            Message = "Código indisponível. Confira o código atual ou volte para entrar novamente.";
            return Page();
        }
        ClearChallenge();
        await LocalCookieEvents.SignInAsync(HttpContext, Scope, result.Session);
        RecoveryCodes = result.RecoveryCodes;
        return RecoveryCodes.Length == 0 ? LocalRedirect(Destination) : Page();
    }
}

[AllowAnonymous]
public sealed class PasswordRecoveryModel(ProductSession scope, LocalAuthentication auth) : IdentityPage(scope)
{
    public string? Code { get; private set; }
    public bool Sent { get; private set; }
    public void OnGet(string? codigo) => Code = codigo is { Length: 64 } ? codigo : null;

    public async Task OnPostSolicitarAsync(string? usuario, CancellationToken ct)
    {
        await auth.RequestPasswordAsync(usuario, Origin, ct);
        Sent = true;
        Message = "Se a conta estiver habilitada, você receberá um link no e-mail confirmado.";
    }

    public async Task<IActionResult> OnPostRedefinirAsync(string? codigo, string? senha, string? confirmar, CancellationToken ct)
    {
        Code = codigo;
        Message = IdentitySecurity.ValidatePassword(senha, confirmar);
        if (Message is not null) return Page();
        if (!await auth.ResetAsync(codigo, senha!, Origin, ct))
        {
            Message = "Link indisponível. Solicite um novo link de recuperação.";
            return Page();
        }
        await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        return LocalRedirect(Product.Prefix + "/login?senhaAlterada=true");
    }
}

[AllowAnonymous]
public sealed class InvitationModel(ProductSession scope, LocalAuthentication auth) : IdentityPage(scope)
{
    public string? Code { get; private set; }
    public bool SignedIn => Session is not null;
    public ClimateOwnAccountInvitation? OwnAccount { get; private set; }
    public string InvitationUrl => Product.Prefix + "/ativar?codigo=" + Uri.EscapeDataString(Code ?? "");
    public async Task OnGetAsync(string? codigo, CancellationToken ct)
    {
        Code = codigo is { Length: 64 } ? codigo : null;
        OwnAccount = await auth.OwnAccountPreviewAsync(Code, ct);
        if (OwnAccount is not null)
        {
            Response.Headers.CacheControl = "no-store";
            Response.Headers["Referrer-Policy"] = "no-referrer";
        }
    }

    public async Task<IActionResult> OnPostAsync(string? codigo, string? usuario, string? nome, string? senha, string? confirmar,
        CancellationToken ct, bool autorizarAssistencia = false)
    {
        await OnGetAsync(codigo, ct);
        if (!SignedIn && (Message = IdentitySecurity.ValidatePassword(senha, confirmar)) is not null) return Page();
        if (!await auth.AcceptInviteAsync(codigo, Session, usuario, nome, senha, ct, autorizarAssistencia))
        {
            Message = "Convite indisponível. Confira os dados ou solicite um novo convite. Se você já tem conta, entre para aceitar.";
            return Page();
        }
        return SignedIn ? LocalRedirect(Product.Prefix + "/contexto") : Login(Product.Prefix + "/contexto");
    }
}

[AllowAnonymous]
public sealed class MyAccountModel(ProductSession scope, LocalAuthentication auth) : IdentityPage(scope)
{
    public bool HasMfa { get; private set; }
    public bool Refreshed { get; private set; }
    public IReadOnlyList<AccountSessionView> Sessions { get; private set; } = [];

    public async Task<IActionResult> OnGetAsync(CancellationToken ct) => Session is null ? Login(Product.Prefix + "/conta") : await LoadAsync(ct);

    public async Task<IActionResult> OnPostEncerrarAsync(Guid id, CancellationToken ct)
    {
        if (Session is not { } session) return Login(Product.Prefix + "/conta/seguranca");
        if (!await auth.RevokeOtherSessionAsync(session, id, ct)) return NotFound();
        TempData["SessaoEncerrada"] = "Sessão encerrada.";
        return LocalRedirect(Product.Prefix + "/conta/seguranca");
    }

    public async Task<IActionResult> OnPostAlterarAsync(string? atual, string? senha, string? confirmar, CancellationToken ct)
    {
        if (Session is not { } session) return Login(Product.Prefix + "/conta");
        Message = IdentitySecurity.ValidatePassword(senha, confirmar);
        if (Message is not null) return await LoadAsync(ct);
        if (!await auth.ChangeAsync(session, atual, senha!, Origin, ct))
        {
            Message = "Confira a senha atual ou tente novamente mais tarde.";
            return await LoadAsync(ct);
        }
        await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        return LocalRedirect(Product.Prefix + "/login?senhaAlterada=true");
    }

    public async Task<IActionResult> OnPostRenovarAsync(string? codigo, CancellationToken ct)
    {
        if (!TwoFactorEnabled) return NotFound();
        if (Session is not { } session) return Login(Product.Prefix + "/conta");
        Refreshed = await auth.RefreshMfaAsync(session, codigo, Origin, ct);
        Message = Refreshed ? "Verificação atualizada." : "Confira o código atual ou tente novamente mais tarde.";
        return await LoadAsync(ct);
    }

    public async Task<IActionResult> OnPostConfigurarAsync(string? atual, CancellationToken ct)
    {
        if (!TwoFactorEnabled) return NotFound();
        if (Session is not { } session) return Login(Product.Prefix + "/conta");
        var token = await auth.PrepareEnrollmentAsync(session, atual, Origin, ct);
        if (token is null)
        {
            Message = "Confira a senha atual e a configuração da conta.";
            return await LoadAsync(ct);
        }
        SetChallenge(token);
        return LocalRedirect(Product.Prefix + "/login/verificacao?voltar=" + Uri.EscapeDataString(Product.Prefix + "/conta"));
    }

    private async Task<IActionResult> LoadAsync(CancellationToken ct)
    {
        HasMfa = TwoFactorEnabled && await auth.HasMfaAsync(Session!.AccountId, ct);
        Sessions = await auth.GetSessionsAsync(Session!, ct);
        return Page();
    }
}
