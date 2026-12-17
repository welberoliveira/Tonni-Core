using Tonni.Modules;

namespace Tonni.Application;

public sealed partial class WorkService
{
    private async Task<RentalLocationChoice?> ReadRentalLocationAsync(WorkOrder order, Dictionary<string, string?> input, bool returns,
        bool mayUseLocation, CancellationToken ct)
    {
        input.Remove(RentalLocations.Selection, out var choice);
        input.Remove(RentalLocations.SiteName);
        input.Remove(RentalLocations.SiteAddress);
        if (!mayUseLocation && !string.IsNullOrWhiteSpace(choice))
            throw new InvalidData("Use o endereço da agenda para uma entrega na obra.");
        var location = await RentalLocations.SelectedAsync(db, order, choice, returns, ct);
        if (location is not null)
        {
            input[RentalLocations.SiteName] = location.Name;
            input[RentalLocations.SiteAddress] = location.Address;
        }
        return location;
    }

    private static void CaptureRentalLocation(Dictionary<string, string> values, RentalLocationChoice? location)
    {
        if (location is not null) values[RentalLocations.Selection] = location.Choice;
    }

    private async Task CheckRentalLocationAsync(WorkOrder order, IReadOnlyDictionary<string, string> values, bool returns, CancellationToken ct)
    {
        var choice = values.GetValueOrDefault(RentalLocations.Selection);
        if (choice is null) return;
        if (!returns && values.GetValueOrDefault("tipo") != RentalDeliveries.StorePickup)
            throw new ConcurrentEdit("Confira o tipo de saída antes de confirmar o local operacional.");
        _ = await RentalLocations.SelectedAsync(db, order, choice, returns, ct);
    }

    private static void CheckRentalLocationReplay(IReadOnlyDictionary<string, string> values, WorkAction action)
    {
        var requested = action.Values?.GetValueOrDefault(RentalLocations.Selection)?.Trim();
        if (string.IsNullOrEmpty(requested)) requested = null;
        if (!string.Equals(values.GetValueOrDefault(RentalLocations.Selection), requested, StringComparison.OrdinalIgnoreCase))
            throw new ConcurrentEdit("O identificador já foi usado com outro local operacional.");
    }
}
