using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class WorkshopInboundInvoiceDirectoryModel(WorkshopInboundInvoices service) : PageModel
{
    [BindProperty(SupportsGet = true, Name = "q")] public string? Search { get; set; }
    [BindProperty(SupportsGet = true, Name = "situacao")] public string? Status { get; set; }
    [BindProperty(SupportsGet = true, Name = "ambiente")] public string? Environment { get; set; }
    [BindProperty(SupportsGet = true, Name = "inicio")] public DateOnly? From { get; set; }
    [BindProperty(SupportsGet = true, Name = "fim")] public DateOnly? To { get; set; }
    [BindProperty(SupportsGet = true, Name = "p")] public int? ListPage { get; set; }
    public int PageNumber => Math.Clamp(ListPage ?? 1, 1, 10000);
    public WorkshopInboundInvoicePage Listing { get; private set; } = new([], false);
    public WorkshopInboundInvoiceDetail? Detail { get; private set; }
    public string? Error { get; private set; }

    public string Link(string suffix = "", int? page = null) => Address(Request, suffix, Search, Status, Environment, From, To, page ?? ListPage);

    internal static string Address(HttpRequest request, string suffix, string? search, string? status, string? environment,
        DateOnly? from, DateOnly? to, int? page) => QueryHelpers.AddQueryString(request.PathBase + WorkshopInboundInvoices.Path + suffix,
        new Dictionary<string, string?>
        {
            ["q"] = search, ["situacao"] = status, ["ambiente"] = environment,
            ["inicio"] = from?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), ["fim"] = to?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            ["p"] = page is > 1 ? page.Value.ToString(CultureInfo.InvariantCulture) : null
        });

    public async Task OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        if (!ModelState.IsValid) throw new InvalidData("Confira os filtros da carteira.");
        if (id.HasValue) Detail = await service.GetAsync(id.Value, ct);
        else Listing = await service.BrowseAsync(Search, Status, Environment, null, From, To, PageNumber, ct);
    }

    public async Task<IActionResult> OnGetXmlAsync([FromRoute] Guid id, CancellationToken ct) =>
        File(await service.DownloadAsync(id, ct), "application/xml", "nfe-recebida.xml");

    public async Task<IActionResult> OnPostSituacaoAsync([FromRoute] Guid id, int version, bool archived, CancellationToken ct)
    {
        try
        {
            if (!ModelState.IsValid) throw new InvalidData("Confira a situação da importação.");
            await service.SetArchivedAsync(id, version, archived, ct);
            TempData["RegistroSalvo"] = archived ? "Importação arquivada." : "Importação restaurada.";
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
