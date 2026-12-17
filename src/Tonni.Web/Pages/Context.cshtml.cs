using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class ContextModel(Access access, ProductSession product, LocalAuthentication authentication, SolarCompanyLifecycle lifecycle) : PageModel
{
    public Access Access => access;
    public IReadOnlyList<SolarCompanyClosureView> Suspended { get; private set; } = [];
    public bool CanRestore(SolarCompanyClosureView row) => lifecycle.CanRestore(row);

    public async Task<IActionResult> OnGetAsync(string? codigo, CancellationToken ct)
    {
        if (!string.IsNullOrWhiteSpace(codigo))
            return LocalRedirect(product.Product.Prefix + "/ativar?codigo=" + Uri.EscapeDataString(codigo));
        Suspended = await lifecycle.ListSuspendedAsync(ct);
        return Page();
    }

    public IActionResult OnPostSelecionar(Guid empresa, Guid filial)
    {
        if (!access.Units.Any(unit => unit.Active && unit.CompanyId == empresa && unit.BranchId == filial)) throw new AccessDenied();
        WriteCookie(empresa, filial);
        return LocalRedirect(product.Product.Prefix + "/");
    }

    public async Task<IActionResult> OnPostSairAsync(CancellationToken ct)
    {
        if (LocalSession.From(HttpContext) is { } session) await authentication.RevokeAsync(session, ct);
        ClearCookie();
        await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        return LocalRedirect(product.Product.Prefix + "/login");
    }

    private void ClearCookie() => Response.Cookies.Delete(product.ContextCookie, product.ContextCookieOptions(Request));
    private void WriteCookie(Guid company, Guid branch) =>
        Response.Cookies.Append(product.ContextCookie, $"{company}:{branch}", product.ContextCookieOptions(Request));
}
