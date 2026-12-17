using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class SolarProjectCatalogModel(SolarEngineering service) : RecordForm
{
    [BindProperty(SupportsGet = true, Name = "categoria")] public string? Category { get; set; }
    public SolarCatalogView? Detail { get; private set; }
    public SolarPage<SolarCatalogView> Items { get; private set; } = new([], false);
    public bool Manage => service.Manage;
    public bool Finance => service.Finance;
    public int Index => Math.Clamp(PageNumber ?? 1, 1, 2000);
    public string Base => $"{Request.PathBase}/catalogo";
    public string List(int? page = null) => QueryHelpers.AddQueryString(Base, new Dictionary<string, string?>
    { ["q"] = Search, ["p"] = page?.ToString(), ["arquivados"] = Archived ? "true" : null, ["categoria"] = Category });

    public async Task OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        if (id is Guid key) Detail = await service.ReadItemAsync(key, ct);
        else Items = await service.ListItemsAsync(Search, Category, Archived, Index, ct);
    }

    public async Task<IActionResult> OnPostSituacaoAsync([FromRoute] Guid id, int version, bool active, CancellationToken ct)
    {
        try
        {
            await service.SetItemActiveAsync(id, version, active, ct);
            return Saved("/SolarProjectCatalog", id, active ? "Item restaurado." : "Item arquivado.");
        }
        catch (ConcurrentEdit error) { await OnGetAsync(id, ct); return FormError(error.Message, 409); }
    }
}
