using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class PestQuoteFormModel(PestCommercial commercial, PestPlaces places) : PestCommercialPageModel(commercial)
{
    protected override string Resource => "orcamentos";
    [BindProperty] public PestQuoteInput Input { get; set; } = new(Guid.Empty, Guid.Empty, null, null, null, null, null, null);
    public PestQuoteView? Detail { get; private set; }
    public PestOpportunityView? Source { get; private set; }
    public IReadOnlyList<PestChoice> Clients { get; private set; } = [];
    public IReadOnlyList<PestChoice> Sellers { get; private set; } = [];
    public IReadOnlyList<PestAddressOption> Addresses { get; private set; } = [];
    private Guid? SelectedAddress { get; set; }
    public string Back => Detail is { } detail ? Link($"/{detail.Record.Id:D}")
        : Source is { } source ? $"{Request.PathBase}/oportunidades/{source.Record.Id:D}" + (ReturnsToFunnel ? FilterQuery() : QueryString.Empty) : Link();
    public string FormAddress => Detail is { } detail ? Link($"/{detail.Record.Id:D}/editar") : Link("/novo");

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        await LoadAsync(id, ct);
        if (Detail is { Record.Status: not PestCommercial.Draft }) return LocalRedirect(Back);
        Input = Detail is not { } detail ? new(Guid.NewGuid(), Source?.Record.ClientUnitId ?? Guid.Empty, Source?.Record.Id, Source?.Record.Site,
            Source?.Record.Demand, "Única", null, null, SellerId: Source?.Record.SellerId, AddressId: SelectedAddress)
            : new(Guid.NewGuid(), detail.Record.ClientUnitId, detail.Record.OpportunityId, detail.Record.Site, detail.Record.Services,
                detail.Record.Frequency, detail.Record.Amount, detail.Record.ValidUntil, detail.Record.Version, detail.Record.SellerId, SelectedAddress,
                EstimatedCost: detail.Record.EstimatedCost);
        return Page();
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        await LoadAsync(id, ct);
        try
        {
            if (!ModelState.IsValid || Input.Opportunity != Source?.Record.Id)
                throw new Tonni.Application.InvalidData("Confira os campos e a origem do orçamento.");
            var saved = await Commercial.SaveQuoteAsync(id, Input, ct);
            TempData["RegistroSalvo"] = "Orçamento salvo.";
            if (!id.HasValue && Source is not null) return LocalRedirect(Back);
            return LocalRedirect(Link($"/{saved:D}"));
        }
        catch (ConcurrentEdit error) { return FormError(error.Message, 409); }
        catch (Tonni.Application.InvalidData error) { return FormError(error.Message); }
    }

    private async Task LoadAsync(Guid? id, CancellationToken ct)
    {
        Commercial.Require(true);
        if (id.HasValue) Detail = await Commercial.QuoteAsync(id.Value, ct);
        if ((Detail is null ? Opportunity : Detail.Record.OpportunityId) is Guid source) Source = await Commercial.OpportunityAsync(source, ct);
        Clients = await Commercial.ClientsAsync(ct);
        Sellers = Detail is { Record: var quote }
            ? await Commercial.SellersAsync(quote.SellerId, quote.SellerName, ct)
            : await Commercial.SellersAsync(Source?.Record.SellerId, Source?.Record.SellerName, ct);
        var place = Detail is not null ? Detail.Record.PlaceId : Source?.Record.PlaceId;
        SelectedAddress = (await places.ReadAsync(place, ct))?.AddressId;
        Addresses = await places.OptionsAsync(place, ct);
    }
}
