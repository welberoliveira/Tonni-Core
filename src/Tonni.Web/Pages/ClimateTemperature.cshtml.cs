using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;
using Tonni.Modules;

namespace Tonni.Web.Pages;

public sealed class ClimateTemperatureModel(ClimateMonitoring service) : PageModel
{
    public ClimateSensorRow? Detail { get; private set; }
    public ClimateMonitoringPage<ClimateReading> History { get; private set; } = new([], false);
    public ClimateMonitoringPage<ClimateSensorRow> Result { get; private set; } = new([], false);
    public string? Search { get; private set; }
    public string? Error { get; private set; }
    public DateOnly? Start { get; private set; }
    public DateOnly? End { get; private set; }
    public DateTimeOffset Now { get; } = DateTimeOffset.UtcNow;
    public int Index { get; private set; }
    public string Base => $"{Request.PathBase}/monitoramento";
    public string Address => Detail is { } row ? $"{Base}/{row.Sensor.Id:D}" : Base;
    public bool ReadAlarms => service.May(ClimatePermissions.AlarmsRead);
    public bool CanReadLocally => service.May(ClimatePermissions.DevicesConfigure) && Detail is { Sensor.Active: true } item && !ClimateMonitoring.IsGateway(item.Sensor.Connection);
    public Guid Operation { get; private set; } = Guid.NewGuid();
    public string Measured { get; private set; } = ClimateMonitoring.InputDate(DateTimeOffset.UtcNow);
    public string? Temperature { get; private set; }
    public bool? EquipmentRunning { get; private set; }
    public string Link(int index) => QueryHelpers.AddQueryString(Address, new Dictionary<string, string?>
    { ["q"] = Search, ["inicio"] = Start?.ToString("yyyy-MM-dd"), ["fim"] = End?.ToString("yyyy-MM-dd"), ["p"] = index.ToString() });

    public async Task OnGetAsync([FromRoute] Guid? id, string? q, DateOnly? inicio, DateOnly? fim, int? p, CancellationToken ct)
    {
        Search = q;
        Start = inicio;
        End = fim;
        Index = Math.Clamp(p ?? 1, 1, 10000);
        if (inicio > fim || fim == DateOnly.MaxValue) throw new InvalidData("Confira o período do histórico.");
        if (id is Guid sensor)
        {
            Detail = await service.ReadSensorAsync(sensor, ct);
            History = await service.ReadingsAsync(sensor, ClimateMonitoringFields.Day(inicio), ClimateMonitoringFields.Day(fim?.AddDays(1)), Index, ct);
        }
        else Result = await service.ListSensorsAsync(q, null, false, Index, ct);
    }

    public async Task<IActionResult> OnPostLeituraAsync([FromRoute] Guid id, Guid operation, string? temperature, string measured, bool? equipmentRunning, CancellationToken ct)
    {
        try
        {
            if (!ModelState.IsValid) throw new InvalidData("Confira os dados da medição.");
            if (!DateTime.TryParseExact(measured, ["yyyy-MM-ddTHH:mm", "yyyy-MM-ddTHH:mm:ss"], CultureInfo.InvariantCulture,
                DateTimeStyles.None, out var local)) throw new InvalidData("Informe a data e a hora da medição.");
            var input = new ClimateReadingInput(operation, ClimateMonitoringFields.Decimal(temperature, "temperatura"),
                new DateTimeOffset(local, TimeSpan.FromHours(-3)), equipmentRunning);
            var result = await service.RecordLocalAsync(id, input, ct);
            TempData["RegistroSalvo"] = result.Repeated ? "Esta leitura já estava registrada."
                : result.Evaluated ? "Leitura registrada e regras avaliadas." : "Leitura histórica registrada.";
            return LocalRedirect($"{Base}/{id:D}");
        }
        catch (InvalidData error) { Error = error.Message; Response.StatusCode = 400; }
        catch (ConcurrentEdit error) { Error = error.Message; Response.StatusCode = 409; }
        Operation = operation == Guid.Empty ? Guid.NewGuid() : operation;
        Temperature = temperature;
        EquipmentRunning = equipmentRunning;
        Measured = measured;
        await OnGetAsync(id, null, null, null, null, ct);
        return Page();
    }
}
