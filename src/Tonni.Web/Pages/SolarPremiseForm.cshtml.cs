using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class SolarPremiseFormModel(SolarSales sales, SolarEngineering engineering) : RecordForm
{
    public sealed class Fields
    {
        public Guid Operation { get; set; } = Guid.NewGuid();
        public Guid Unit { get; set; }
        public string? Name { get; set; }
        public string? MonthlyUsage { get; set; }
        public string? Tariff { get; set; }
        public DateOnly? ReferenceFrom { get; set; }
        public DateOnly? ReferenceUntil { get; set; }
        public DateOnly? TariffDay { get; set; }
        public string? TargetPercent { get; set; } = "100";
        public int Version { get; set; }
    }
    [BindProperty] public Fields Input { get; set; } = new();
    [BindProperty] public IFormFile? Bill { get; set; }
    public SolarPremiseView? Existing { get; private set; }
    public SolarPremiseValues? Preview { get; private set; }
    public IReadOnlyList<SolarUnitOption> Units { get; private set; } = [];
    public Guid? Id { get; private set; }
    public Guid? Origin { get; private set; }
    public bool FixedUnit => Id.HasValue || Origin.HasValue;
    public string Base => $"{Request.PathBase}/consumo";
    public string Back => Id.HasValue ? $"{Base}/{Id:D}" : Origin.HasValue ? $"{Base}?unidade={Origin:D}" : Base;
    public string FormAddress => Id.HasValue ? $"{Base}/{Id:D}/editar" : Origin is Guid key
        ? QueryHelpers.AddQueryString($"{Base}/novo", "unidade", key.ToString("D")) : $"{Base}/novo";

    private async Task LoadAsync(Guid? id, Guid? origin, CancellationToken ct)
    {
        sales.Require(financial: true);
        Id = id;
        Origin = id is null ? origin : null;
        Units = await sales.UnitOptionsAsync(ct);
        if (id is Guid key) Existing = await sales.ReadPremiseAsync(key, ct);
        if (Origin is Guid scope && !Units.Any(item => item.Id == scope)) throw new MissingRecord();
    }

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, Guid? unidade, CancellationToken ct)
    {
        await LoadAsync(id, unidade, ct);
        if (Existing is { Record: var row })
        {
            if (!row.Active) return LocalRedirect(Back);
            Input = new() { Operation = row.Id, Unit = row.UnitId, Name = row.Name, MonthlyUsage = SolarNumber.Format(row.MonthlyUsage),
                Tariff = SolarNumber.Format(row.Tariff), ReferenceFrom = row.ReferenceFrom, ReferenceUntil = row.ReferenceUntil,
                TariffDay = row.TariffDay, TargetPercent = SolarNumber.Format(row.TargetPercent), Version = row.Version };
        }
        else
        {
            if (Origin.HasValue) Input.Unit = Origin.Value;
            Input.Tariff = SolarNumber.Format((await engineering.DesignDefaultsAsync(ct)).Tariff);
        }
        return Page();
    }

    public Task<IActionResult> OnPostAsync([FromRoute] Guid? id, Guid? unidade, CancellationToken ct) => SubmitAsync(id, unidade, false, ct);
    public Task<IActionResult> OnPostPreverAsync([FromRoute] Guid? id, Guid? unidade, CancellationToken ct) => SubmitAsync(id, unidade, true, ct);

    private async Task<IActionResult> SubmitAsync(Guid? id, Guid? unit, bool preview, CancellationToken ct)
    {
        await LoadAsync(id, unit, ct);
        try
        {
            if (!ModelState.IsValid || Origin.HasValue && Origin.Value != Input.Unit || Existing is { } current && current.Record.UnitId != Input.Unit)
                throw new InvalidData("Confira os dados e a unidade de origem.");
            var input = new SolarPremiseInput(Input.Operation, Input.Unit, Input.Name, SolarNumber.Parse(Input.MonthlyUsage, "consumo médio"),
                SolarNumber.Parse(Input.Tariff, "tarifa"), Input.ReferenceFrom, Input.ReferenceUntil, Input.TariffDay,
                SolarNumber.Parse(Input.TargetPercent, "meta de compensação"), Input.Version);
            if (preview)
            {
                if (Existing is { } row && row.Record.Version != Input.Version) throw new ConcurrentEdit();
                Preview = await sales.PreviewPremiseAsync(input, ct);
                return Page();
            }
            var saved = await sales.SavePremiseAsync(id, input, await SolarUnitFormModel.ReadAttachmentAsync(Bill, ct), ct);
            return Saved("/SolarPremises", saved, "Premissas salvas para conferência.");
        }
        catch (InvalidData error) { return FormError(error.Message); }
        catch (ConcurrentEdit error) { return FormError(error.Message, 409); }
    }
}

internal static class SolarNumber
{
    internal static string? Format(decimal? value) => value?.ToString("0.#####", System.Globalization.CultureInfo.GetCultureInfo("pt-BR"));
    internal static decimal? Parse(string? value, string label) => string.IsNullOrWhiteSpace(value) ? null : CommercialNumber.Parse(value, label);
}
