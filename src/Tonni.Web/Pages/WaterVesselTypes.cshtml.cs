using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

[ValidateRecordFormContext]
public sealed class WaterVesselTypesModel(WaterVessels vessels, WaterInventory inventory) : RecordForm
{
    public string Root => $"{Request.PathBase}/vasilhames/tipos";
    public string FormAddress => Detail is { } row ? $"{Root}/{row.Type.Id:D}/editar" : $"{Root}/novo";
    public bool Editor { get; private set; }
    public VesselTypeView? Detail { get; private set; }
    public IReadOnlyList<WaterStockChoice> Products { get; private set; } = [];
    public IReadOnlyList<VesselChoice> Types { get; private set; } = [];
    [BindProperty] public VesselTypeInput Input { get; set; } = new(null, []);

    public async Task OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        inventory.Require(manage: true);
        Editor = id.HasValue || Request.Path.Value?.EndsWith("/novo", StringComparison.OrdinalIgnoreCase) == true;
        if (Editor)
        {
            await LoadAsync(id, ct);
            if (Detail is { } row) Input = new(row.Type.Name, row.Products.ToArray(), row.Type.Version);
        }
        else Types = await vessels.TypesAsync(ct);
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        inventory.Require(manage: true);
        await LoadAsync(id, ct);
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os dados do tipo.");
            var saved = await vessels.SaveTypeAsync(id, Input, ct);
            TempData["RegistroSalvo"] = "Tipo de vasilhame salvo.";
            return LocalRedirect($"{Root}/{saved:D}/editar");
        }
        catch (ConcurrentEdit error) { return FormError(error.Message, StatusCodes.Status409Conflict); }
        catch (Tonni.Application.InvalidData error) { return FormError(error.Message); }
    }

    private async Task LoadAsync(Guid? id, CancellationToken ct)
    {
        Editor = true;
        if (id.HasValue) Detail = await vessels.TypeAsync(id.Value, ct);
        Products = await inventory.ProductsAsync(false, ct);
    }
}
