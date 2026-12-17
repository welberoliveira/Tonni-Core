using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class WaterPublicLinkFormModel(WaterPublicOrders orders, ClientDirectory directory) : RecordForm
{
    [BindProperty] public WaterPublicLinkInput Input { get; set; } = new(null, null, null, []);
    public WaterPublicLinkDetails? Detail { get; private set; }
    public IReadOnlyList<ClientOption> Clients { get; private set; } = [];
    public IReadOnlyList<WaterPriceChoice> Products { get; private set; } = [];
    public string Root => $"{Request.PathBase}/link-pedido";
    public string Back => Detail is { } item ? $"{Root}/{item.Link.Id:D}" : Root;

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        orders.Require();
        if (id is Guid existing)
        {
            Detail = await orders.LinkAsync(existing, ct);
            if (!Detail.Link.Active) return LocalRedirect(Back);
            Input = new(Detail.Link.Reference, Detail.Link.Placement, Detail.Link.ClientId, Detail.Products.ToArray(), Detail.Link.Version);
        }
        await ChoicesAsync(ct);
        return Page();
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        orders.Require();
        if (id.HasValue) Detail = await orders.LinkAsync(id.Value, ct);
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os dados do link.");
            var saved = await orders.SaveLinkAsync(id, Input, ct);
            TempData["RegistroSalvo"] = "Link salvo.";
            return LocalRedirect($"{Root}/{saved:D}");
        }
        catch (ConcurrentEdit error) { await ChoicesAsync(ct); return FormError(error.Message, StatusCodes.Status409Conflict); }
        catch (Tonni.Application.InvalidData error) { await ChoicesAsync(ct); return FormError(error.Message); }
    }

    private async Task ChoicesAsync(CancellationToken ct)
    {
        Clients = await directory.OptionsAsync(false, ct);
        Products = await orders.StockChoicesAsync(ct);
    }
}
