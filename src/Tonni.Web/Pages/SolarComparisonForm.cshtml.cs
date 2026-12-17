using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class SolarComparisonFormModel(SolarEngineering service) : RecordForm
{
    public sealed class OptionFields
    {
        public Guid? Scenario { get; set; }
        public string? Investment { get; set; }
        public string? AnnualCost { get; set; }
    }

    public sealed class Fields
    {
        public Guid Operation { get; set; } = Guid.NewGuid();
        public Guid Order { get; set; }
        public string? Name { get; set; }
        public int Years { get; set; } = 25;
        public string? Tariff { get; set; }
        public string? TariffChange { get; set; }
        public string? Degradation { get; set; }
        public string? Note { get; set; }
        public int Version { get; set; }
        public List<OptionFields> Options { get; set; } = Enumerable.Range(0, SolarEngineering.MaxCompared).Select(_ => new OptionFields()).ToList();
    }

    [BindProperty] public Fields Input { get; set; } = new();
    public Guid? Id { get; private set; }
    public Guid? Order { get; private set; }
    public SolarSizingOrigin? Origin { get; private set; }
    public IReadOnlyList<SolarEngineeringOption> Orders { get; private set; } = [];
    public IReadOnlyList<SolarEngineeringOption> Options { get; private set; } = [];
    public SolarComparisonSnapshot? Preview { get; private set; }
    public string Base => $"{Request.PathBase}/cenarios";
    private string AddressFor(string address) => Order.HasValue ? QueryHelpers.AddQueryString(address, "ordem", Order.Value.ToString("D")) : address;
    public string Back => Id.HasValue ? $"{Base}/{Id:D}" : AddressFor(Base);
    public string FormAddress => Id.HasValue ? $"{Back}/editar" : AddressFor($"{Base}/novo");
    public string PreviewAddress => QueryHelpers.AddQueryString(FormAddress, "handler", "Prever");

    private async Task<SolarComparisonView?> LoadAsync(Guid? id, Guid? order, CancellationToken ct)
    {
        Id = id;
        var existing = id.HasValue ? await service.ReadComparisonAsync(id.Value, ct) : null;
        Order = existing?.Order ?? order;
        if (Order.HasValue)
        {
            Options = await service.ComparisonScenariosAsync(Order.Value, ct);
            if (Options.Count >= 2) Origin = await service.ReadSizingOriginAsync(Order.Value, ct);
        }
        else Orders = await service.ComparisonOrdersAsync(ct);
        return existing;
    }

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, Guid? ordem, CancellationToken ct)
    {
        var existing = await LoadAsync(id, ordem, ct);
        if (existing is not null)
        {
            if (!existing.Active || existing.Confirmed || Origin is null) return LocalRedirect(Back);
            var basis = existing.Snapshot.Basis;
            Input = new() { Operation = existing.Id, Order = existing.Order, Name = existing.Name, Years = basis.Years,
                Tariff = SolarNumber.Format(basis.TariffOverride), TariffChange = SolarNumber.Format(basis.TariffChange),
                Degradation = SolarNumber.Format(basis.Degradation), Note = basis.Note, Version = existing.Version };
            for (var i = 0; i < existing.Snapshot.Options.Count; i++)
            {
                var option = existing.Snapshot.Options[i];
                Input.Options[i] = new() { Scenario = option.Id, Investment = SolarNumber.Format(option.Investment), AnnualCost = SolarNumber.Format(option.AnnualCost) };
            }
        }
        else if (Order.HasValue)
        {
            Input.Order = Order.Value;
            if (Origin is null) return FormError("Confira ao menos dois dimensionamentos ativos da operação antes de criar o comparativo.");
        }
        return Page();
    }

    public Task<IActionResult> OnPostAsync([FromRoute] Guid? id, Guid? ordem, CancellationToken ct) => SubmitAsync(id, ordem, false, ct);
    public Task<IActionResult> OnPostPreverAsync([FromRoute] Guid? id, Guid? ordem, CancellationToken ct) => SubmitAsync(id, ordem, true, ct);

    private async Task<IActionResult> SubmitAsync(Guid? id, Guid? ordem, bool preview, CancellationToken ct)
    {
        await LoadAsync(id, ordem, ct);
        var rows = Input.Options.Take(SolarEngineering.MaxCompared).ToList();
        try
        {
            if (!ModelState.IsValid || Origin is null || Input.Order != Order || Input.Options.Count > SolarEngineering.MaxCompared)
                throw new InvalidData("Confira a operação e os dados do comparativo.");
            if (rows.Any(row => !row.Scenario.HasValue && (!string.IsNullOrWhiteSpace(row.Investment) || !string.IsNullOrWhiteSpace(row.AnnualCost))))
                throw new InvalidData("Selecione um cenário para cada alternativa com valores informados.");
            var assumptions = new SolarComparisonInput(Input.Operation, Input.Order, Input.Name, Input.Years, SolarNumber.Parse(Input.Tariff, "tarifa simulada"),
                SolarNumber.Parse(Input.TariffChange, "variação anual da tarifa") ?? 0, SolarNumber.Parse(Input.Degradation, "redução da geração") ?? 0,
                Input.Note, rows.Where(row => row.Scenario.HasValue).Select(row => new SolarComparisonOptionInput(row.Scenario!.Value,
                    SolarNumber.Parse(row.Investment, "investimento"), SolarNumber.Parse(row.AnnualCost, "custo anual"))).ToArray(), Input.Version);
            if (preview)
            {
                Preview = await service.PreviewComparisonAsync(id, assumptions, ct);
                return Page();
            }
            return Saved("/SolarComparisons", await service.SaveComparisonAsync(id, assumptions, ct), "Comparativo salvo para conferência.");
        }
        catch (InvalidData error) { return FormError(error.Message); }
        catch (ConcurrentEdit error) { return FormError(error.Message, 409); }
        finally
        {
            Input.Options = rows;
            while (Input.Options.Count < SolarEngineering.MaxCompared) Input.Options.Add(new());
        }
    }
}
