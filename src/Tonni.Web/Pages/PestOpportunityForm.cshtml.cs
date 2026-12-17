using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class PestOpportunityFormModel(PestCommercial commercial, PestPlaces places) : PestCommercialPageModel(commercial)
{
    protected override string Resource => "oportunidades";
    [BindProperty] public PestOpportunityInput Input { get; set; } = new(Guid.Empty, Guid.Empty, null, null, null, null, null, null);
    public PestOpportunityView? Detail { get; private set; }
    public IReadOnlyList<PestChoice> Clients { get; private set; } = [];
    public IReadOnlyList<PestChoice> Sellers { get; private set; } = [];
    public IReadOnlyList<PestAddressOption> Addresses { get; private set; } = [];
    private Guid? SelectedAddress { get; set; }
    public string Back => Detail is { } detail ? Link($"/{detail.Record.Id:D}") : Link();
    public string FormAddress => Detail is { } detail ? Link($"/{detail.Record.Id:D}/editar") : Link("/novo");

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        await LoadAsync(id, ct);
        if (Detail?.Status == PestCommercial.Lost) return LocalRedirect(Back);
        Input = Detail is not { } detail ? Input with { Operation = Guid.NewGuid(), Origin = Origin }
            : new(Guid.NewGuid(), detail.Record.ClientUnitId, detail.Record.Contact, detail.Record.Origin, detail.Record.Site,
                detail.Record.Target, detail.Record.Demand, detail.Record.FollowUp, detail.Record.Version, detail.Record.SellerId, SelectedAddress,
                detail.Record.Phone);
        return Page();
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        await LoadAsync(id, ct);
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os campos da oportunidade.");
            var saved = await Commercial.SaveOpportunityAsync(id, Input with { Phone = Input.Phone ?? "" }, ct);
            TempData["RegistroSalvo"] = "Oportunidade salva.";
            return LocalRedirect(Link($"/{saved:D}"));
        }
        catch (ConcurrentEdit error) { return FormError(error.Message, 409); }
        catch (Tonni.Application.InvalidData error) { return FormError(error.Message); }
    }

    private async Task LoadAsync(Guid? id, CancellationToken ct)
    {
        Commercial.Require();
        if (id.HasValue) Detail = await Commercial.OpportunityAsync(id.Value, ct);
        Clients = await Commercial.ClientsAsync(ct);
        Sellers = await Commercial.SellersAsync(Detail?.Record.SellerId, Detail?.Record.SellerName, ct);
        SelectedAddress = (await places.ReadAsync(Detail?.Record.PlaceId, ct))?.AddressId;
        Addresses = await places.OptionsAsync(Detail?.Record.PlaceId, ct);
    }
}
