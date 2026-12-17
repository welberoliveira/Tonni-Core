using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public abstract class WaterSupplyPageModel : RecordForm
{
    [BindProperty(SupportsGet = true, Name = "cliente")] public Guid? Client { get; set; }
    [BindProperty(SupportsGet = true, Name = "situacao")] public string? Status { get; set; }
    public int Index => Math.Clamp(PageNumber ?? 1, 1, 10000);
    public string Root => $"{Request.PathBase}/contratos";
    public string Link(string suffix = "", int? page = null, string? handler = null) => QueryHelpers.AddQueryString(Root + suffix,
        new Dictionary<string, string?> { ["q"] = Search, ["cliente"] = Client?.ToString("D"), ["situacao"] = Status,
            ["p"] = (page ?? Index) > 1 ? (page ?? Index).ToString(CultureInfo.InvariantCulture) : null, ["handler"] = handler });
}

public sealed class WaterSupplyDirectoryModel(WaterSupplyContracts contracts, WaterVessels vessels, WaterLoans loans, WaterSupplyBilling billing) : WaterSupplyPageModel
{
    [BindProperty(SupportsGet = true, Name = "pedidos")] public int? OrdersPage { get; set; }
    [BindProperty(SupportsGet = true, Name = "cobrancas")] public int? BillingPage { get; set; }
    [BindProperty(SupportsGet = true, Name = "orcamentos")] public int? QuotePage { get; set; }
    public int OrdersIndex => Math.Clamp(OrdersPage ?? 1, 1, 10000);
    public int BillingIndex => Math.Clamp(BillingPage ?? 1, 1, 10000);
    public int QuoteIndex => Math.Clamp(QuotePage ?? 1, 1, 10000);
    public Guid QuoteOperation { get; } = Guid.NewGuid();
    public DateOnly? QuoteThrough { get; private set; }
    public WaterSupplyQuotePage? Quotes { get; private set; }
    public WaterSupplyPage? Results { get; private set; }
    public WaterSupplyView? Detail { get; private set; }
    public WaterSupplyOrderPage? Orders { get; private set; }
    public WaterSupplyBillingPage? Billing { get; private set; }
    public WaterLoanView? Loan { get; private set; }
    public IReadOnlyList<VesselChoice> Clients { get; private set; } = [];
    public string? Reason { get; private set; }
    public string OrderPageLink(Guid id, int page) => QueryHelpers.AddQueryString(Link($"/{id:D}"), "pedidos", page.ToString(CultureInfo.InvariantCulture));
    public string BillingPageLink(Guid id, int page) => QueryHelpers.AddQueryString(Link($"/{id:D}"), "cobrancas", page.ToString(CultureInfo.InvariantCulture));
    public string QuoteLink(Guid id, int page) => QueryHelpers.AddQueryString(Link($"/{id:D}"), "orcamentos", page.ToString(CultureInfo.InvariantCulture)) + "#orcamentos";
    public string QuoteDocument(Guid id, Guid quote) => QueryHelpers.AddQueryString(Link($"/{id:D}", handler: "Orcamento"), "quote", quote.ToString("D"));

    public async Task OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        if (id.HasValue) await LoadAsync(id.Value, ct);
        else
        {
            Results = await contracts.ListAsync(Search, Client, Status, Index, ct);
            Clients = await vessels.ClientsAsync(ct);
        }
    }

    public Task<IActionResult> OnPostAtivarAsync([FromRoute] Guid id, int version, CancellationToken ct) =>
        ChangeAsync(id, () => contracts.PublishAsync(id, version, ct), "Contrato ativado.", ct);

    public Task<IActionResult> OnPostConfigurarCobrancaAsync([FromRoute] Guid id, int version, DateOnly from, bool automatic, CancellationToken ct) =>
        ChangeAsync(id, () => billing.ConfigureAsync(id, new(version, from, automatic), ct), "Configuração de faturamento salva.", ct);

    public Task<IActionResult> OnPostGerarCobrancaAsync([FromRoute] Guid id, DateOnly period, CancellationToken ct) =>
        ChangeAsync(id, () => billing.IssueAsync(id, period, ct), "Cobrança disponível em Contas a receber.", ct);

    public Task<IActionResult> OnPostEncerrarAsync([FromRoute] Guid id, int version, string? reason, CancellationToken ct)
    {
        Reason = reason;
        return ChangeAsync(id, () => contracts.CloseAsync(id, version, reason, ct), "Contrato encerrado.", ct);
    }

    public async Task<IActionResult> OnGetDocumentoAsync([FromRoute] Guid id, CancellationToken ct)
    {
        var file = await contracts.DocumentAsync(id, ct);
        Response.Headers.CacheControl = "no-store";
        return File(file.Content, "application/pdf", file.Name);
    }

    public Task<IActionResult> OnPostEmitirOrcamentoAsync([FromRoute] Guid id, Guid operation, int contractVersion,
        int settingsVersion, DateOnly? validThrough, CancellationToken ct)
    {
        QuoteThrough = validThrough;
        return ChangeAsync(id, () => contracts.IssueQuoteAsync(id, new(operation, contractVersion, settingsVersion, validThrough), ct),
            "Orçamento de fornecimento emitido.", ct, "#orcamentos");
    }

    public async Task<IActionResult> OnGetOrcamentoAsync([FromRoute] Guid id, Guid quote, CancellationToken ct)
    {
        var file = await contracts.QuoteDocumentAsync(id, quote, ct);
        Response.Headers.CacheControl = "no-store";
        return File(file.Content, "application/pdf", file.Name);
    }

    private async Task<IActionResult> ChangeAsync(Guid id, Func<Task> change, string message, CancellationToken ct, string anchor = "")
    {
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os dados informados.");
            await change();
            TempData["RegistroSalvo"] = message;
            return LocalRedirect(Link($"/{id:D}") + anchor);
        }
        catch (ConcurrentEdit error)
        {
            await LoadAsync(id, ct);
            return FormError(error.Message, StatusCodes.Status409Conflict);
        }
        catch (Tonni.Application.InvalidData error)
        {
            await LoadAsync(id, ct);
            return FormError(error.Message);
        }
    }

    private async Task LoadAsync(Guid id, CancellationToken ct)
    {
        Detail = await contracts.GetAsync(id, ct);
        Orders = await contracts.OrdersAsync(id, OrdersIndex, ct);
        Billing = await billing.GetAsync(id, BillingIndex, ct);
        Quotes = await contracts.QuotesAsync(id, QuoteIndex, ct);
        if (Detail.Item.LoanId is Guid loan) Loan = await loans.GetAsync(loan, ct);
    }
}
