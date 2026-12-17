using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class ClimateBoardFormModel(ClimateMonitoring service) : PageModel
{
    public sealed class Fields
    {
        public Guid Sensor { get; set; }
        public string? Model { get; set; }
        public string? Serial { get; set; }
        public bool Active { get; set; } = true;
        public int Version { get; set; }
    }

    [BindProperty] public Fields Input { get; set; } = new();
    public Guid? Id { get; private set; }
    public bool MayRetire => service.MayRetireModule;
    public ClimateBoardView? Board { get; private set; }
    public IReadOnlyList<ClimateBoardChoice> Sensors { get; private set; } = [];
    public string? Error { get; private set; }
    public string Directory => $"{Request.PathBase}/placas";
    public string Back => Id.HasValue ? $"{Directory}/{Id:D}" : Directory;
    public string Address => Id.HasValue ? $"{Back}/editar" : $"{Directory}/novo";

    public async Task OnGetAsync([FromRoute] Guid? id, Guid? sensor, CancellationToken ct)
    {
        await PrepareAsync(id, ct);
        if (Board is { } board)
            Input = new() { Sensor = board.SensorId, Model = board.Model, Serial = board.Serial, Active = board.Active, Version = board.Version };
        else if (sensor.HasValue && Sensors.Any(row => row.Id == sensor)) Input.Sensor = sensor.Value;
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        await PrepareAsync(id, ct);
        try
        {
            if (!ModelState.IsValid) throw new InvalidData("Confira os dados da placa.");
            var saved = await service.SaveBoardAsync(id, new(Input.Sensor, Input.Model, Input.Serial, Input.Active, Input.Version), ct);
            TempData["RegistroSalvo"] = "Placa salva.";
            return LocalRedirect($"{Directory}/{saved:D}");
        }
        catch (InvalidData error) { Error = error.Message; Response.StatusCode = 400; }
        catch (ConcurrentEdit error) { Error = error.Message; Response.StatusCode = 409; }
        return Page();
    }

    private async Task PrepareAsync(Guid? id, CancellationToken ct)
    {
        if (!service.May(id.HasValue ? ClimatePermissions.ModulesConfigure : ClimatePermissions.ModulesPair)) throw new AccessDenied();
        Id = id;
        if (id is Guid key) Board = await service.ReadBoardAsync(key, ct);
        else Sensors = await service.BoardSensorsAsync(ct);
    }
}
