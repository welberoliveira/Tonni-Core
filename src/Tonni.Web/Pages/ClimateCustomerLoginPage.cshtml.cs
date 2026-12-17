using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.RateLimiting;
using Tonni.Application;

namespace Tonni.Web.Pages;

[AllowAnonymous]
[EnableRateLimiting("espaco-cliente-entrada")]
public sealed class ClimateCustomerLoginPageModel(ClimateCustomerSpace space, ProductSession session) : PageModel
{
    [BindProperty] public string? Email { get; set; }
    public Guid Client { get; private set; }
    public bool Requested { get; private set; }
    public bool InvalidCode { get; private set; }
    public string Address => Request.PathBase + ClimateCustomerSpace.LoginPath(Client);

    public void OnGet([FromRoute] Guid cliente) => Prepare(cliente);

    public async Task<IActionResult> OnPostSolicitarAsync([FromRoute] Guid cliente, CancellationToken ct)
    {
        Prepare(cliente);
        await space.RequestLoginAsync(cliente, Email, session.PublicOrigin, ct);
        Requested = true;
        return Page();
    }

    public async Task<IActionResult> OnPostEntrarAsync([FromRoute] Guid cliente, string? codigo, CancellationToken ct)
    {
        Prepare(cliente);
        var result = await space.SignInAsync(cliente, codigo?.Trim(), ClimateCustomerBrowserSession.Read(Request), ct);
        if (result is not null)
        {
            ClimateCustomerBrowserSession.Set(HttpContext, cliente, result);
            return LocalRedirect(ClimateCustomerBrowserSession.Root(Request, cliente));
        }
        InvalidCode = true;
        Response.StatusCode = StatusCodes.Status400BadRequest;
        return Page();
    }

    private void Prepare(Guid cliente)
    {
        Client = cliente;
        ClimateCustomerBrowserSession.Protect(Response);
    }
}
