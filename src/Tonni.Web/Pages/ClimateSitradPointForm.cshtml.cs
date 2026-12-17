using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class ClimateSitradPointFormModel(ClimateSitradConnections service) : RecordForm
{
    [BindProperty] public ClimateSitradPointInput Input { get; set; } = new(Guid.Empty, 0, null);
    [BindProperty(SupportsGet = true, Name = "inativas")] public bool Inactive { get; set; }
    public Guid Id { get; private set; }
    public Guid? Sensor { get; private set; }
    public ClimateSitradDetail? Detail { get; private set; }
    public IReadOnlyList<ClimateSitradChoice> Sensors { get; private set; } = [];
    private string Address(string suffix) => QueryHelpers.AddQueryString($"{Request.PathBase}{ClimateSitradConnections.Path}/{Id:D}{suffix}",
        new Dictionary<string, string?> { ["q"] = Search, ["p"] = PageNumber is > 1 ? PageNumber.Value.ToString(CultureInfo.InvariantCulture) : null,
            ["inativas"] = Inactive ? "true" : null });
    public string Back => Address("");
    public string Action => Address(Sensor is Guid sensor ? $"/pontos/{sensor:D}/editar" : "/pontos/novo");

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid id, [FromRoute] Guid? sensor, CancellationToken ct)
    {
        await LoadAsync(id, sensor, ct);
        if (sensor.HasValue)
        {
            var point = Detail!.Points.SingleOrDefault(item => item.Sensor == sensor.Value) ?? throw new MissingRecord();
            Input = new(point.Sensor, point.Instrument, point.Channel, point.Version);
        }
        return Page();
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] Guid id, [FromRoute] Guid? sensor, CancellationToken ct)
    {
        await LoadAsync(id, sensor, ct);
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira o sensor, o instrumento e o canal.");
            await service.SavePointAsync(id, sensor, Input, ct);
            TempData["RegistroSalvo"] = "Ponto Sitrad salvo.";
            return LocalRedirect(Back);
        }
        catch (Tonni.Application.InvalidData error) { return FormError(error.Message); }
        catch (ConcurrentEdit error) { return FormError(error.Message, 409); }
    }

    private async Task LoadAsync(Guid id, Guid? sensor, CancellationToken ct)
    {
        if (!service.May(sensor.HasValue ? ClimatePermissions.ModulesConfigure : ClimatePermissions.ModulesPair)) throw new AccessDenied();
        Id = id;
        Sensor = sensor;
        Detail = await service.ReadAsync(id, ct);
        Sensors = sensor is Guid key
            ? [.. Detail.Points.Where(item => item.Sensor == key).Select(item => new ClimateSitradChoice(key, item.SensorName))]
            : await service.SensorsAsync(id, ct);
    }
}
