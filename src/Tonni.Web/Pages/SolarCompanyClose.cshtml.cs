using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class SolarCompanyCloseModel(SolarCompanyLifecycle lifecycle, ProductSession product) : RecordForm
{
    public SolarCompanyClosureView Company { get; private set; } = null!;
    [BindProperty] public int Version { get; set; }
    [BindProperty] public string? Confirmacao { get; set; }

    public async Task OnGetAsync(CancellationToken ct)
    {
        Company = await lifecycle.ReadAsync(ct);
        Version = Company.Version;
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        try
        {
            await lifecycle.CloseAsync(Version, Confirmacao, ct);
            Response.Cookies.Delete(product.ContextCookie, product.ContextCookieOptions(Request));
            TempData["RegistroSalvo"] = "O acesso a esta empresa foi suspenso.";
            return LocalRedirect(Request.PathBase + "/contexto");
        }
        catch (InvalidData error)
        {
            await OnGetAsync(ct);
            ModelState.Remove(nameof(Version));
            return FormError(error.Message);
        }
        catch (ConcurrentEdit error)
        {
            await OnGetAsync(ct);
            Confirmacao = null;
            ModelState.Clear();
            return FormError(error.Message, StatusCodes.Status409Conflict);
        }
    }
}
