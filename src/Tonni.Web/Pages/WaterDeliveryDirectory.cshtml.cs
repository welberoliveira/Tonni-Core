using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;
using Tonni.Modules;

namespace Tonni.Web.Pages;

public abstract class WaterDeliveryPageModel : RecordForm
{
    [BindProperty(SupportsGet = true, Name = "data")] public DateOnly? Day { get; set; }
    [BindProperty(SupportsGet = true, Name = "situacao")] public string? Status { get; set; }
    public int CurrentPage => Math.Clamp(PageNumber ?? 1, 1, 10000);
    public string Root => $"{Request.PathBase}/rotas";
    public string Address(string path, string? handler = null, int? page = null) => QueryHelpers.AddQueryString(Root + path, new Dictionary<string, string?>
    {
        ["handler"] = handler, ["data"] = Day?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), ["situacao"] = Status,
        ["q"] = Search, ["p"] = (page ?? CurrentPage) > 1 ? (page ?? CurrentPage).ToString(CultureInfo.InvariantCulture) : null
    });
}

public sealed class WaterDeliveryDirectoryModel(WaterDeliveryRouting routes, Access access, Product product) : WaterDeliveryPageModel
{
    public WaterRoutePage Routes { get; private set; } = new([], false);
    public WaterRouteDetail? Detail { get; private set; }
    public WaterRouteDispatch? Preview { get; private set; }
    public bool MayManage => access.Unit.Administrator;
    public bool MaySimulate => WaterRouteCosts.CanAccess(product, access.Unit);
    public bool MaySeeSettlement => WaterRouteSettlements.CanRead(product, access.Unit);
    public string Simulation => Detail is { } item ? QueryHelpers.AddQueryString($"{Request.PathBase}/simulador", new Dictionary<string, string?>
    {
        ["quilometragem"] = item.Route.Distance?.ToString(CultureInfo.InvariantCulture), ["paradas"] = item.Stops.Count.ToString(CultureInfo.InvariantCulture)
    }) : $"{Request.PathBase}/simulador";

    public string List(int? page = null) => Address("", page: page);

    public async Task OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os filtros das rotas.");
        if (id.HasValue) Detail = await routes.DetailAsync(id.Value, ct);
        else Routes = await routes.ListAsync(Day, Status, Search, CurrentPage, ct);
    }

    public async Task<IActionResult> OnPostPreviaAsync([FromRoute] Guid id, int version, CancellationToken ct)
    {
        try
        {
            Preview = await routes.PreviewDispatchAsync(id, version, ct);
            Detail = Preview.Detail;
            return Page();
        }
        catch (ConcurrentEdit error) { Detail = await routes.DetailAsync(id, ct); return FormError(error.Message, 409); }
        catch (Tonni.Application.InvalidData error) { Detail = await routes.DetailAsync(id, ct); return FormError(error.Message); }
    }

    public Task<IActionResult> OnPostDespacharAsync([FromRoute] Guid id, int version, string? confirmation, CancellationToken ct) =>
        ChangeAsync(id, () => routes.DispatchAsync(id, version, confirmation, ct), "Rota despachada e ordens atribuídas ao entregador.", ct);

    public Task<IActionResult> OnPostCancelarAsync([FromRoute] Guid id, int version, string? reason, CancellationToken ct) =>
        ChangeAsync(id, () => routes.CancelAsync(id, version, reason, ct), "Rota cancelada. As paradas voltaram a ficar disponíveis.", ct);

    public Task<IActionResult> OnPostConcluirAsync([FromRoute] Guid id, int version, CancellationToken ct) =>
        ChangeAsync(id, () => routes.CompleteAsync(id, version, ct), "Paradas da rota conferidas.", ct);

    public Task<IActionResult> OnPostNaoEntregueAsync([FromRoute] Guid id, Guid parada, Guid operation,
        int routeVersion, int orderVersion, string? reason, CancellationToken ct) =>
        ChangeAsync(id, () => routes.RegisterFailureAsync(id, parada, new(operation, routeVersion, orderVersion, reason), ct),
            "Não entrega registrada. O pedido ficou disponível para uma nova tentativa.", ct);

    private async Task<IActionResult> ChangeAsync(Guid id, Func<Task> change, string notice, CancellationToken ct)
    {
        try { await change(); }
        catch (ConcurrentEdit error) { Detail = await routes.DetailAsync(id, ct); return FormError(error.Message, 409); }
        catch (Tonni.Application.InvalidData error) { Detail = await routes.DetailAsync(id, ct); return FormError(error.Message); }
        TempData["RegistroSalvo"] = notice;
        return LocalRedirect(Address($"/{id:D}"));
    }
}
