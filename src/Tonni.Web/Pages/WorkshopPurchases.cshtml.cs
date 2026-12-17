using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class WorkshopPurchasesModel(WorkshopPurchasing service, WorkshopPayables payables, WorkshopInboundInvoices inbound) : PageModel
{
    [BindProperty(SupportsGet = true, Name = "q")] public string? Search { get; set; }
    [BindProperty(SupportsGet = true, Name = "situacao")] public string? Status { get; set; }
    [BindProperty(SupportsGet = true, Name = "fornecedor")] public Guid? Supplier { get; set; }
    [BindProperty(SupportsGet = true, Name = "inicio")] public DateOnly? From { get; set; }
    [BindProperty(SupportsGet = true, Name = "fim")] public DateOnly? To { get; set; }
    [BindProperty(SupportsGet = true, Name = "p")] public int? ListPage { get; set; }
    public int PageNumber => Math.Clamp(ListPage ?? 1, 1, 10000);
    public const int PageSize = 25;
    public bool ShowFinance => service.ShowFinance;
    public bool MayManage => service.MayManage;
    public bool Open => Detail?.Header.Status is WorkshopPurchasing.Pending or WorkshopPurchasing.Partial;
    public IReadOnlyList<WorkshopPurchaseRow> Rows { get; private set; } = [];
    public WorkshopPurchaseDetail? Detail { get; private set; }
    public Guid? PayableId { get; private set; }
    public IReadOnlyList<WorkshopInboundInvoiceRow> Invoices { get; private set; } = [];
    public string? Error { get; private set; }

    public static string Address(HttpRequest request, string suffix, string? search = null, string? status = null, Guid? supplier = null,
        DateOnly? from = null, DateOnly? to = null, int? page = null)
        => QueryHelpers.AddQueryString($"{request.PathBase}/compras{suffix}", new Dictionary<string,string?>
        {
            ["q"] = search, ["situacao"] = status, ["fornecedor"] = supplier?.ToString("D"),
            ["inicio"] = from?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), ["fim"] = to?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            ["p"] = page is > 1 ? page.Value.ToString(CultureInfo.InvariantCulture) : null
        });

    public string Link(string suffix = "", int? page = null) => Address(Request, suffix, Search, Status, Supplier, From, To, page ?? ListPage);

    public async Task OnGetAsync(Guid? id, CancellationToken ct)
    {
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os filtros de compras.");
        if (id.HasValue)
        {
            Detail = await service.GetAsync(id.Value, ct);
            if (ShowFinance) PayableId = await payables.FindPurchasePayableAsync(id.Value, ct);
            if (inbound.CanManage) Invoices = await inbound.ForPurchaseAsync(id.Value, ct);
        }
        else Rows = await service.ListAsync(Search, Status, Supplier, From, To, PageNumber, PageSize, ct);
    }

    public async Task<IActionResult> OnPostCancelarAsync(Guid id, int version, string? reason, CancellationToken ct)
    {
        try
        {
            await service.CancelAsync(id, version, reason, ct);
            TempData["RegistroSalvo"] = "Saldo pendente da compra cancelado.";
            return LocalRedirect(Link($"/{id:D}"));
        }
        catch (Tonni.Application.InvalidData error) { return await RetryAsync(id, error.Message, 400, ct); }
        catch (ConcurrentEdit error) { return await RetryAsync(id, error.Message, 409, ct); }
    }

    private async Task<IActionResult> RetryAsync(Guid id, string message, int status, CancellationToken ct)
    {
        Detail = await service.GetAsync(id, ct);
        if (inbound.CanManage) Invoices = await inbound.ForPurchaseAsync(id, ct);
        Error = message;
        Response.StatusCode = status;
        return Page();
    }
}
