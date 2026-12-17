using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class SolarSizingFormModel(SolarEngineering service) : RecordForm
{
    public sealed class Fields
    {
        public Guid Operation { get; set; } = Guid.NewGuid();
        public Guid Order { get; set; }
        public string? Name { get; set; }
        public Guid Module { get; set; }
        public Guid Source { get; set; }
        public string? Area { get; set; }
        public int? Count { get; set; }
        public int Version { get; set; }
    }
    [BindProperty] public Fields Input { get; set; } = new();
    public Guid? Id { get; private set; }
    public Guid? OriginId { get; private set; }
    public SolarSizingOrigin? Origin { get; private set; }
    public SolarSizingView? Existing { get; private set; }
    public SolarSizingSnapshot? Preview { get; private set; }
    public IReadOnlyList<SolarEngineeringOption> Orders { get; private set; } = [];
    public IReadOnlyList<SolarEngineeringOption> Modules { get; private set; } = [];
    public IReadOnlyList<SolarEngineeringOption> Sources { get; private set; } = [];
    public bool FixedOrder => OriginId.HasValue || Id.HasValue;
    public string Base => $"{Request.PathBase}/dimensionamento";
    public string Back => Id.HasValue ? $"{Base}/{Id:D}" : OriginId.HasValue ? $"{Base}?ordem={OriginId:D}" : Base;
    public string FormAddress => Id.HasValue ? $"{Base}/{Id:D}/editar" : OriginId is Guid source
        ? QueryHelpers.AddQueryString($"{Base}/novo", "ordem", source.ToString("D")) : $"{Base}/novo";

    private async Task LoadAsync(Guid? id, Guid? order, CancellationToken ct)
    {
        service.Require();
        Id = id;
        OriginId = id is null ? order : null;
        Orders = await service.SizingOrdersAsync(ct);
        Modules = await service.ModulesAsync(ct);
        Sources = await service.SourcesAsync(ct);
        if (id is Guid key) Existing = await service.ReadSizingAsync(key, ct);
    }

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, Guid? ordem, Guid? modulo, Guid? fonte, CancellationToken ct)
    {
        await LoadAsync(id, ordem, ct);
        if (Existing is { } row)
        {
            if (!row.Active || row.Confirmed) return LocalRedirect(Back);
            Input = new() { Operation = row.Id, Order = row.Order, Name = row.Name, Module = row.Snapshot.Module.Id,
                Source = row.Snapshot.Source.Id, Area = SolarNumber.Format(row.AvailableArea), Count = row.Override, Version = row.Version };
        }
        else
        {
            if (OriginId.HasValue) Input.Order = OriginId.Value;
            if (modulo.HasValue && Modules.Any(item => item.Id == modulo)) Input.Module = modulo.Value;
            else Input.Module = await service.SuggestedModuleAsync(ct) ?? Guid.Empty;
            if (fonte.HasValue && Sources.Any(item => item.Id == fonte)) Input.Source = fonte.Value;
        }
        if (Input.Order != Guid.Empty)
        {
            try { Origin = await service.ReadSizingOriginAsync(Input.Order, ct); }
            catch (InvalidData error) { return FormError(error.Message); }
        }
        return Page();
    }

    public Task<IActionResult> OnPostAsync([FromRoute] Guid? id, Guid? ordem, CancellationToken ct) => SubmitAsync(id, ordem, false, ct);
    public Task<IActionResult> OnPostPreverAsync([FromRoute] Guid? id, Guid? ordem, CancellationToken ct) => SubmitAsync(id, ordem, true, ct);

    private async Task<IActionResult> SubmitAsync(Guid? id, Guid? order, bool preview, CancellationToken ct)
    {
        await LoadAsync(id, order, ct);
        try
        {
            if (!ModelState.IsValid || OriginId.HasValue && OriginId.Value != Input.Order)
                throw new InvalidData("Confira a operação e os dados do cenário.");
            var input = new SolarSizingInput(Input.Operation, Input.Order, Input.Name, Input.Module, Input.Source,
                SolarNumber.Parse(Input.Area, "área"), Input.Count, Input.Version);
            if (preview)
            {
                Preview = await service.PreviewSizingAsync(id, input, ct);
                Origin = await service.ReadSizingOriginAsync(Input.Order, ct);
                return Page();
            }
            return Saved("/SolarSizingDirectory", await service.SaveSizingAsync(id, input, ct), "Cenário salvo para conferência.");
        }
        catch (InvalidData error) { return FormError(error.Message); }
        catch (ConcurrentEdit error) { return FormError(error.Message, 409); }
    }
}
