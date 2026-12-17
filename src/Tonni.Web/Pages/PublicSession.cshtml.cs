using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Tonni.Application;
using Tonni.Modules;

namespace Tonni.Web.Pages;

[AllowAnonymous]
[Microsoft.AspNetCore.RateLimiting.EnableRateLimiting("publico-expansao")]
public sealed class PublicSessionModel(IServiceProvider services) : PageModel
{
    public string[] Parts { get; } = new string[5];
    public SessionMinutes? Record { get; private set; }
    public string? Notice { get; private set; }
    public async Task<IActionResult> OnGetAsync(bool buscar, CancellationToken ct)
    {
        if (services.GetService<Product>()?.Slug != "editais" || services.GetService<PublicProcurement>() is not { } portal)
            return NotFound();
        if (!buscar) return Page();
        for (var i=0;i<Parts.Length;i++)
            Parts[i] = Request.Query["parte"+(i+1)].ToString().Trim().ToUpperInvariant();
        try
        {
            Record = await portal.FindSessionAsync(Parts,ct);
            if (Record is null) Notice = "O SIASGnet não encontrou ata para o identificador informado. Confira as cinco partes.";
        }
        catch (InvalidData error) { Response.StatusCode = 400; Notice = error.Message; }
        catch (ExternalUnavailable error) { Response.StatusCode = 503; Notice = error.Message; }
        return Page();
    }
}
