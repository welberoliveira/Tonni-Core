using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Tonni.Web.Pages;

[AllowAnonymous]
public sealed class EmailChangeModel(ProductSession scope, LocalAuthentication authentication) : IdentityPage(scope)
{
    public string? Code { get; private set; }
    public bool Sent { get; private set; }
    public bool VerifyCurrent { get; private set; }
    private string ChangeAddress => Product.Prefix + "/conta/email" + (VerifyCurrent ? "?verificar=true" : "");
    public bool Confirm => string.Equals(Request.Path.Value?.TrimEnd('/'), "/confirmar-email", StringComparison.OrdinalIgnoreCase);
    private string ConfirmAddress(string? code) => Product.Prefix + "/confirmar-email?codigo=" + Uri.EscapeDataString(code ?? "");

    public IActionResult OnGet(string? codigo, bool verificar)
    {
        VerifyCurrent = verificar && Product.Slug == "seguranca" && !Confirm;
        Code = codigo is { Length: 64 } && codigo.All(Uri.IsHexDigit) ? codigo : null;
        return Session is not null ? Page() : Login(Confirm ? ConfirmAddress(Code) : ChangeAddress);
    }

    public async Task<IActionResult> OnPostSolicitarAsync(string? email, string? senhaAtual, bool verificar, CancellationToken ct)
    {
        if (Confirm) return NotFound();
        VerifyCurrent = verificar && Product.Slug == "seguranca";
        if (Session is not { } session) return Login(ChangeAddress);
        Sent = await authentication.RequestEmailChangeAsync(session, email, senhaAtual, Origin, ct, VerifyCurrent);
        Message = Sent ? (VerifyCurrent ? "O link de confirmação foi solicitado. Ele vale por 30 minutos."
            : "Enviamos um link de confirmação ao novo endereço. O link vale por 30 minutos.")
            : VerifyCurrent ? "Confira a senha atual e a situação do e-mail no seu perfil."
            : "Confira o endereço e a senha atual ou tente novamente mais tarde.";
        return Page();
    }

    public async Task<IActionResult> OnPostConfirmarAsync(string? codigo, CancellationToken ct)
    {
        if (!Confirm) return NotFound();
        if (Session is not { } session) return Login(ConfirmAddress(codigo));
        if (!await authentication.ConfirmEmailChangeAsync(session, codigo, Origin, ct))
        {
            Message = "O link está indisponível. Solicite uma nova alteração.";
            return Page();
        }
        await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        TempData["EmailAlterado"] = "E-mail confirmado. Entre novamente para continuar.";
        return LocalRedirect(Product.Prefix + "/login");
    }
}
