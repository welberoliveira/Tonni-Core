using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Tonni.Application;

namespace Tonni.Web.Pages;

internal static class ClimateMonitoringFields
{
    internal static string? Number(decimal? value) => value?.ToString("0.###", CultureInfo.GetCultureInfo("pt-BR"));

    internal static decimal? Decimal(string? text, string label)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        if (decimal.TryParse(text.Trim().Replace(',', '.'), NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign,
            CultureInfo.InvariantCulture, out var value)) return value;
        throw new InvalidData($"Confira o valor de {label}.");
    }

    internal static DateTimeOffset? Day(DateOnly? day) => day.HasValue
        ? new DateTimeOffset(day.Value.ToDateTime(TimeOnly.MinValue), TimeSpan.FromHours(-3)) : null;
}

public sealed class ClimateSensorFormModel(ClimateMonitoring service, IConfiguration config) : PageModel
{
    public sealed class Fields
    {
        public string? Name { get; set; }
        public Guid Target { get; set; }
        public string Connection { get; set; } = ClimateMonitoring.Test;
        public string? Hardware { get; set; }
        public string Unit { get; set; } = "°C";
        public string? Setpoint { get; set; }
        public string? Minimum { get; set; }
        public string? Maximum { get; set; }
        public string? Offset { get; set; }
        public int Precision { get; set; } = 1;
        public int SampleMinutes { get; set; } = 5;
        public bool Active { get; set; } = true;
        public int Version { get; set; }
    }

    [BindProperty] public Fields Input { get; set; } = new();
    public Guid? Id { get; private set; }
    public IReadOnlyList<ClimateSensorTarget> Targets { get; private set; } = [];
    public ClimateSensorTarget? Selected { get; private set; }
    public ClimateSensorInput? Preview { get; private set; }
    public string? Error { get; private set; }
    public string Directory => $"{Request.PathBase}/sensores";
    public string Back => Id.HasValue ? $"{Directory}/{Id:D}" : Directory;
    public string Address => Id.HasValue ? $"{Back}/editar" : $"{Directory}/novo";
    public Guid? BoardId { get; private set; }
    public bool MayPair => service.May(ClimatePermissions.ModulesPair);
    public bool MayRetire => service.May(ClimatePermissions.DevicesRetire);
    public bool Configured => Id is Guid id && ClimateMonitoringApi.GatewayConfigured(config, id);

    public async Task OnGetAsync([FromRoute] Guid? id, Guid? equipamento, Guid? ambiente, CancellationToken ct)
    {
        Id = id;
        Targets = await service.TargetsAsync(ct);
        if (id is Guid key)
        {
            var view = await service.ReadSensorAsync(key, ct);
            var row = view.Sensor;
            AddExistingTarget(view);
            if (service.May(ClimatePermissions.ModulesRead)) BoardId = await service.BoardBySensorAsync(key, ct);
            Input = new() { Name = row.Name, Target = row.EquipmentId ?? row.RoomId, Connection = row.Connection, Hardware = row.Hardware, Unit = row.Unit,
                Setpoint = ClimateMonitoringFields.Number(row.Setpoint), Minimum = ClimateMonitoringFields.Number(row.Minimum),
                Maximum = ClimateMonitoringFields.Number(row.Maximum), Offset = ClimateMonitoringFields.Number(row.Offset),
                Precision = row.Precision, SampleMinutes = row.SampleMinutes, Active = row.Active, Version = row.Version };
        }
        else if ((equipamento ?? ambiente) is Guid target)
        {
            if (!Targets.Any(row => (row.Equipment ?? row.Room) == target)) throw new MissingRecord();
            Input.Target = target;
        }
    }

    public Task<IActionResult> OnPostAsync([FromRoute] Guid? id, CancellationToken ct) => SubmitAsync(id, false, ct);
    public Task<IActionResult> OnPostPreverAsync([FromRoute] Guid? id, CancellationToken ct) => SubmitAsync(id, true, ct);

    private async Task<IActionResult> SubmitAsync(Guid? id, bool preview, CancellationToken ct)
    {
        Id = id;
        Targets = await service.TargetsAsync(ct);
        if (id is Guid key)
        {
            AddExistingTarget(await service.ReadSensorAsync(key, ct));
            if (service.May(ClimatePermissions.ModulesRead)) BoardId = await service.BoardBySensorAsync(key, ct);
        }
        try
        {
            Selected = Targets.SingleOrDefault(row => (row.Equipment ?? row.Room) == Input.Target);
            if (!ModelState.IsValid || Selected is null) throw new InvalidData("Confira os dados e selecione o ambiente ou equipamento.");
            var input = new ClimateSensorInput { Name = Input.Name, Room = Selected.Room, Equipment = Selected.Equipment, Hardware = Input.Hardware,
                Connection = Input.Connection, Unit = Input.Unit, Setpoint = ClimateMonitoringFields.Decimal(Input.Setpoint, "referência"),
                Minimum = ClimateMonitoringFields.Decimal(Input.Minimum, "limite inferior"), Maximum = ClimateMonitoringFields.Decimal(Input.Maximum, "limite superior"),
                Offset = ClimateMonitoringFields.Decimal(Input.Offset, "calibração") ?? 0, Precision = Input.Precision,
                SampleMinutes = Input.SampleMinutes, Active = Input.Active, Version = Input.Version };
            if (preview) { Preview = await service.PreviewSensorAsync(id, input, ct); return Page(); }
            var saved = await service.SaveSensorAsync(id, input, ct);
            TempData["RegistroSalvo"] = "Sensor salvo.";
            return LocalRedirect($"{Directory}/{saved:D}");
        }
        catch (InvalidData error) { Error = error.Message; Response.StatusCode = 400; return Page(); }
        catch (ConcurrentEdit error) { Error = error.Message; Response.StatusCode = 409; return Page(); }
    }

    private void AddExistingTarget(ClimateSensorRow row)
    {
        var source = row.Sensor;
        if (!Targets.Any(option => option.Room == source.RoomId && option.Equipment == source.EquipmentId))
            Targets = [.. Targets, new(source.RoomId, source.EquipmentId, $"{row.Room} · {row.Asset ?? row.Place} (inativo)")];
    }
}
