using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class SecurityOccurrenceFormModel(SecurityOperations service, SecurityAssets assets) : SecurityRecordForm
{
    [BindProperty] public OccurrenceInput Input { get; set; } = new(Guid.Empty, null, "", "Normal", null, null);
    [BindProperty] public string? LocalDate { get; set; }
    [BindProperty(SupportsGet = true, Name = "unidade")] public Guid? SiteFilter { get; set; }
    [BindProperty(SupportsGet = true, Name = "equipamento")] public Guid? AssetFilter { get; set; }
    public OccurrenceRow? Detail { get; private set; }
    public IReadOnlyList<SecurityOption> Sites { get; private set; } = [];
    public IReadOnlyList<SecurityOption> Systems { get; private set; } = [];
    public IReadOnlyList<SecurityAssetOption> Assets { get; private set; } = [];
    public bool FixedEquipment => Detail is { } row && (row.Reopened || row.Occurrence.OrderId.HasValue);
    public bool FixedSite => FixedEquipment || Detail?.Occurrence.ExternalSource is not null;

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        await LoadAsync(id, ct);
        if (Detail is { } row)
        {
            var item = row.Occurrence;
            if (item.Resolved.HasValue) return RedirectToPage("/SecurityOccurrences", new { id, unidade = SiteFilter });
            Input = new(item.SiteId, item.SystemId, item.Category, item.Priority, item.Occurred, item.Description, item.Version, item.AssetId);
            LocalDate = Ui.DateTimeLocal(item.Occurred);
        }
        else
        {
            if (SiteFilter.HasValue) Input = Input with { SiteId = SiteFilter.Value };
            if (AssetFilter is Guid assetId)
            {
                var asset = (await assets.DetailAsync(assetId, ct)).Asset;
                Input = Input with { SiteId = asset.SiteId, SystemId = asset.SystemId, AssetId = asset.Id };
            }
            LocalDate = Ui.DateTimeLocal(DateTimeOffset.UtcNow);
        }
        return Page();
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        await LoadAsync(id, ct);
        if (!DateTime.TryParseExact(LocalDate, "yyyy-MM-ddTHH:mm", System.Globalization.CultureInfo.InvariantCulture,
            System.Globalization.DateTimeStyles.None, out var local)) return FormError("Informe a data e hora da ocorrência.");
        return await PersistAsync(() => service.SaveOccurrenceAsync(id, Input with { Occurred = Ui.LocalTime(local) }, ct),
            "/SecurityOccurrences", "Ocorrência salva.");
    }

    private async Task LoadAsync(Guid? id, CancellationToken ct)
    {
        service.Require();
        if (id.HasValue) Detail = await service.OccurrenceAsync(id.Value, ct);
        if (!FixedEquipment) Assets = await assets.OptionsAsync(ct, Detail?.Occurrence.AssetId);
        if (FixedSite) return;
        Sites = await service.SiteOptionsAsync(ct);
        Systems = await service.SystemOptionsAsync(ct);
    }
}
