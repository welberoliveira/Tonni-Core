using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class WorkshopCarrierDirectoryModel(WorkshopCarriers service) : PageModel
{
    [BindProperty(SupportsGet = true, Name = "q")] public string? Search { get; set; }
    [BindProperty(SupportsGet = true, Name = "situacao")] public string? Status { get; set; }
    [BindProperty(SupportsGet = true, Name = "p")] public int? ListPage { get; set; }
    public int PageNumber => Math.Clamp(ListPage ?? 1, 1, 10000);
    public bool Manage => service.Manage;
    public WorkshopCarrierRow? Detail { get; private set; }
    public WorkshopCarrierPage Listing { get; private set; } = new([], false);
    public string? Error { get; private set; }

    public string Link(string suffix = "", int? page = null) => Address(Request, suffix, Search, Status, page ?? ListPage);

    internal static string Address(HttpRequest request, string suffix, string? search, string? status, int? page) =>
        QueryHelpers.AddQueryString(request.PathBase + WorkshopCarriers.Path + suffix, new Dictionary<string, string?>
        {
            ["q"] = search, ["situacao"] = status, ["p"] = page is > 1 ? page.Value.ToString(CultureInfo.InvariantCulture) : null
        });

    public async Task OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        if (!ModelState.IsValid) throw new InvalidData("Confira os filtros de transportadoras.");
        if (id is Guid key) Detail = await service.GetAsync(key, ct);
        else Listing = await service.BrowseAsync(Search, Status, PageNumber, ct);
    }

    public async Task<IActionResult> OnPostSituacaoAsync([FromRoute] Guid id, int version, bool active, CancellationToken ct)
    {
        try
        {
            if (!ModelState.IsValid) throw new InvalidData("Confira a situação da transportadora.");
            await service.SetActiveAsync(id, version, active, ct);
            TempData["RegistroSalvo"] = active ? "Transportadora reativada." : "Transportadora inativada.";
            return LocalRedirect(Link($"/{id:D}"));
        }
        catch (InvalidData error) { return await RetryAsync(id, error.Message, 400, ct); }
        catch (ConcurrentEdit error) { return await RetryAsync(id, error.Message, 409, ct); }
    }

    private async Task<IActionResult> RetryAsync(Guid id, string message, int status, CancellationToken ct)
    {
        Detail = await service.GetAsync(id, ct);
        Error = message;
        Response.StatusCode = status;
        return Page();
    }
}
