using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class SolarSourceFormModel(SolarEngineering service) : RecordForm
{
    public sealed class Fields
    {
        public Guid Operation { get; set; } = Guid.NewGuid();
        public string? Location { get; set; }
        public string Provider { get; set; } = SolarEngineering.Pvgis;
        public string? SourceVersion { get; set; }
        public string? Note { get; set; }
        public string? Latitude { get; set; }
        public string? Longitude { get; set; }
        public string? Tilt { get; set; }
        public string? Azimuth { get; set; }
        public string? Loss { get; set; } = "14";
        public string? Irradiation { get; set; }
        public string? Yield { get; set; }
        public DateOnly? ReferenceDay { get; set; } = DateOnly.FromDateTime(DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(-3)).Date);
        public int Version { get; set; }
    }
    [BindProperty] public Fields Input { get; set; } = new();
    [BindProperty] public string? Proof { get; set; }
    public Guid? Id { get; private set; }
    public SolarResourceValues? Preview { get; private set; }
    public string Back => $"{Request.PathBase}/irradiancia" + (Id.HasValue ? $"/{Id:D}" : "");
    public string FormAddress => Id.HasValue ? $"{Back}/editar" : $"{Back}/novo";

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        service.Require(manage: true);
        Id = id;
        if (id is Guid key)
        {
            var row = await service.ReadSourceAsync(key, ct);
            if (!row.Active) return LocalRedirect(Back);
            var values = row.Values;
            Input = new() { Operation = key, Version = row.Version, Location = values.Location, Provider = values.Provider,
                SourceVersion = values.SourceVersion, Note = values.Note, Latitude = SolarNumber.Format(values.Latitude),
                Longitude = SolarNumber.Format(values.Longitude), Tilt = SolarNumber.Format(values.Tilt), Azimuth = SolarNumber.Format(values.Azimuth),
                Loss = SolarNumber.Format(values.Loss), Irradiation = SolarNumber.Format(values.Irradiation), Yield = SolarNumber.Format(values.SpecificYield),
                ReferenceDay = values.ReferenceDay };
        }
        else
        {
            var design = await service.DesignDefaultsAsync(ct);
            Input.Loss = SolarNumber.Format(design.Loss) ?? Input.Loss;
            Input.Irradiation = SolarNumber.Format(design.AnnualIrradiation());
        }
        return Page();
    }

    public Task<IActionResult> OnPostAsync([FromRoute] Guid? id, CancellationToken ct) => SubmitAsync(id, false, ct);
    public Task<IActionResult> OnPostPreverAsync([FromRoute] Guid? id, CancellationToken ct) => SubmitAsync(id, true, ct);

    private async Task<IActionResult> SubmitAsync(Guid? id, bool preview, CancellationToken ct)
    {
        service.Require(manage: true);
        Id = id;
        try
        {
            if (!ModelState.IsValid) throw new InvalidData("Confira os dados da fonte de geração.");
            var input = new SolarResourceInput(Input.Operation, Input.Location, Input.Provider, Input.SourceVersion, Input.Note,
                ClimateMonitoringFields.Decimal(Input.Latitude, "latitude"), ClimateMonitoringFields.Decimal(Input.Longitude, "longitude"),
                SolarNumber.Parse(Input.Tilt, "inclinação"), SolarNumber.Parse(Input.Azimuth, "azimute"), SolarNumber.Parse(Input.Loss, "perdas"),
                SolarNumber.Parse(Input.Yield, "geração por kWp"), SolarNumber.Parse(Input.Irradiation, "irradiação"), Input.ReferenceDay, Input.Version);
            if (preview)
            {
                var result = await service.PreviewSourceAsync(id, input, ct);
                Preview = result.Values;
                Proof = result.Proof;
                ModelState.Remove(nameof(Proof));
                return Page();
            }
            return Saved("/SolarSources", await service.SaveSourceAsync(id, input, Proof, ct), "Fonte de geração salva.");
        }
        catch (InvalidData error) { return FormError(error.Message); }
        catch (ConcurrentEdit error) { return FormError(error.Message, 409); }
        catch (ExternalUnavailable error) { return FormError(error.Message, 503); }
    }
}
