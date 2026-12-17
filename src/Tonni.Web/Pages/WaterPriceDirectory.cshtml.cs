using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public abstract class WaterPricePageModel(WaterPricing pricing) : RecordForm
{
    protected WaterPricing Pricing { get; } = pricing;
    public string Root => $"{Request.PathBase}/precos";
    [BindProperty(SupportsGet = true, Name = "produto")] public Guid? ProductFilter { get; set; }
    [BindProperty(SupportsGet = true, Name = "situacao")] public string? Status { get; set; }
    public int Index => Math.Clamp(PageNumber ?? 1, 1, 10000);
    public bool MayManage => Pricing.MayManage;

    public string Link(string suffix = "", int? page = null, string? handler = null) => QueryHelpers.AddQueryString(Root + suffix,
        new Dictionary<string, string?>
        {
            ["q"] = Search, ["produto"] = ProductFilter?.ToString("D"), ["situacao"] = Status,
            ["p"] = (page ?? Index) > 1 ? (page ?? Index).ToString(CultureInfo.InvariantCulture) : null, ["handler"] = handler
        });
}

public sealed class WaterPriceDirectoryModel(WaterPricing pricing) : WaterPricePageModel(pricing)
{
    public WaterPricePage? Results { get; private set; }
    public WaterPriceRow? Detail { get; private set; }
    public IReadOnlyList<WaterPriceChoice> Products { get; private set; } = [];

    public async Task OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os filtros da tabela de preços.");
        if (id.HasValue) Detail = await Pricing.DetailAsync(id.Value, ct);
        else
        {
            Products = await Pricing.ProductsAsync(true, ct);
            Results = await Pricing.ListAsync(Search, ProductFilter, Status, Index, ct);
        }
    }

    public async Task<IActionResult> OnPostSituacaoAsync([FromRoute] Guid id, bool active, int version, CancellationToken ct)
    {
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira a situação informada.");
            await Pricing.SetActiveAsync(id, active, version, ct);
            TempData["RegistroSalvo"] = active ? "Tabela de preços restaurada." : "Tabela de preços arquivada.";
            return LocalRedirect(Link($"/{id:D}"));
        }
        catch (ConcurrentEdit error)
        {
            Detail = await Pricing.DetailAsync(id, ct);
            return FormError(error.Message, StatusCodes.Status409Conflict);
        }
        catch (Tonni.Application.InvalidData error)
        {
            Detail = await Pricing.DetailAsync(id, ct);
            return FormError(error.Message);
        }
    }
}
