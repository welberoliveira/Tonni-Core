using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class WaterPublicLinksModel(WaterPublicOrders orders, ProductSession session) : RecordForm
{
    [BindProperty(SupportsGet = true, Name = "guia")] public string? Tab { get; set; }
    [BindProperty(SupportsGet = true, Name = "situacao")] public string? Status { get; set; }
    [BindProperty(SupportsGet = true, Name = "vinculo")] public Guid? Source { get; set; }
    public WaterPublicLinkDetails? Detail { get; private set; }
    public WaterPublicDirectory<WaterPublicLinkRow>? Links { get; private set; }
    public WaterPublicDirectory<WaterPublicRequestRow>? Requests { get; private set; }
    public IReadOnlyList<WaterPriceChoice> Products { get; private set; } = [];
    public bool Inbox => Tab == "solicitacoes" || Source.HasValue;
    public int CurrentPage => Math.Max(1, PageNumber ?? 1);
    public string Root => $"{Request.PathBase}/link-pedido";
    public string List(int page) => QueryHelpers.AddQueryString(Root, new Dictionary<string, string?>()
    {
        ["guia"] = Inbox ? "solicitacoes" : null, ["situacao"] = Status, ["vinculo"] = Source?.ToString("D"),
        ["q"] = Search, ["p"] = page > 1 ? page.ToString(System.Globalization.CultureInfo.InvariantCulture) : null,
        ["arquivados"] = Archived ? "true" : null
    });
    public string PublicAddress(WaterPublicLinkRow row) => $"{session.PublicOrigin}{session.Product.Prefix}/pedir/{row.Key}";

    public async Task OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        orders.Require();
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os filtros de pedidos.");
        if (id is Guid link)
        {
            Detail = await orders.LinkAsync(link, ct);
            Products = await orders.StockChoicesAsync(ct);
        }
        else if (Inbox) Requests = await orders.RequestsAsync(Search, Status, Source, CurrentPage, ct);
        else Links = await orders.LinksAsync(Search, Archived, CurrentPage, ct);
    }

    public async Task<IActionResult> OnPostDisponibilidadeAsync([FromRoute] Guid id, int version, bool active, CancellationToken ct)
    {
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira a revisão e a situação do link.");
        await orders.SetLinkActiveAsync(id, version, active, ct);
        TempData["RegistroSalvo"] = active ? "Link restaurado." : "Link arquivado.";
        return LocalRedirect($"{Root}/{id:D}");
    }
}
