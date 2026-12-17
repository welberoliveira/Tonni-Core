using Tonni.Modules;

namespace Tonni.Application;

public sealed record ClimateCapacityInput(decimal? Area, int? Occupants, decimal? Load);
public sealed record ClimateCapacityResult(decimal Area, int Occupants, decimal Load, decimal LoadPerArea, decimal? LoadPerPerson,
    IReadOnlyList<ClimateChoice> MatchingModels);
public sealed record ClimateConsumptionInput(decimal? Power, decimal? ComparedPower, decimal? Hours, int? Days, decimal? Tariff);
public sealed record ClimateConsumptionResult(decimal Consumption, decimal? ComparedConsumption, decimal? Cost, decimal? ComparedCost);
public sealed record ClimateTravelInput(decimal? Distance, decimal? ComparedDistance, decimal? Rate, decimal? Fees, bool ReturnTrip);
public sealed record ClimateTravelResult(decimal TotalDistance, decimal? ComparedDistance, decimal Rate, decimal Fees, decimal Cost,
    decimal? ComparedCost, bool UsedBranchRate);

public sealed class ClimateCalculators(Access access, Product product, ClimateAssets assets, ClimateCosts costs)
{
    public static IReadOnlyList<string> Refrigerants => ClimateSaturation.Fluids;
    public static IReadOnlyDictionary<string, string> ColdProductProfiles => ClimateSizing.FoodProfiles;
    public bool CanUseBranchRate => access.Unit.Can(Permission.Finance);

    public void Require()
    {
        if (product.Slug != "climatizacao") throw new MissingRecord();
        access.Require(Permission.Operations);
    }

    public async Task<ClimateCapacityResult> CapacityAsync(ClimateCapacityInput input, CancellationToken ct)
    {
        Require();
        var area = Measure(input.Area, 0.01m, 1_000_000, "área");
        var people = (int)Measure(input.Occupants ?? 0, 0, 100_000, "ocupação");
        var load = Measure(input.Load, 1, 10_000_000, "carga térmica informada");
        return new(area, people, load, Round(load / area), people == 0 ? null : Round(load / people), await MatchingModelsAsync(load, ct));
    }

    public async Task<ClimateAirSizingResult> EstimateAirAsync(ClimateAirSizingInput input, CancellationToken ct)
    {
        Require();
        var estimate = ClimateSizing.EstimateAir(input);
        return estimate with { MatchingModels = await MatchingModelsAsync(estimate.BtuPerHour, ct) };
    }

    public ClimateColdRoomResult EstimateColdRoom(ClimateColdRoomInput input)
    {
        Require();
        return ClimateSizing.EstimateColdRoom(input);
    }

    private async Task<IReadOnlyList<ClimateChoice>> MatchingModelsAsync(decimal load, CancellationToken ct)
    {
        var models = await assets.ModelsAsync(ct);
        return models.Where(model => model.Capacity >= load).OrderBy(model => model.Capacity).ThenBy(model => model.Label).Take(6).ToArray();
    }

    public ClimateConsumptionResult Consumption(ClimateConsumptionInput input)
    {
        Require();
        var power = Measure(input.Power, 0.001m, 100_000, "potência elétrica");
        var hours = Measure(input.Hours, 0.01m, 24, "horas por dia");
        var days = Measure(input.Days, 1, 366, "dias de utilização");
        var kwh = power * hours * days;
        var alternative = input.ComparedPower.HasValue ? Measure(input.ComparedPower, 0.001m, 100_000, "potência alternativa") * hours * days : (decimal?)null;
        var tariff = input.Tariff.HasValue ? Measure(input.Tariff, 0, 1000, "tarifa") : (decimal?)null;
        return new(Round(kwh, 3), Cost(alternative, 1, 3), Cost(kwh, tariff), Cost(alternative, tariff));
    }

    public ClimateSaturationResult Saturation(ClimateSaturationInput input)
    {
        Require();
        return ClimateSaturation.Convert(input);
    }

    public ClimateRefrigerationResult Refrigeration(ClimateRefrigerationInput input)
    {
        Require();
        return ClimateSaturation.LineTemperatures(input);
    }

    public async Task<ClimateTravelResult> TravelAsync(ClimateTravelInput input, CancellationToken ct)
    {
        Require();
        var multiplier = input.ReturnTrip ? 2 : 1;
        var distance = Measure(input.Distance, 0, 100_000, "quilometragem") * multiplier;
        var alternative = input.ComparedDistance.HasValue
            ? Measure(input.ComparedDistance, 0, 100_000, "quilometragem alternativa") * multiplier : (decimal?)null;
        var fees = Measure(input.Fees ?? 0, 0, 1_000_000, "pedágios e outras despesas");
        var rate = input.Rate;
        if (!rate.HasValue && CanUseBranchRate) rate = (await costs.RatesAsync(ct)).Kilometer;
        var value = Measure(rate, 0, 10_000_000_000, "tarifa por quilômetro");
        return new(distance, alternative, value, fees, Round(distance * value + fees),
            alternative.HasValue ? Round(alternative.Value * value + fees) : null, input.Rate is null);
    }

    private static decimal Measure(decimal? value, decimal low, decimal high, string label) =>
        value.HasValue && value >= low && value <= high ? value.Value
            : throw new InvalidData($"Informe um valor válido para {label}, entre {low:N} e {high:N}.");

    private static decimal? Cost(decimal? quantity, decimal? rate, int decimals = 2) =>
        quantity.HasValue && rate.HasValue ? Round(quantity.Value * rate.Value, decimals) : null;

    private static decimal Round(decimal value, int decimals = 2) => decimal.Round(value, decimals, MidpointRounding.AwayFromZero);
}
