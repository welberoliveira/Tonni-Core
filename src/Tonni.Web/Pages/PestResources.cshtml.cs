using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public abstract class PestResourcePageModel(PestRouting routing) : RecordForm
{
    protected PestRouting Routing { get; } = routing;
    [BindProperty(Name = "tipo", SupportsGet = true)] public string? Kind { get; set; }
    [BindProperty(Name = "disponiveis", SupportsGet = true)] public bool Available { get; set; }
    public bool MayManage => Routing.MayManage;
    public string BasePath => $"{Request.PathBase}/veiculos";
    public int Index => Math.Clamp(PageNumber ?? 1, 1, 10000);
    public string Link(string suffix = "", string? handler = null, int? page = null) =>
        QueryHelpers.AddQueryString(BasePath + suffix, new Dictionary<string, string?>
        {
            ["tipo"] = Kind, ["q"] = Search, ["disponiveis"] = Available ? "true" : null,
            ["arquivados"] = Archived ? "true" : null, ["p"] = (page ?? PageNumber)?.ToString(CultureInfo.InvariantCulture), ["handler"] = handler
        });
}

public sealed class PestResourcesModel(PestRouting routing) : PestResourcePageModel(routing)
{
    public PestResourcePage? Results { get; private set; }
    public PestResourceDetail? Detail { get; private set; }

    public async Task OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        Routing.Require();
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os filtros dos recursos.");
        if (id.HasValue) Detail = await Routing.ResourceAsync(id.Value, ct);
        else Results = await Routing.ResourceListAsync(Search, Kind, Archived, Available, Index, ct);
    }

    public async Task<IActionResult> OnPostSituacaoAsync([FromRoute] Guid id, int version, bool active, CancellationToken ct)
    {
        try
        {
            await Routing.SetResourceActiveAsync(id, new(active, version), ct);
            TempData["RegistroSalvo"] = active ? "Recurso restaurado." : "Recurso arquivado.";
            return LocalRedirect(Link($"/{id:D}"));
        }
        catch (ConcurrentEdit error) { Detail = await Routing.ResourceAsync(id, ct); return FormError(error.Message, 409); }
        catch (Tonni.Application.InvalidData error) { Detail = await Routing.ResourceAsync(id, ct); return FormError(error.Message); }
    }
}
