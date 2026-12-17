using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class SolarSourcesModel(SolarEngineering service) : RecordForm
{
    [BindProperty(SupportsGet = true, Name = "fonte")] public string? Provider { get; set; }
    public SolarResourceView? Detail { get; private set; }
    public SolarPage<SolarResourceView> Sources { get; private set; } = new([], false);
    public bool Manage => service.Manage;
    public int Index => Math.Clamp(PageNumber ?? 1, 1, 2000);
    public string Base => $"{Request.PathBase}/irradiancia";
    public string List(int? page = null) => QueryHelpers.AddQueryString(Base, new Dictionary<string, string?>
    { ["q"] = Search, ["p"] = page?.ToString(), ["arquivados"] = Archived ? "true" : null, ["fonte"] = Provider });

    public async Task OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        if (id is Guid key) Detail = await service.ReadSourceAsync(key, ct);
        else Sources = await service.ListSourcesAsync(Search, Provider, Archived, Index, ct);
    }

    public async Task<IActionResult> OnPostSituacaoAsync([FromRoute] Guid id, int version, bool active, CancellationToken ct)
    {
        try
        {
            await service.SetSourceActiveAsync(id, version, active, ct);
            return Saved("/SolarSources", id, active ? "Fonte restaurada." : "Fonte arquivada.");
        }
        catch (ConcurrentEdit error) { await OnGetAsync(id, ct); return FormError(error.Message, 409); }
    }
}
