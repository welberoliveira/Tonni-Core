using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class SolarProjectsModel(SolarEngineering service) : RecordForm
{
    [BindProperty(SupportsGet = true, Name = "ordem")] public Guid? Order { get; set; }
    public SolarPage<SolarProjectView> Projects { get; private set; } = new([], false);
    public SolarProjectView? Detail { get; private set; }
    public bool Finance => service.Finance;
    public int Index => Math.Clamp(PageNumber ?? 1, 1, 2000);
    public string Base => $"{Request.PathBase}/projetos";
    public string List(int? page = null, Guid? order = null) => QueryHelpers.AddQueryString(Base, new Dictionary<string, string?>
    { ["q"] = Search, ["p"] = page?.ToString(), ["arquivados"] = Archived ? "true" : null, ["ordem"] = (order ?? Order)?.ToString("D") });

    public async Task OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        if (id.HasValue) Detail = await service.ReadProjectAsync(id.Value, ct);
        else Projects = await service.ListProjectsAsync(Order, Search, Archived, Index, ct);
    }
}
