using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class SecurityContractFormModel(SecurityContracts contracts) : SecurityContractPageModel
{
    [BindProperty(SupportsGet = true, Name = "orcamento")] public Guid? QuoteOrigin { get; set; }
    [BindProperty(SupportsGet = true, Name = "origem")] public Guid? SiteOrigin { get; set; }
    [BindProperty] public SecurityContractInput Input { get; set; } =
        new(Guid.Empty, Guid.Empty, Guid.Empty, null, null, null, 1, SecurityQuotes.Today, null);
    public SecurityContractDetail? Detail { get; private set; }
    public SecurityContractSource? Source { get; private set; }
    public SecurityContractSite? Unit { get; private set; }
    public IReadOnlyList<SecurityContractSite> Sites { get; private set; } = [];
    public bool FixedSite => Detail is not null || Source is not null || Unit is not null;
    public string? Client => Detail?.Contract.Client ?? Source?.Client ?? Unit?.Client;
    public string? Site => Detail?.Contract.Site ?? Source?.Site ?? Unit?.Name;
    public string FormAddress => Link(Detail is { } row ? $"/{row.Contract.Id:D}/editar" : "/novo", quote: QuoteOrigin, sourceSite: SiteOrigin);
    public string Back => Detail is { } row ? Link($"/{row.Contract.Id:D}")
        : Source is { } quote ? $"{Request.PathBase}/orcamentos/{quote.Id:D}"
        : Unit is { } unit ? $"{Request.PathBase}/unidades?id={unit.Id:D}" : Link();

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira a origem do contrato.");
        await LoadAsync(id, ct);
        if (Source?.ContractId is Guid saved) return LocalRedirect(Link($"/{saved:D}"));
        if (Detail is { } detail)
        {
            var contract = detail.Contract;
            if (contract.State != SecurityContracts.Draft) return LocalRedirect(Back);
            Input = new(Guid.NewGuid(), contract.ClientUnitId, contract.SiteId, detail.QuoteId, contract.Service,
                detail.Coverage, contract.Months, contract.StartsOn, contract.EndsOn, contract.Version);
        }
        else Input = Input with { Operation = Guid.NewGuid(), ClientUnitId = Source?.ClientUnitId ?? Unit?.ClientUnitId ?? Guid.Empty,
            SiteId = Source?.SiteId ?? Unit?.Id ?? Guid.Empty, QuoteId = Source?.Id, Service = Source?.Service };
        return Page();
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        await LoadAsync(id, ct);
        try
        {
            if (!ModelState.IsValid || !id.HasValue && (Input.QuoteId != Source?.Id
                || Source is not null && (Source.SiteId != Input.SiteId || Source.ClientUnitId != Input.ClientUnitId)
                || Unit is not null && (Unit.Id != Input.SiteId || Unit.ClientUnitId != Input.ClientUnitId)))
                throw new Tonni.Application.InvalidData("Confira a unidade, o cliente e a origem do contrato.");
            var saved = await contracts.SaveAsync(id, Input, ct);
            TempData["RegistroSalvo"] = "Contrato salvo.";
            return LocalRedirect(Link($"/{saved:D}"));
        }
        catch (ConcurrentEdit error) { return FormError(error.Message, StatusCodes.Status409Conflict); }
        catch (Tonni.Application.InvalidData error) { return FormError(error.Message); }
    }

    private async Task LoadAsync(Guid? id, CancellationToken ct)
    {
        contracts.Require();
        if (QuoteOrigin.HasValue && SiteOrigin.HasValue || id.HasValue && (QuoteOrigin.HasValue || SiteOrigin.HasValue))
            throw new Tonni.Application.InvalidData("Selecione uma única origem para o novo contrato.");
        if (id.HasValue) Detail = await contracts.GetAsync(id.Value, ct);
        else if (QuoteOrigin is Guid quote) Source = await contracts.QuoteAsync(quote, ct);
        else
        {
            Sites = await contracts.SitesAsync(ct);
            if (SiteOrigin is Guid site) Unit = Sites.SingleOrDefault(item => item.Id == site) ?? throw new MissingRecord();
        }
    }
}
