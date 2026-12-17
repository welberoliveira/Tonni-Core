using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class ClimateBoardsModel(ClimateMonitoring service, Access access) : PageModel
{
    public ClimateBoardView? Detail { get; private set; }
    public ClimateBoardPage Result { get; private set; } = new([], 0, 1, 25);
    public ClimateBoardOptions Filters { get; private set; } = new([], []);
    public string? Search { get; private set; }
    public string? BoardModel { get; private set; }
    public Guid? Client { get; private set; }
    public string? IssuedKey { get; private set; }
    public string? Error { get; private set; }
    public bool MayPair => service.May(ClimatePermissions.ModulesPair);
    public bool MayShop => ClimateHardwareOrders.CanRead(access.Unit);
    public bool Manage => service.May(ClimatePermissions.ModulesConfigure);
    public bool Retire => service.MayRetireModule;
    public bool ReadDevices => service.May(ClimatePermissions.DevicesRead);
    public string Directory => $"{Request.PathBase}/placas";
    public string Telemetry => $"{Request.PathBase}/api/v1/telemetria/{Detail?.SensorId:D}";

    public string ListUrl(int page, Guid? client) => QueryHelpers.AddQueryString(Directory, new Dictionary<string, string?>
    {
        ["q"] = Search, ["modelo"] = BoardModel, ["cliente"] = client?.ToString("D"),
        ["pagina"] = page.ToString(), ["tamanho"] = Result.Size.ToString()
    });

    public async Task OnGetAsync([FromRoute] Guid? id, string? q, string? modelo, Guid? cliente, int? pagina, int? tamanho, CancellationToken ct)
    {
        if (id is Guid key)
        {
            Detail = await service.ReadBoardAsync(key, ct);
            return;
        }
        Search = q;
        BoardModel = modelo;
        Client = cliente;
        Result = await service.ListBoardsAsync(q, modelo, cliente, pagina ?? 1, tamanho ?? 25, ct);
        Filters = await service.BoardFiltersAsync(ct);
    }

    public Task<IActionResult> OnPostGerarAsync([FromRoute] Guid id, int version, CancellationToken ct) => ChangeKeyAsync(id, version, true, ct);
    public Task<IActionResult> OnPostRevogarAsync([FromRoute] Guid id, int version, CancellationToken ct) => ChangeKeyAsync(id, version, false, ct);

    public async Task<IActionResult> OnPostSituacaoAsync([FromRoute] Guid id, bool? active, int version, CancellationToken ct)
    {
        try
        {
            if (!ModelState.IsValid || active is not bool state) throw new InvalidData("Confira a situação e a versão da placa.");
            await service.SetBoardActiveAsync(id, state, version, ct);
            TempData["RegistroSalvo"] = state ? "Placa reativada." : "Placa desativada.";
            return LocalRedirect($"{Directory}/{id:D}");
        }
        catch (InvalidData error) { Error = error.Message; Response.StatusCode = 400; }
        catch (ConcurrentEdit error) { Error = error.Message; Response.StatusCode = 409; }
        Detail = await service.ReadBoardAsync(id, ct);
        return Page();
    }

    private async Task<IActionResult> ChangeKeyAsync(Guid id, int version, bool issue, CancellationToken ct)
    {
        Response.Headers.CacheControl = "no-store";
        try
        {
            if (!ModelState.IsValid) throw new InvalidData("Confira a versão da placa.");
            IssuedKey = await service.ChangeBoardKeyAsync(id, version, issue, ct);
            if (issue)
            {
                Detail = await service.ReadBoardAsync(id, ct);
                return Page();
            }
            TempData["RegistroSalvo"] = "Credencial revogada.";
            return LocalRedirect($"{Directory}/{id:D}");
        }
        catch (InvalidData error) { Error = error.Message; Response.StatusCode = 400; }
        catch (ConcurrentEdit error) { Error = error.Message; Response.StatusCode = 409; }
        Detail = await service.ReadBoardAsync(id, ct);
        return Page();
    }

    public static string DisplayDate(DateTimeOffset? value) => value is DateTimeOffset date
        ? ClimateMonitoring.BrazilTime(date).ToString("dd/MM/yyyy HH:mm") : "—";
}
