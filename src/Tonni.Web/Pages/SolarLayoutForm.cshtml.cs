using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class SolarLayoutFormModel(SolarEngineering service) : RecordForm
{
    public sealed class Fields
    {
        public Guid Operation { get; set; } = Guid.NewGuid();
        public Guid Order { get; set; }
        public string? Name { get; set; }
        public Guid Inverter { get; set; }
        public int InverterCount { get; set; } = 1;
        public string? Area { get; set; }
        public int? Rows { get; set; }
        public string? Arrangement { get; set; }
        public string? Shade { get; set; }
        public int Version { get; set; }
    }

    [BindProperty] public Fields Input { get; set; } = new();
    [BindProperty] public IFormFile? Plant { get; set; }
    public Guid? Id { get; private set; }
    public Guid? Order { get; private set; }
    public IReadOnlyList<SolarEngineeringOption> Orders { get; private set; } = [];
    public IReadOnlyList<SolarEngineeringOption> Inverters { get; private set; } = [];
    public SolarLayoutView? Existing { get; private set; }
    public SolarLayoutOrigin? Origin { get; private set; }
    public SolarLayoutSnapshot? Preview { get; private set; }
    public string Base => $"{Request.PathBase}/projeto-tecnico";
    public string Back => Id.HasValue ? $"{Base}/{Id:D}" : Order.HasValue ? List($"{Base}", Order.Value) : Base;
    public string FormAddress => Id.HasValue ? $"{Back}/editar" : Order.HasValue ? List($"{Base}/novo", Order.Value) : $"{Base}/novo";
    public string PreviewAddress => QueryHelpers.AddQueryString(FormAddress, "handler", "Prever");
    private static string List(string address, Guid order) => QueryHelpers.AddQueryString(address, "ordem", order.ToString("D"));

    private async Task LoadAsync(Guid? id, Guid? order, CancellationToken ct)
    {
        service.Require();
        Id = id;
        if (id.HasValue) Existing = await service.ReadLayoutAsync(id.Value, ct);
        Order = Existing?.Order ?? order;
        Orders = await service.LayoutOrdersAsync(ct);
        Inverters = await service.InvertersAsync(ct);
        if (Order.HasValue && Orders.Any(item => item.Id == Order))
            Origin = await service.LayoutOriginAsync(Order.Value, ct);
    }

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, Guid? ordem, CancellationToken ct)
    {
        await LoadAsync(id, ordem, ct);
        if (Existing is { } row)
        {
            if (!row.Active || row.ApprovedAt.HasValue || Origin is null) return LocalRedirect(Back);
            var plan = row.Snapshot;
            Input = new() { Operation = row.Id, Order = row.Order, Name = row.Name, Inverter = plan.Inverter, InverterCount = plan.InverterCount,
                Area = SolarNumber.Format(plan.Area), Rows = plan.Rows, Arrangement = plan.Arrangement, Shade = plan.Shade, Version = row.Version };
        }
        else if (Order.HasValue)
        {
            if (Origin is null)
            {
                try { await service.LayoutOriginAsync(Order.Value, ct); }
                catch (InvalidData error) { return FormError(error.Message); }
                return FormError("O arranjo desta operação já está reservado para a proposta.");
            }
            Input.Order = Order.Value;
            Input.Area = SolarNumber.Format(Origin.AvailableArea);
        }
        return Page();
    }

    public Task<IActionResult> OnPostAsync([FromRoute] Guid? id, Guid? ordem, CancellationToken ct) => SubmitAsync(id, ordem, false, ct);
    public Task<IActionResult> OnPostPreverAsync([FromRoute] Guid? id, Guid? ordem, CancellationToken ct) => SubmitAsync(id, ordem, true, ct);

    private async Task<IActionResult> SubmitAsync(Guid? id, Guid? ordem, bool preview, CancellationToken ct)
    {
        await LoadAsync(id, ordem, ct);
        try
        {
            if (!ModelState.IsValid || Order.HasValue && Order.Value != Input.Order)
                throw new InvalidData("Confira a operação de origem e os dados do arranjo.");
            var data = new SolarLayoutInput(Input.Operation, Input.Order, Input.Name, Input.Inverter, Input.InverterCount,
                SolarNumber.Parse(Input.Area, "área"), Input.Rows ?? 0, Input.Arrangement, Input.Shade, Input.Version);
            if (preview)
            {
                Preview = await service.PreviewLayoutAsync(id, data, ct);
                return Page();
            }
            var plan = await SolarUnitFormModel.ReadAttachmentAsync(Plant, ct);
            var saved = await service.SaveLayoutAsync(id, data, plan, ct);
            return Saved("/SolarLayouts", saved, "Arranjo salvo para revisão.");
        }
        catch (InvalidData error) { return FormError(error.Message); }
        catch (ConcurrentEdit error) { return FormError(error.Message, 409); }
    }
}
