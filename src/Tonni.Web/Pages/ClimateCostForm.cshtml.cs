using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class ClimateCostFormModel(ClimateCosts costs, ClimateCostCenters centers) : ClimateCostPage(costs)
{
    public sealed class Fields
    {
        public Guid Operation { get; set; } = Guid.NewGuid();
        public int Version { get; set; }
        public int? RatesVersion { get; set; }
        public Guid? Order { get; set; }
        public DateOnly? Day { get; set; } = ClimateCosts.Today;
        public string Category { get; set; } = ClimateCosts.Labor;
        public string Description { get; set; } = "";
        public string? Center { get; set; }
        public Guid? CostCenterId { get; set; }
        public string? Beneficiary { get; set; }
        public string? Hours { get; set; }
        public string? Distance { get; set; }
        public string? Rate { get; set; }
        public string? Amount { get; set; }
    }

    [BindProperty] public Fields Input { get; set; } = new();
    public Guid? Id { get; private set; }
    public ClimateCostCalculation? Calculation { get; private set; }
    public IReadOnlyList<ClimateChoice> Orders { get; private set; } = [];
    public IReadOnlyList<ClimateCostCenterRow> CenterChoices { get; private set; } = [];
    public bool MayLinkOrders => Costs.MayLinkOrders;
    public string Back => Id.HasValue ? Link($"/{Id:D}") : Link();
    public string FormAddress => Id.HasValue ? Link($"/{Id:D}/editar") : Link("/novo");

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        Costs.Require(true);
        Id = id;
        if (id.HasValue)
        {
            var entry = await Costs.DetailAsync(id.Value, ct);
            var row = entry.Line;
            if (row.Archived || row.CommissionRule.HasValue) return LocalRedirect(Back);
            Input = new() { Operation = id.Value, Version = entry.Version, Order = row.Order, Day = row.Day, Category = row.Category,
                Description = row.Description, Center = row.CostCenterId.HasValue ? null : row.Center, CostCenterId = row.CostCenterId,
                Beneficiary = row.Beneficiary, Hours = entry.Hours?.ToString("0.##", Portuguese),
                Distance = entry.Distance?.ToString("0.##", Portuguese), Rate = row.Rate?.ToString("0.00", Portuguese),
                Amount = row.Rate.HasValue ? null : row.Amount?.ToString("0.00", Portuguese) };
        }
        else if (MayLinkOrders) Input.Order = Order;
        else if (Order.HasValue) throw new AccessDenied();
        await OptionsAsync(Input.CostCenterId, ct);
        if (Input.Order.HasValue && MayLinkOrders && Orders.All(row => row.Id != Input.Order.Value)) throw new MissingRecord();
        return Page();
    }

    public Task<IActionResult> OnPostAsync([FromRoute] Guid? id, CancellationToken ct) => SubmitAsync(id, false, ct);
    public Task<IActionResult> OnPostPreverAsync([FromRoute] Guid? id, CancellationToken ct) => SubmitAsync(id, true, ct);

    private async Task<IActionResult> SubmitAsync(Guid? id, bool preview, CancellationToken ct)
    {
        Costs.Require(true);
        Id = id;
        try
        {
            if (!ModelState.IsValid || !id.HasValue && Order.HasValue && Input.Order != Order)
                throw new Tonni.Application.InvalidData("Confira os dados e mantenha o vínculo com a ordem de origem.");
            var input = new ClimateCostInput(Input.Operation, Input.Order, Input.Day ?? default, Input.Category, Input.Description,
                Input.Center ?? (Request.Form.ContainsKey("Input.Center") ? "" : null), Input.Beneficiary,
                ReadDecimal(Input.Hours, "Tempo"), ReadDecimal(Input.Distance, "Quilometragem"),
                ReadDecimal(Input.Rate, "Tarifa"), ReadDecimal(Input.Amount, "Valor"), Input.Version, preview ? null : Input.RatesVersion, Input.CostCenterId);
            if (preview)
            {
                Calculation = await Costs.PreviewAsync(input, ct, id);
                Input.RatesVersion = Calculation.RatesVersion;
                ModelState.Remove("Input.RatesVersion");
                await RefreshOptionsAsync(ct);
                return Page();
            }
            var saved = await Costs.SaveAsync(id, input, ct);
            TempData["RegistroSalvo"] = "Custo salvo.";
            return LocalRedirect(Link($"/{saved:D}"));
        }
        catch (Tonni.Application.InvalidData error) { await RefreshOptionsAsync(ct); return FormError(error.Message); }
        catch (ConcurrentEdit error) { await RefreshOptionsAsync(ct); return FormError(error.Message, 409); }
    }

    private async Task RefreshOptionsAsync(CancellationToken ct) =>
        await OptionsAsync(Id is Guid id ? (await Costs.DetailAsync(id, ct)).Line.CostCenterId : null, ct);

    private async Task OptionsAsync(Guid? center, CancellationToken ct)
    {
        Orders = await Costs.OrdersAsync(Input.Order, ct);
        CenterChoices = await centers.EntryChoicesAsync(center, ct);
    }
}
