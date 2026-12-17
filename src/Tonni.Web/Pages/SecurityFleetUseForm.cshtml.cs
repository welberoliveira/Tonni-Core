using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class SecurityFleetUseFormModel(SecurityFleet fleet) : SecurityRecordForm
{
    [BindProperty(SupportsGet = true, Name = "voltar")] public string? ReturnUrl { get; set; }
    [BindProperty] public SecurityFleetUseInput Input { get; set; } = new(Guid.Empty, 0, null, null, null, null, null, null);
    [BindProperty] public SecurityFleetUseClose Closing { get; set; } = new(0, null, null);
    [BindProperty] public SecurityFleetVoid Voiding { get; set; } = new(0, null);
    public SecurityFleetUseRow? Use { get; private set; }
    public SecurityFleetState State { get; private set; } = null!;
    public SecurityFleetUseChoices Choices { get; private set; } = new([], [], [], Guid.Empty);
    public Guid? Id { get; private set; }
    public bool CanEdit => State.Available && (Use is null || Use.Open);
    public string Back => Origin ?? Request.PathBase + SecurityFleet.Path + (Use is { } row ? $"/{row.VehicleId:D}" : "");
    private string? Origin => LocalReturn(ReturnUrl, SecurityFleet.Path, "/ordens");

    public async Task<IActionResult> OnGetAsync(Guid? id, Guid? veiculo, Guid? ordem, CancellationToken ct)
    {
        await LoadAsync(id, ordem, ct);
        FillExisting();
        if (Use is null)
        {
            var meter = veiculo.HasValue ? (await fleet.VehicleAsync(veiculo.Value, ct)).Odometer : (int?)null;
            Input = new(Guid.NewGuid(), 0, veiculo, Choices.CurrentDriver, ordem, SecuritySubscriptionRules.Today, meter, "");
        }
        else
        {
            var meter = (await fleet.VehicleAsync(Use.VehicleId, ct)).Odometer;
            Closing = new(Use.Version, SecuritySubscriptionRules.Today, meter);
            Voiding = new(Use.Version, null);
        }
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(Guid? id, CancellationToken ct)
    {
        await LoadAsync(id, null, ct);
        if (!CanEdit) throw new AccessDenied();
        if (Use is { } row)
        {
            Closing = new(row.Version, SecuritySubscriptionRules.Today, (await fleet.VehicleAsync(row.VehicleId, ct)).Odometer);
            Voiding = new(row.Version, null);
        }
        return await PersistAsync(() => fleet.SaveUseAsync(id, Input, ct), "/SecurityFleetUseForm",
            id.HasValue ? "Uso atualizado." : "Uso iniciado.", saved => LocalRedirect(After(saved)));
    }

    public Task<IActionResult> OnPostEncerrarAsync(Guid id, CancellationToken ct) =>
        TransitionAsync(id, () => fleet.CloseUseAsync(id, Closing, ct), "Uso encerrado.", ct);

    public Task<IActionResult> OnPostCancelarAsync(Guid id, CancellationToken ct) =>
        TransitionAsync(id, () => fleet.CancelUseAsync(id, Voiding, ct), "Uso cancelado.", ct);

    private async Task<IActionResult> TransitionAsync(Guid id, Func<Task<Guid>> action, string notice, CancellationToken ct)
    {
        await LoadAsync(id, null, ct);
        FillExisting();
        return await PersistAsync(action, "/SecurityFleetUseForm", notice, saved => LocalRedirect(After(saved)));
    }

    private async Task LoadAsync(Guid? id, Guid? order, CancellationToken ct)
    {
        State = await fleet.StateAsync(ct);
        Id = id;
        if (id.HasValue) Use = await fleet.UseAsync(id.Value, ct);
        else if (!State.Available) throw new AccessDenied();
        if (CanEdit)
        {
            Choices = await fleet.UseChoicesAsync(order, ct);
            if (Use is { OrderId: Guid linked } row && Choices.Orders.All(item => item.Id != linked))
                Choices = Choices with { Orders = [new(linked, row.OrderCode!), .. Choices.Orders] };
        }
    }

    private void FillExisting()
    {
        if (Use is { } row)
            Input = new(Guid.Empty, row.Version, row.VehicleId, row.DriverId, row.OrderId, row.Day, row.InitialOdometer, row.Note);
    }

    private string After(Guid id) => Origin ?? QueryHelpers.AddQueryString(Request.PathBase + $"/frota/usos/{id:D}/editar", "voltar", Back);
}
