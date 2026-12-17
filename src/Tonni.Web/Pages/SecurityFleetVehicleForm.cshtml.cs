using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class SecurityFleetVehicleFormModel(SecurityFleet fleet) : SecurityRecordForm
{
    [BindProperty] public SecurityFleetVehicleInput Input { get; set; } = new(Guid.Empty, 0, "", "", "", "", null);
    public SecurityFleetVehicleRow? Vehicle { get; private set; }
    public Guid? Id { get; private set; }
    public string Back => DirectoryAddress(Request, SecurityFleet.Path, Id, Search, PageNumber, Archived);

    public async Task<IActionResult> OnGetAsync(Guid? id, CancellationToken ct)
    {
        await LoadAsync(id, ct);
        Input = Vehicle is null ? new(Guid.NewGuid(), 0, "", "", "", "", null)
            : new(Guid.Empty, Vehicle.Version, Vehicle.Plate, Vehicle.Name, Vehicle.Model, Vehicle.Note, Vehicle.InitialOdometer);
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(Guid? id, CancellationToken ct)
    {
        await LoadAsync(id, ct);
        return await PersistAsync(() => fleet.SaveVehicleAsync(id, Input, ct), "/SecurityFleetDirectory", "Veículo salvo.");
    }

    private async Task LoadAsync(Guid? id, CancellationToken ct)
    {
        var state = await fleet.StateAsync(ct);
        if (!state.CanManage || !state.Available) throw new AccessDenied();
        Id = id;
        if (id.HasValue)
        {
            Vehicle = await fleet.VehicleAsync(id.Value, ct);
            if (!Vehicle.Active) throw new InvalidData("Restaure o veículo antes de editar.");
        }
    }
}
