using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class SolarCompanyRestoreModel(SolarCompanyLifecycle lifecycle, ProductSession product) : PageModel
{
    public IActionResult OnGet() => LocalRedirect(Request.PathBase + "/contexto");

    public async Task<IActionResult> OnPostAsync(Guid empresa, int versao, CancellationToken ct)
    {
        var branch = await lifecycle.RestoreAsync(empresa, versao, ct);
        Response.Cookies.Append(product.ContextCookie, $"{empresa}:{branch}", product.ContextCookieOptions(Request));
        TempData["RegistroSalvo"] = "A empresa foi reativada.";
        return LocalRedirect(Request.PathBase + "/contexto");
    }
}
