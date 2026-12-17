using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class ClimateAlarmDirectoryModel(ClimateMonitoring service, ClimateCompanyIdentity identity) : PageModel
{
    public ClimateAlarmRow? Detail { get; private set; }
    public ClimateSensorRow? Sensor { get; private set; }
    public ClimateMonitoringPage<ClimateAlarmRow> Result { get; private set; } = new([], false);
    public IReadOnlyList<ClimateChoice> Assignees { get; private set; } = [];
    public bool Manage => service.May(ClimatePermissions.AlarmsManage);
    public bool OpenOrder => service.MayOpenAlarmOrder;
    public bool ReadDevices => service.May(ClimatePermissions.DevicesRead);
    public bool ReplayTest => service.May(ClimatePermissions.DevicesConfigure);
    public bool ManageSettings => identity.MayConfigureAlarmOrders;
    public DateOnly? Start { get; private set; }
    public DateOnly? End { get; private set; }
    public string? State { get; private set; }
    public string? Scenario { get; private set; }
    public int Index { get; private set; }
    public string Base => $"{Request.PathBase}/alarmes";
    public string Address => Detail is { } row ? $"{Base}/{row.Alarm.Id:D}" : Base;
    public string Link(int index) => QueryHelpers.AddQueryString(Base, new Dictionary<string, string?>
    {
        ["sensor"] = Sensor?.Sensor.Id.ToString("D"), ["inicio"] = Start?.ToString("yyyy-MM-dd"), ["fim"] = End?.ToString("yyyy-MM-dd"),
        ["situacao"] = State, ["cenario"] = Scenario, ["p"] = index.ToString()
    });

    public async Task OnGetAsync([FromRoute] Guid? id, Guid? sensor, DateOnly? inicio, DateOnly? fim, string? situacao, int? p, CancellationToken ct, string? cenario = null)
    {
        if (id is Guid key)
        {
            Detail = await service.ReadAlarmAsync(key, ct);
            if (OpenOrder && Detail.Alarm.OrderId is null) Assignees = await service.AssigneesAsync(ct);
            return;
        }
        if (inicio > fim || fim == DateOnly.MaxValue) throw new InvalidData("Confira o período do histórico.");
        if (sensor is Guid selected) Sensor = await service.ReadAlarmSensorAsync(selected, ct);
        Start = inicio;
        End = fim;
        State = situacao;
        Scenario = string.IsNullOrWhiteSpace(cenario) ? null : cenario;
        Index = Math.Clamp(p ?? 1, 1, 10000);
        Result = await service.ListAlarmsAsync(sensor, ClimateMonitoringFields.Day(inicio), ClimateMonitoringFields.Day(fim?.AddDays(1)), State, Index, ct, Scenario);
    }

    public async Task<IActionResult> OnPostReconhecerAsync([FromRoute] Guid id, int version, string? note, CancellationToken ct)
    {
        await service.AcknowledgeAsync(id, version, note, ct);
        TempData["RegistroSalvo"] = "Reconhecimento registrado.";
        return LocalRedirect($"{Base}/{id:D}");
    }

    public async Task<IActionResult> OnPostOrdemAsync([FromRoute] Guid id, int version, Guid assignee, CancellationToken ct)
    {
        await service.OpenOrderAsync(id, version, assignee, ct);
        TempData["RegistroSalvo"] = "Ordem vinculada ao alarme.";
        return LocalRedirect($"{Base}/{id:D}");
    }

    public async Task<IActionResult> OnPostRepetirAsync([FromRoute] Guid id, CancellationToken ct)
    {
        var receipt = await service.ReplayTestAsync(id, ct);
        TempData["RegistroSalvo"] = receipt.Repeated ? "Reenvio conferido. O alarme e a ordem foram reaproveitados." : "Leitura de teste conferida.";
        return LocalRedirect($"{Base}/{id:D}");
    }
}
