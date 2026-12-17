using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public abstract class PestRoutePageModel(PestRouting routing) : RecordForm
{
    protected PestRouting Routing { get; } = routing;
    [BindProperty(Name = "data", SupportsGet = true)] public DateOnly? Day { get; set; }
    [BindProperty(Name = "situacao", SupportsGet = true)] public string? State { get; set; }
    [BindProperty(Name = "equipe", SupportsGet = true)] public Guid? Team { get; set; }
    public bool MayManage => Routing.MayManage;
    public string BasePath => $"{Request.PathBase}/rotas";
    public int Index => Math.Clamp(PageNumber ?? 1, 1, 10000);
    public string Link(string suffix = "", string? handler = null, int? page = null, Guid? visit = null) =>
        QueryHelpers.AddQueryString(BasePath + suffix, new Dictionary<string, string?>
        {
            ["data"] = PestVisitPageModel.Iso(Day), ["situacao"] = State, ["equipe"] = Team?.ToString("D"), ["q"] = Search,
            ["p"] = (page ?? PageNumber)?.ToString(CultureInfo.InvariantCulture), ["handler"] = handler, ["visita"] = visit?.ToString("D")
        });
}

public sealed class PestRoutesModel(PestRouting routing) : PestRoutePageModel(routing)
{
    public PestRoutePage? Results { get; private set; }
    public PestRouteDetail? Detail { get; private set; }
    public string? Note { get; private set; }

    public async Task OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        Routing.Require();
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os filtros do roteiro.");
        if (id.HasValue) Detail = await Routing.RouteAsync(id.Value, ct);
        else Results = await Routing.RouteListAsync(Day, Team, State, Search, Index, ct);
    }

    public Task<IActionResult> OnPostConcluirAsync([FromRoute] Guid id, int version, CancellationToken ct) => ChangeAsync(id, version, false, null, ct);
    public Task<IActionResult> OnPostCancelarAsync([FromRoute] Guid id, int version, string? reason, CancellationToken ct) => ChangeAsync(id, version, true, reason, ct);

    private async Task<IActionResult> ChangeAsync(Guid id, int version, bool cancel, string? reason, CancellationToken ct)
    {
        Note = reason;
        try
        {
            await Routing.ChangeRouteAsync(id, cancel, new(version, reason), ct);
            TempData["RegistroSalvo"] = cancel ? "Roteiro cancelado." : "Roteiro concluído.";
            return LocalRedirect(Link($"/{id:D}"));
        }
        catch (ConcurrentEdit error) { Detail = await Routing.RouteAsync(id, ct); return FormError(error.Message, 409); }
        catch (Tonni.Application.InvalidData error) { Detail = await Routing.RouteAsync(id, ct); return FormError(error.Message); }
    }
}
