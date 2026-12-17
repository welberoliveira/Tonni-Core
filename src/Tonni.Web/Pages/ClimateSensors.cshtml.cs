using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;
using Tonni.Modules;

namespace Tonni.Web.Pages;

public sealed class ClimateSensorsModel(ClimateMonitoring service, IConfiguration config) : PageModel
{
    public ClimateSensorRow? Detail { get; private set; }
    public IReadOnlyList<ClimateAlarmRule> Rules { get; private set; } = [];
    public ClimateMonitoringPage<ClimateSensorRow> Result { get; private set; } = new([], false);
    public string? Search { get; private set; }
    public string? Connection { get; private set; }
    public bool Inactive { get; private set; }
    public Guid? Equipment { get; private set; }
    public Guid? Room { get; private set; }
    public int Index { get; private set; }
    public bool Manage => service.May(ClimatePermissions.DevicesConfigure);
    public bool Retire => service.May(ClimatePermissions.DevicesRetire);
    public bool ReadModules => service.May(ClimatePermissions.ModulesRead);
    public bool PairModules => service.May(ClimatePermissions.ModulesPair);
    public bool ReadAlarms => service.May(ClimatePermissions.AlarmsRead);
    public bool ManageAlarms => service.May(ClimatePermissions.AlarmsManage);
    public string? Error { get; private set; }
    public string Base => $"{Request.PathBase}/sensores";
    public string CreateLink => QueryHelpers.AddQueryString($"{Base}/novo", new Dictionary<string, string?>
    { ["equipamento"] = Equipment?.ToString("D"), ["ambiente"] = Room?.ToString("D") });
    public Guid? BoardId { get; private set; }
    public bool GatewayConfigured => Detail is { } detail && ClimateMonitoringApi.GatewayConfigured(config, detail.Sensor.Id);
    public string PageLink(int index) => QueryHelpers.AddQueryString(Base, new Dictionary<string, string?>
    { ["q"] = Search, ["conexao"] = Connection, ["inativos"] = Inactive ? "true" : null, ["p"] = index.ToString(),
        ["equipamento"] = Equipment?.ToString("D"), ["ambiente"] = Room?.ToString("D") });

    public async Task OnGetAsync([FromRoute] Guid? id, string? q, string? conexao, bool inativos, int? p, Guid? equipamento, Guid? ambiente, CancellationToken ct)
    {
        Search = q;
        Connection = conexao;
        Inactive = inativos;
        Equipment = equipamento;
        Room = ambiente;
        Index = Math.Clamp(p ?? 1, 1, 10000);
        if (id is Guid sensor)
        {
            Detail = await service.ReadSensorAsync(sensor, ct);
            if (ReadAlarms) Rules = await service.RulesAsync(sensor, ct);
            if (ReadModules && ClimateMonitoring.IsGateway(Detail.Sensor.Connection)) BoardId = await service.BoardBySensorAsync(sensor, ct);
            return;
        }
        Result = await service.ListSensorsAsync(q, conexao, inativos, Index, ct, equipamento, ambiente);
    }

    public async Task<IActionResult> OnPostSituacaoAsync([FromRoute] Guid id, bool? active, int version, CancellationToken ct)
    {
        try
        {
            if (!ModelState.IsValid || active is not bool state) throw new InvalidData("Confira a situação e a versão do sensor.");
            await service.SetSensorActiveAsync(id, state, version, ct);
            TempData["RegistroSalvo"] = state ? "Sensor reativado." : "Sensor desativado.";
            return LocalRedirect($"{Base}/{id:D}");
        }
        catch (ConcurrentEdit error) { Error = error.Message; Response.StatusCode = 409; }
        catch (InvalidData error) { Error = error.Message; Response.StatusCode = 400; }
        await OnGetAsync(id, null, null, false, null, null, null, ct);
        return Page();
    }
}
