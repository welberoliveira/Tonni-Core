using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class RentalMaintenanceFormModel(RentalMaintenanceService service) : RecordForm
{
    public sealed class Fields
    {
        public Guid Operation { get; set; } = Guid.NewGuid();
        public Guid Asset { get; set; }
        public Guid? Inspection { get; set; }
        public DateOnly? Starts { get; set; }
        public DateOnly? Expected { get; set; }
        public Guid Responsible { get; set; }
        public string? Reason { get; set; }
        public string? Notes { get; set; }
        public int Version { get; set; }
    }

    [BindProperty] public Fields Input { get; set; } = new();
    public RentalMaintenanceView? Existing { get; private set; }
    public IReadOnlyList<RentalOption> Assets { get; private set; } = [];
    public IReadOnlyList<RentalOption> People { get; private set; } = [];
    public IReadOnlyList<RentalOption> Inspections { get; private set; } = [];
    public Guid? Id { get; private set; }
    public Guid? AssetSource { get; private set; }
    public Guid? InspectionSource { get; private set; }
    public string Base => $"{Request.PathBase}/manutencao";
    public string Back { get; private set; } = "";
    public string FormAddress => QueryHelpers.AddQueryString(Id is Guid id ? $"{Base}/{id:D}/editar" : $"{Base}/novo", new Dictionary<string, string?>
    { ["voltar"] = Back, ["equipamento"] = AssetSource?.ToString("D"), ["vistoria"] = InspectionSource?.ToString("D") });

    private async Task LoadAsync(Guid? id, Guid? asset, Guid? inspection, string? voltar, CancellationToken ct)
    {
        service.Require(manage: true);
        Id = id;
        AssetSource = id is null ? asset : null;
        InspectionSource = id is null ? inspection : null;
        Back = LocalReturn(voltar, "/manutencao", "/disponibilidade", "/cadastros", "/operacao/vistorias") ?? (id.HasValue ? $"{Base}/{id:D}" : Base);
        if (id.HasValue) Existing = await service.ReadAsync(id.Value, ct);
        Assets = await service.AssetOptionsAsync(Existing?.Record.AssetId, ct);
        if (AssetSource.HasValue && !Assets.Any(item => item.Id == AssetSource)) throw new MissingRecord();
        Inspections = await service.InspectionOptionsAsync(Existing?.Record.AssetId ?? AssetSource, Existing?.Record.InspectionId ?? InspectionSource ?? Input.Inspection, ct);
        if (InspectionSource.HasValue && !Inspections.Any(item => item.Id == InspectionSource)) throw new MissingRecord();
        People = await service.PeopleAsync(ct);
    }

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, Guid? equipamento, Guid? vistoria, string? voltar, CancellationToken ct)
    {
        await LoadAsync(id, equipamento, vistoria, voltar, ct);
        if (Existing is { Record: var row })
        {
            if (row.Finished.HasValue) return LocalRedirect(Back);
            Input = new() { Asset = row.AssetId, Inspection = row.InspectionId, Reason = row.Reason, Starts = row.Starts, Expected = row.Expected,
                Responsible = row.ResponsibleId, Notes = row.Notes, Version = row.Version };
        }
        else Input = new() { Asset = AssetSource ?? Guid.Empty, Inspection = InspectionSource, Starts = RentalAvailability.Today, Responsible = service.Actor };
        return Page();
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] Guid? id, Guid? equipamento, Guid? vistoria, string? voltar, CancellationToken ct)
    {
        await LoadAsync(id, equipamento, vistoria, voltar, ct);
        try
        {
            if (!ModelState.IsValid || AssetSource.HasValue && AssetSource != Input.Asset || InspectionSource.HasValue && InspectionSource != Input.Inspection)
                throw new InvalidData("Confira os dados e o vínculo de origem da manutenção.");
            var key = await service.SaveAsync(id, new(Input.Operation, Input.Asset, Input.Inspection, Input.Reason,
                Input.Starts, Input.Expected, Input.Responsible, Input.Notes, Input.Version), ct);
            TempData["RegistroSalvo"] = "Manutenção salva.";
            return LocalRedirect(id.HasValue ? Back : QueryHelpers.AddQueryString($"{Base}/{key:D}", "voltar", Back));
        }
        catch (InvalidData error) { return FormError(error.Message); }
        catch (ConcurrentEdit error) { return FormError(error.Message, 409); }
    }
}
