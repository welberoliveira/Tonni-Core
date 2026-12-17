using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class WaterSupplyFormModel(WaterSupplyContracts contracts, WaterInventory inventory, WaterVessels vessels, WaterLoans loans) : WaterSupplyPageModel
{
    [BindProperty(SupportsGet = true, Name = "comodato")] public Guid? LoanSource { get; set; }
    [BindProperty] public WaterSupplyInput Input { get; set; } = new(Guid.Empty, Guid.Empty, Guid.Empty, null, 1,
        null, null, null, null, default, default, default, null);
    public IReadOnlyList<VesselChoice> Clients { get; private set; } = [];
    public IReadOnlyList<WaterStockChoice> Products { get; private set; } = [];
    public IReadOnlyList<WaterLoanView> Loans { get; private set; } = [];
    public WaterSupplyView? Detail { get; private set; }
    public WaterSupplyView? Preview { get; private set; }
    public string Form(string? handler = null)
    {
        var url = Link(Detail is { } row ? $"/{row.Item.Id:D}/editar" : "/novo", handler: handler);
        return LoanSource is Guid loan ? QueryHelpers.AddQueryString(url, "comodato", loan.ToString("D")) : url;
    }
    public string Back => Detail is { } row ? Link($"/{row.Item.Id:D}")
        : LoanSource is Guid loan ? $"{Request.PathBase}/comodato/{loan:D}" : Link();

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        contracts.Require();
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira o cliente e o comodato informados.");
        if (id.HasValue)
        {
            Detail = await contracts.GetAsync(id.Value, ct);
            if (Detail.Status != WaterSupplyContracts.Draft) return LocalRedirect(Back);
            var row = Detail.Item;
            var pt = CultureInfo.GetCultureInfo("pt-BR");
            Input = new(Guid.NewGuid(), row.ClientUnitId, row.ProductId, row.LoanId, row.Quantity, row.UnitPrice.ToString("0.00", pt),
                row.DeliveryFee.ToString("0.00", pt), row.PeriodAmount.ToString("0.00", pt), row.BillingPeriod,
                row.FirstBilling, row.StartsOn, row.EndsOn, row.Terms, row.Version);
        }
        else
        {
            var loan = await SourceAsync(ct);
            var day = WaterPricing.Today;
            Input = new(Guid.NewGuid(), loan?.Item.ClientUnitId ?? Client ?? Guid.Empty, Guid.Empty, loan?.Item.Id, 1, null, "0", "0",
                WaterSupplyContracts.Monthly, day, day, day.AddYears(1), null);
        }
        await ChoicesAsync(ct);
        return Page();
    }

    public Task<IActionResult> OnPostPreviaAsync([FromRoute] Guid? id, CancellationToken ct) => ProcessAsync(id, preview: true, ct);
    public Task<IActionResult> OnPostAsync([FromRoute] Guid? id, CancellationToken ct) => ProcessAsync(id, preview: false, ct);

    private async Task<IActionResult> ProcessAsync(Guid? id, bool preview, CancellationToken ct)
    {
        contracts.Require();
        if (id.HasValue) Detail = await contracts.GetAsync(id.Value, ct);
        var source = id.HasValue ? null : await SourceAsync(ct);
        await ChoicesAsync(ct);
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os dados do contrato.");
            if (source is not null && (Input.Client != source.Item.ClientUnitId || Input.Loan != source.Item.Id))
                throw new Tonni.Application.InvalidData("Mantenha o cliente e o comodato de origem deste contrato.");
            if (preview)
            {
                Preview = await contracts.PreviewAsync(Input, ct);
                return Page();
            }
            var saved = await contracts.SaveAsync(id, Input, ct);
            TempData["RegistroSalvo"] = "Contrato salvo.";
            return LocalRedirect(Link($"/{saved:D}"));
        }
        catch (ConcurrentEdit error) { return FormError(error.Message, StatusCodes.Status409Conflict); }
        catch (Tonni.Application.InvalidData error) { return FormError(error.Message); }
    }

    private async Task<WaterLoanView?> SourceAsync(CancellationToken ct)
    {
        if (LoanSource is not Guid id) return null;
        var loan = await loans.GetAsync(id, ct);
        return loan.Item.Issued.HasValue ? loan : throw new Tonni.Application.InvalidData("Use um comodato com entrega confirmada.");
    }

    private async Task ChoicesAsync(CancellationToken ct)
    {
        Clients = await vessels.ClientsAsync(ct);
        Products = await inventory.ProductsAsync(activeOnly: true, ct);
        if (Clients.Any(row => row.Id == Input.Client)) Loans = await contracts.LoansAsync(Input.Client, ct);
    }
}
