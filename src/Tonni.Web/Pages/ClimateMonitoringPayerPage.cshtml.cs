using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.RateLimiting;
using Tonni.Application;

namespace Tonni.Web.Pages;

[AllowAnonymous]
[EnableRateLimiting("portal-climatizacao")]
public sealed class ClimateMonitoringPayerPageModel(ClimateMonitoringBilling service) : PageModel
{
    public ClimateMonitoringBillingPortal Portal { get; private set; } = null!;
    public ClimateMonitoringPayment? Payment { get; private set; }
    public string? Error { get; private set; }
    public string Address => Request.PathBase + ClimateMonitoringBilling.PortalPath(Portal.Header.ClientId);
    public string Back => ClimateCustomerBrowserSession.Root(Request, Portal.Header.ClientId);

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid cliente, Guid? fatura, CancellationToken ct)
    {
        ClimateCustomerBrowserSession.Protect(Response);
        try
        {
            var token = ClimateCustomerBrowserSession.Read(Request);
            Portal = await service.PortalAsync(cliente, token, ct);
            if (fatura.HasValue) Payment = await service.PaymentAsync(cliente, token, fatura.Value, ct);
            return Page();
        }
        catch (AccessDenied) { return LocalRedirect(Request.PathBase + ClimateCustomerSpace.LoginPath(cliente)); }
        catch (MissingRecord) { return NotFound(); }
        catch (ExternalUnavailable error)
        {
            Error = error.Message;
            Response.StatusCode = 503;
            return Page();
        }
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] Guid cliente, Guid id, int version, string? decision, bool consent, CancellationToken ct)
    {
        ClimateCustomerBrowserSession.Protect(Response);
        try
        {
            if (!ModelState.IsValid) throw new InvalidData("Confira a proposta e a ação selecionada.");
            await service.RespondAsync(cliente, ClimateCustomerBrowserSession.Read(Request), id, version, decision, consent, ct);
            TempData["RegistroSalvo"] = "Decisão registrada.";
            return LocalRedirect(Request.PathBase + ClimateMonitoringBilling.PortalPath(cliente));
        }
        catch (AccessDenied) { return LocalRedirect(Request.PathBase + ClimateCustomerSpace.LoginPath(cliente)); }
        catch (MissingRecord) { return NotFound(); }
        catch (ConcurrentEdit error) { return await ErrorAsync(cliente, error.Message, 409, ct); }
        catch (InvalidData error) { return await ErrorAsync(cliente, error.Message, 400, ct); }
    }

    private async Task<IActionResult> ErrorAsync(Guid cliente, string message, int status, CancellationToken ct)
    {
        var page = await OnGetAsync(cliente, null, ct);
        if (page is not PageResult) return page;
        Error = message;
        Response.StatusCode = status;
        return Page();
    }
}
