using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class WaterVesselMoveFormModel(WaterVessels vessels, WaterInventory inventory) : WaterVesselPage
{
    [BindProperty] public VesselMovementInput Input { get; set; } = new(Guid.Empty, Guid.Empty, Guid.Empty, null, null, 1, null);
    public VesselPreview? Preview { get; private set; }
    public VesselOrderSource? Source { get; private set; }
    public IReadOnlyList<VesselChoice> Clients { get; private set; } = [];
    public IReadOnlyList<VesselChoice> Types { get; private set; } = [];

    public async Task OnGetAsync(CancellationToken ct)
    {
        await LoadAsync(ct);
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira o cliente e o tipo informados.");
        Input = new(Guid.NewGuid(), Source?.Client ?? Client ?? Guid.Empty, Source?.Type ?? Vessel ?? Guid.Empty, Source?.Id,
            Source is not null || Kind == WaterVessels.Return ? WaterVessels.Return : WaterVessels.Pending, 1, null);
    }

    public Task<IActionResult> OnPostAsync(CancellationToken ct) => ProcessAsync(false, ct);
    public Task<IActionResult> OnPostPreviaAsync(CancellationToken ct) => ProcessAsync(true, ct);

    private async Task<IActionResult> ProcessAsync(bool preview, CancellationToken ct)
    {
        await LoadAsync(ct);
        try
        {
            if (!ModelState.IsValid || Input.Order != Source?.Id) throw new Tonni.Application.InvalidData("Confira os vínculos do movimento.");
            if (preview)
            {
                Preview = await vessels.PreviewAsync(Input, ct);
                Input = Input with { Confirmation = Preview.Signature };
                ModelState.Remove("Input.Confirmation");
                return Page();
            }
            var id = await vessels.MoveAsync(Input, ct);
            TempData["RegistroSalvo"] = "Movimento de vasilhames registrado.";
            return LocalRedirect(Link($"/{id:D}"));
        }
        catch (ConcurrentEdit error) { return FormError(error.Message, StatusCodes.Status409Conflict); }
        catch (Tonni.Application.InvalidData error) { return FormError(error.Message); }
    }

    private async Task LoadAsync(CancellationToken ct)
    {
        inventory.Require(manage: true);
        Clients = await vessels.ClientsAsync(ct);
        Types = await vessels.TypesAsync(ct);
        if (Order.HasValue) Source = await vessels.OrderSourceAsync(Order.Value, ct);
    }
}
