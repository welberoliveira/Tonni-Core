using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class WaterLoanFormModel(WaterLoans loans, WaterVessels vessels) : WaterVesselPage
{
    protected override string Resource => "comodato";
    [BindProperty] public WaterLoanInput Input { get; set; } = new(Guid.Empty, Guid.Empty, Guid.Empty, 1, default, default, null, null, null);
    public IReadOnlyList<VesselChoice> Clients { get; private set; } = [];
    public IReadOnlyList<VesselChoice> Types { get; private set; } = [];
    public WaterLoanView? Detail { get; private set; }
    public WaterLoanDraft? Preview { get; private set; }
    public string Form(string? handler = null) => Link(Detail is { } row ? $"/{row.Item.Id:D}/editar" : "/novo", handler: handler);
    public string Back => Link(Detail is { } row ? $"/{row.Item.Id:D}" : "");

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        await LoadAsync(id, ct);
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira o cliente e o tipo informados.");
        if (Detail is { } row)
        {
            if (row.Status != WaterLoans.Draft) return LocalRedirect(Back);
            var item = row.Item;
            Input = new(Guid.NewGuid(), item.ClientUnitId, item.TypeId, item.Quantity, item.DeliveryDay, item.Due, item.Responsible,
                item.ReplacementValue?.ToString("0.00", CultureInfo.GetCultureInfo("pt-BR")), item.Terms, item.Version);
        }
        else Input = new(Guid.NewGuid(), Client ?? Guid.Empty, Vessel ?? Guid.Empty, 1, WaterPricing.Today, WaterPricing.Today, null, null, null);
        return Page();
    }

    public Task<IActionResult> OnPostPreviaAsync([FromRoute] Guid? id, CancellationToken ct) => ProcessAsync(id, true, ct);
    public Task<IActionResult> OnPostAsync([FromRoute] Guid? id, CancellationToken ct) => ProcessAsync(id, false, ct);

    private async Task<IActionResult> ProcessAsync(Guid? id, bool preview, CancellationToken ct)
    {
        await LoadAsync(id, ct);
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os dados do comodato.");
            if (preview)
            {
                Preview = await loans.PreviewAsync(Input, ct);
                return Page();
            }
            var saved = await loans.SaveAsync(id, Input, ct);
            TempData["RegistroSalvo"] = "Comodato salvo.";
            return LocalRedirect(Link($"/{saved:D}"));
        }
        catch (ConcurrentEdit error) { return FormError(error.Message, StatusCodes.Status409Conflict); }
        catch (Tonni.Application.InvalidData error) { return FormError(error.Message); }
    }

    private async Task LoadAsync(Guid? id, CancellationToken ct)
    {
        loans.Require();
        if (id.HasValue) Detail = await loans.GetAsync(id.Value, ct);
        Clients = await vessels.ClientsAsync(ct);
        Types = await vessels.TypesAsync(ct);
    }
}
