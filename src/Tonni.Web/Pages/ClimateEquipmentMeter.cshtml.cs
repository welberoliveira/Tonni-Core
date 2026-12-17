using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class ClimateEquipmentMeterModel(ClimateMaintenancePlans maintenance, ClimateAssets assets) : RecordForm
{
    [BindProperty] public Guid Operation { get; set; } = Guid.NewGuid();
    [BindProperty] public string? Hours { get; set; }
    public ClimateRow Equipment { get; private set; } = null!;
    public IReadOnlyList<ClimateMeterEntry> History { get; private set; } = [];
    public string Link(string suffix = "") => $"{Request.PathBase}/equipamentos/{Equipment.Id:D}{suffix}";

    public async Task OnGetAsync(Guid id, CancellationToken ct)
    {
        History = await maintenance.MeterAsync(id, ct);
        Equipment = await assets.GetAsync("equipamentos", id, ct);
    }

    public async Task<IActionResult> OnPostAsync(Guid id, CancellationToken ct)
    {
        await OnGetAsync(id, ct);
        try
        {
            if (!decimal.TryParse(Hours?.Trim().Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var reading))
                throw new Tonni.Application.InvalidData("Informe a leitura acumulada em horas.");
            await maintenance.ReadMeterAsync(id, new(Operation, reading), ct);
            TempData["RegistroSalvo"] = "Leitura registrada.";
            return LocalRedirect(Link("/horimetro"));
        }
        catch (Tonni.Application.InvalidData error) { return FormError(error.Message); }
        catch (ConcurrentEdit error) { return FormError(error.Message, 409); }
    }
}
