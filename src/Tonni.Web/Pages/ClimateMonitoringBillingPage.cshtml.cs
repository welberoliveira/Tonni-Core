using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class ClimateMonitoringBillingPageModel(ClimateMonitoringBilling service, Access access) : PageModel
{
    public bool MayManage => service.MayManage;
    public bool MayCreateOwnAccount => ClimateOwnAccounts.CanManage(access.Unit);
    public string Base => Request.PathBase + ClimateMonitoringBilling.Path;
    public ClimateMonitoringBillingDetail? Detail { get; private set; }
    public ClimateMonitoringBillingPage? Directory { get; private set; }
    public string? Search { get; private set; }
    public string? Error { get; private set; }
    public string PageLink(int page) => QueryHelpers.AddQueryString(Base, new Dictionary<string, string?>
        { ["q"] = Search, ["pagina"] = page.ToString() });

    public async Task OnGetAsync(Guid? id, string? q, int? pagina, CancellationToken ct)
    {
        Search = q;
        if (id.HasValue) Detail = await service.DetailAsync(id.Value, ct);
        else Directory = await service.ListAsync(q, pagina ?? 1, ct);
    }

    public async Task<IActionResult> OnPostEncerrarAsync(Guid id, int version, CancellationToken ct)
    {
        try
        {
            if (!ModelState.IsValid) throw new InvalidData("Confira a versão da cobrança.");
            await service.CloseAsync(id, version, ct);
            TempData["RegistroSalvo"] = "Cobrança encerrada para competências futuras.";
            return LocalRedirect($"{Base}/{id:D}");
        }
        catch (ConcurrentEdit error)
        {
            Detail = await service.DetailAsync(id, ct);
            Error = error.Message;
            Response.StatusCode = 409;
            return Page();
        }
        catch (InvalidData error)
        {
            Detail = await service.DetailAsync(id, ct);
            Error = error.Message;
            Response.StatusCode = 400;
            return Page();
        }
    }
}
