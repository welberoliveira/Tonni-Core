using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class ClimateAlarmRuleFormModel(ClimateMonitoring service) : PageModel
{
    public sealed class Fields
    {
        public string? Name { get; set; }
        public string? Minimum { get; set; }
        public string? Maximum { get; set; }
        public int DelayMinutes { get; set; }
        public string Scenario { get; set; } = ClimateAlarmScenarios.Outside;
        public string? Variation { get; set; }
        public bool AutomaticOrder { get; set; }
        public Guid? Assignee { get; set; }
        public bool Active { get; set; } = true;
        public int Version { get; set; }
    }

    [BindProperty] public Fields Input { get; set; } = new();
    public Guid? Id { get; private set; }
    public required ClimateSensorRow Sensor { get; set; }
    public IReadOnlyList<ClimateChoice> Assignees { get; private set; } = [];
    public ClimateRulePreview? Preview { get; private set; }
    public string? Error { get; private set; }
    public string Directory => $"{Request.PathBase}/sensores/{Sensor.Sensor.Id:D}";
    public string Back => service.May(ClimatePermissions.DevicesRead) ? $"{Directory}#regras" : $"{Request.PathBase}/alarmes?sensor={Sensor.Sensor.Id:D}";
    public bool CanSetAutomaticOrder => service.MayOpenAlarmOrder;
    public string Address => Id.HasValue ? $"{Directory}/regras/{Id:D}/editar" : $"{Directory}/regras/nova";

    private async Task LoadAsync(Guid sensor, Guid? id, CancellationToken ct)
    {
        Assignees = await service.AssigneesAsync(ct);
        Sensor = await service.ReadAlarmSensorAsync(sensor, ct);
        Id = id;
    }

    public async Task OnGetAsync([FromRoute] Guid sensor, [FromRoute] Guid? id, CancellationToken ct)
    {
        await LoadAsync(sensor, id, ct);
        if (id is Guid key)
        {
            var row = await service.RuleAsync(key, ct);
            if (row.SensorId != sensor) throw new MissingRecord();
            Input = new() { Name = row.Name, Minimum = ClimateMonitoringFields.Number(row.Minimum), Maximum = ClimateMonitoringFields.Number(row.Maximum),
                DelayMinutes = row.DelayMinutes, Scenario = row.Scenario, Variation = ClimateMonitoringFields.Number(row.Variation),
                AutomaticOrder = row.AutomaticOrder, Assignee = row.AssigneeId, Active = row.Active, Version = row.Version };
        }
        else Input = new() { Minimum = ClimateMonitoringFields.Number(Sensor.Sensor.Minimum), Maximum = ClimateMonitoringFields.Number(Sensor.Sensor.Maximum) };
    }

    public Task<IActionResult> OnPostAsync([FromRoute] Guid sensor, [FromRoute] Guid? id, CancellationToken ct) => SubmitAsync(sensor, id, false, ct);
    public Task<IActionResult> OnPostPreverAsync([FromRoute] Guid sensor, [FromRoute] Guid? id, CancellationToken ct) => SubmitAsync(sensor, id, true, ct);

    private async Task<IActionResult> SubmitAsync(Guid sensor, Guid? id, bool preview, CancellationToken ct)
    {
        await LoadAsync(sensor, id, ct);
        try
        {
            if (!ModelState.IsValid) throw new InvalidData("Confira os dados da regra.");
            var input = new ClimateAlarmRuleInput { Sensor = sensor, Name = Input.Name,
                Minimum = ClimateMonitoringFields.Decimal(Input.Minimum, "limite inferior"), Maximum = ClimateMonitoringFields.Decimal(Input.Maximum, "limite superior"),
                DelayMinutes = Input.DelayMinutes, Scenario = Input.Scenario, Variation = ClimateMonitoringFields.Decimal(Input.Variation, "variação"),
                AutomaticOrder = Input.AutomaticOrder, Assignee = Input.Assignee,
                Active = Input.Active, Version = Input.Version };
            if (preview)
            {
                Preview = await service.PreviewRuleAsync(id, input, ct);
                return Page();
            }
            await service.SaveRuleAsync(id, input, ct);
            TempData["RegistroSalvo"] = "Regra de alarme salva.";
            return LocalRedirect(Back);
        }
        catch (InvalidData error) { Error = error.Message; Response.StatusCode = 400; return Page(); }
        catch (ConcurrentEdit error) { Error = error.Message; Response.StatusCode = 409; return Page(); }
    }
}
