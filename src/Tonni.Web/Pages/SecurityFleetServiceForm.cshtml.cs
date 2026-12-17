using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class SecurityFleetServiceFormModel(SecurityFleet fleet) : SecurityRecordForm
{
    [BindProperty(SupportsGet = true, Name = "voltar")] public string? ReturnUrl { get; set; }
    [BindProperty] public SecurityFleetServiceInput Input { get; set; } = new(Guid.Empty, 0, null, SecurityFleet.Fuel, null, null, null, null, null);
    [BindProperty] public string? Liters { get; set; }
    [BindProperty] public string? Amount { get; set; }
    [BindProperty] public SecurityFleetReviewClose Closing { get; set; } = new(0, null, null, null, null);
    [BindProperty] public string? ClosingAmount { get; set; }
    [BindProperty] public SecurityFleetVoid Voiding { get; set; } = new(0, null);
    public SecurityFleetState State { get; private set; } = null!;
    public SecurityFleetServiceRow? Entry { get; private set; }
    public SecurityFleetVehicleRow? Vehicle { get; private set; }
    public SecurityFleetChoice[] Vehicles { get; private set; } = [];
    public bool CanEdit => State.Available && (Entry is null || !Entry.Cancelled && !Entry.CompletedOn.HasValue && Vehicle?.Active == true);
    private string? Origin => LocalReturn(ReturnUrl, SecurityFleet.Path);
    public string Back => Origin ?? Request.PathBase + SecurityFleet.Path + (Vehicle is { } row ? $"/{row.Id:D}" : "");

    public async Task<IActionResult> OnGetAsync(Guid? id, Guid? veiculo, CancellationToken ct)
    {
        await LoadAsync(id, veiculo, ct);
        if (Entry is null) Input = new(Guid.NewGuid(), 0, veiculo, SecurityFleet.Fuel, SecuritySubscriptionRules.Today, Vehicle?.Odometer, null, null, null);
        else
        {
            FillExisting();
            Closing = new(Entry.Version, SecuritySubscriptionRules.Today, Vehicle!.Odometer, "", null);
        }
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(Guid? id, CancellationToken ct)
    {
        await LoadAsync(id, null, ct);
        if (!CanEdit) throw new AccessDenied();
        if (Entry is { } row) Closing = new(row.Version, SecuritySubscriptionRules.Today, Vehicle!.Odometer, "", null);
        return await PersistAsync(() => fleet.SaveServiceAsync(id,
            Input with { Liters = ReadDecimal(Liters, "litros"), Cost = ReadDecimal(Amount, "valor") }, ct),
            "/SecurityFleetServiceForm", id.HasValue ? "Registro atualizado." : "Registro salvo.", saved => LocalRedirect(After(saved)));
    }

    public Task<IActionResult> OnPostConcluirAsync(Guid id, CancellationToken ct) =>
        TransitionAsync(id, () => fleet.CompleteReviewAsync(id, Closing with { Cost = ReadDecimal(ClosingAmount, "valor") }, ct), "Revisão concluída.", ct);

    public Task<IActionResult> OnPostCancelarAsync(Guid id, CancellationToken ct) =>
        TransitionAsync(id, () => fleet.CancelServiceAsync(id, Voiding, ct), "Registro cancelado.", ct);

    private async Task<IActionResult> TransitionAsync(Guid id, Func<Task<Guid>> action, string notice, CancellationToken ct)
    {
        await LoadAsync(id, null, ct);
        FillExisting();
        return await PersistAsync(action, "/SecurityFleetServiceForm", notice, saved => LocalRedirect(After(saved)));
    }

    private async Task LoadAsync(Guid? id, Guid? vehicle, CancellationToken ct)
    {
        State = await fleet.StateAsync(ct);
        if (!State.CanManage || id is null && !State.Available) throw new AccessDenied();
        if (id.HasValue) Entry = await fleet.ServiceAsync(id.Value, ct);
        if ((Entry?.VehicleId ?? vehicle) is Guid vehicleId) Vehicle = await fleet.VehicleAsync(vehicleId, ct);
        if (CanEdit && Entry is null) Vehicles = await fleet.ServiceVehiclesAsync(ct);
    }

    private void FillExisting()
    {
        if (Entry is not { } row) return;
        Input = new(Guid.Empty, row.Version, row.VehicleId, row.Kind, row.Day, row.Odometer, row.Note, row.Liters, row.Cost);
        var pt = CultureInfo.GetCultureInfo("pt-BR");
        Liters = row.Liters?.ToString("0.###", pt);
        Amount = row.Cost?.ToString("0.00", pt);
    }

    private string After(Guid id) => Origin ?? QueryHelpers.AddQueryString(Request.PathBase + $"/frota/registros/{id:D}/editar", "voltar", Back);

    private static decimal? ReadDecimal(string? value, string field)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        if (!decimal.TryParse(value.Trim().Replace(',', '.'), NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign,
                CultureInfo.InvariantCulture, out var number)) throw new InvalidData($"Informe {field} em formato numérico.");
        return number;
    }
}
