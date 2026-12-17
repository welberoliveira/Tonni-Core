using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class RentalCatalogInboxModel(RentalPublicCatalog catalog, RentalQuotes quotes) : RecordForm
{
    [BindProperty(SupportsGet = true, Name = "situacao")] public string? State { get; set; }
    [BindProperty] public Guid Client { get; set; }
    [BindProperty] public int Version { get; set; }
    [BindProperty] public string? PricingProof { get; set; }
    [BindProperty] public string? Reason { get; set; }
    public RentalCatalogRequestPage Requests { get; private set; } = new([], 1, false);
    public RentalCatalogRequestDetail? Detail { get; private set; }
    public RentalQuotePreview? Preview { get; private set; }
    public IReadOnlyList<ClientOption> Clients { get; private set; } = [];
    public string Base => $"{Request.PathBase}{RentalPublicCatalog.Path}/solicitacoes";
    public string Back { get; private set; } = "";
    public bool CanAddClient => quotes.ClientsPermission;
    public string List(int page) => QueryHelpers.AddQueryString(Base, new Dictionary<string, string?>
    { ["q"] = Search, ["situacao"] = State, ["p"] = page > 1 ? page.ToString() : null });
    public string Open(Guid id) => QueryHelpers.AddQueryString($"{Base}/{id:D}", "voltar", Detail is not null ? Back : List(Requests.Page));
    public string QuoteLink(Guid quote) => QueryHelpers.AddQueryString($"{Request.PathBase}/orcamentos/{quote:D}", "voltar", Open(Detail!.Row.Id));
    public string NewClient(Guid request) => QueryHelpers.AddQueryString($"{Request.PathBase}/clientes/novo", new Dictionary<string, string?>
    { ["pedidoLocacao"] = request.ToString("D"), ["voltar"] = Open(request) });

    private async Task LoadAsync(Guid id, string? voltar, CancellationToken ct)
    {
        Detail = await catalog.ReadRequestAsync(id, ct);
        Back = LocalReturn(voltar, RentalPublicCatalog.Path + "/solicitacoes", "/orcamentos") ?? Base;
        if (Detail.Decided is null) Clients = await catalog.ClientsAsync(ct);
    }

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, string? voltar, CancellationToken ct)
    {
        try
        {
            if (!ModelState.IsValid) throw new InvalidData("Confira os filtros da fila.");
            if (id.HasValue)
            {
                await LoadAsync(id.Value, voltar, ct);
                if (Detail?.Client is Guid linked && Clients.Any(client => client.LocalId == linked)) Client = linked;
            }
            else Requests = await catalog.ListRequestsAsync(Search, State, PageNumber ?? 1, ct);
            return Page();
        }
        catch (InvalidData error) { return FormError(error.Message); }
    }

    public async Task<IActionResult> OnPostPreviaAsync([FromRoute] Guid id, string? voltar, CancellationToken ct)
    {
        await LoadAsync(id, voltar, ct);
        try
        {
            if (!ModelState.IsValid || Client == Guid.Empty) throw new InvalidData("Selecione um cliente ativo da filial.");
            Preview = await catalog.PreviewPreparationAsync(id, new(Client, Version), ct);
            PricingProof = Preview.PricingProof;
            ModelState.Remove(nameof(PricingProof));
            return Page();
        }
        catch (InvalidData error) { return FormError(error.Message); }
        catch (ConcurrentEdit error) { return FormError(error.Message, 409); }
    }

    public async Task<IActionResult> OnPostOrcarAsync([FromRoute] Guid id, string? voltar, CancellationToken ct)
    {
        await LoadAsync(id, voltar, ct);
        try
        {
            if (!ModelState.IsValid || Client == Guid.Empty) throw new InvalidData("Selecione um cliente ativo da filial.");
            var quote = await catalog.GenerateQuoteAsync(id, new(Client, Version, PricingProof), ct);
            TempData["RegistroSalvo"] = "Rascunho de orçamento gerado a partir do catálogo.";
            return LocalRedirect(QuoteLink(quote));
        }
        catch (InvalidData error) { return FormError(error.Message); }
        catch (ConcurrentEdit error) { return FormError(error.Message, 409); }
    }

    public async Task<IActionResult> OnPostRecusarAsync([FromRoute] Guid id, string? voltar, CancellationToken ct)
    {
        await LoadAsync(id, voltar, ct);
        try
        {
            if (!ModelState.IsValid) throw new InvalidData("Confira a versão da solicitação.");
            await catalog.RejectAsync(id, Version, Reason, ct);
            TempData["RegistroSalvo"] = "Solicitação recusada.";
            return LocalRedirect(Open(id));
        }
        catch (InvalidData error) { return FormError(error.Message); }
        catch (ConcurrentEdit error) { return FormError(error.Message, 409); }
    }
}
