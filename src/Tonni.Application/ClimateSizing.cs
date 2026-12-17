using System.Collections.ObjectModel;
using System.Globalization;

namespace Tonni.Application;

public sealed record ClimateAirSizingInput(decimal? Area, decimal? Length, decimal? Width, decimal? Ceiling,
    int? Occupants, string? Sun, int? DeviceCount, decimal? DeviceWatts, decimal? OtherHeatWatts);
public sealed record ClimateAirSizingResult(decimal Area, decimal AreaLoad, decimal OccupantLoad, decimal EquipmentLoad,
    decimal BtuPerHour, decimal Kilowatts, int? NominalCapacity, IReadOnlyList<ClimateChoice> MatchingModels);

public sealed record ClimateColdRoomInput(decimal? Length, decimal? Width, decimal? Height, string? Insulation,
    decimal? Outside, decimal? Inside, ClimateColdRoomSettings? Settings = null, ClimateColdProductInput? Product = null,
    ClimateColdInternalInput? Internal = null);
public sealed record ClimateColdRoomSettings(decimal? ThicknessMm, decimal? Conductivity, decimal? FloorTemperature,
    decimal? OutdoorHumidity, decimal? IndoorHumidity, string? DoorUse, decimal? AirChanges, decimal? CompressorHours, decimal? Margin);
public sealed record ClimateColdProductInput(string? Profile, decimal? DailyMass, decimal? StoredMass,
    decimal? EntryTemperature, decimal? TargetTemperature, decimal? CoolingHours, decimal? FreezingPoint,
    decimal? SpecificHeatAbove, decimal? SpecificHeatBelow, decimal? LatentHeat, decimal? RespirationRate);
public sealed record ClimateColdInternalInput(decimal? FanPower, string? FanUnit, decimal? FanHours,
    decimal? LightingWatts, decimal? LightingHours, int? People, decimal? PeopleHours);
public sealed record ClimateColdRoomResult(decimal Volume, decimal EnvelopeArea, decimal UValue, decimal OutdoorHumidity,
    decimal IndoorHumidity, decimal AirChanges, bool EstimatedAirChanges, decimal CompressorHours, decimal? CoolingHours, decimal MarginPercent,
    decimal TransmissionWatts, decimal InfiltrationWatts, decimal ProductWatts, decimal FanWatts, decimal LightingWatts,
    decimal PeopleWatts, decimal RespirationWatts, decimal RespirationRate, bool EstimatedRespirationRate,
    decimal MarginWatts, decimal BtuPerHour, decimal Kilowatts,
    decimal KilocaloriesPerHour, decimal TonsOfRefrigeration);

internal static class ClimateSizing
{
    private const decimal WattsPerBtuPerHour = .2930711m;
    private const decimal CubicMetersPerCubicFoot = .028316846592m;
    private const decimal KilojoulesPerKilocalorie = 4.184m;
    private const double AtmosphericPressure = 101.325;
    private static readonly CultureInfo Brazilian = CultureInfo.GetCultureInfo("pt-BR");
    private static readonly int[] NominalCapacities = [7000, 9000, 12000, 18000, 22000, 24000, 30000, 36000, 48000, 60000];
    private static readonly (int Volume, decimal Refrigerated, decimal Frozen)[] DoorExchanges =
    [
        (200, 44, 33.5m), (500, 26, 20), (1000, 17.5m, 13.5m), (2000, 12, 9.3m), (5000, 7.2m, 5.6m),
        (20000, 3.5m, 2.6m), (40000, 2.3m, 1.8m)
    ];

    private static readonly IReadOnlyDictionary<string, Food> Foods = new Dictionary<string, Food>(StringComparer.Ordinal)
    {
        ["bovina"] = new("Carne bovina", -1.7m, .843m, .504m, 57.1m),
        ["suina"] = new("Carne suína", -2.2m, .857m, .525m, 58.1m),
        ["frango"] = new("Frango", -2.8m, .821m, .423m, 52.6m),
        ["pescado"] = new("Pescado magro", -2.2m, .903m, .511m, 64.8m),
        ["leite"] = new("Leite integral", -.6m, .929m, .432m, 70m),
        // Upper values from the published ranges. UC Davis rates start in mL CO₂/(kg·h).
        ["mamao"] = new("Mamão", -.9m, .926m, .461m, 70.2m, [(7, FromCarbonDioxide(5)), (10, FromCarbonDioxide(6)),
            (13, FromCarbonDioxide(12)), (15, FromCarbonDioxide(35))]),
        ["banana"] = new("Banana", -.8m, .850m, .485m, 59.3m, [(13, FromCarbonDioxide(30)), (15, FromCarbonDioxide(40)),
            (18, FromCarbonDioxide(60)), (20, FromCarbonDioxide(70))]),
        ["maca"] = new("Maçã", -1.1m, .910m, .473m, 66.9m, [(0, 18.4m), (5, 31.5m), (10, 60.6m), (15, 92.1m), (20, 121.2m)]),
        ["alface"] = new("Alface", -.2m, .977m, .394m, 76.5m, [(0, 50m), (5, 59.2m), (10, 118.8m), (15, 121.2m), (20, 178m)]),
        ["tomate"] = new("Tomate", -.5m, .974m, .428m, 74.8m, [(5, FromCarbonDioxide(4)), (10, FromCarbonDioxide(9)),
            (15, FromCarbonDioxide(14)), (20, FromCarbonDioxide(21)), (25, FromCarbonDioxide(26))]),
        ["batata"] = new("Batata", -.6m, .877m, .461m, 63.1m, [(5, FromCarbonDioxide(8)), (10, FromCarbonDioxide(11)),
            (15, FromCarbonDioxide(16)), (20, FromCarbonDioxide(23))])
    };

    public static IReadOnlyDictionary<string, string> FoodProfiles { get; } =
        new ReadOnlyDictionary<string, string>(Foods.ToDictionary(pair => pair.Key, pair => pair.Value.Label));

    public static ClimateAirSizingResult EstimateAir(ClimateAirSizingInput input)
    {
        if (input.Area.HasValue && (input.Length.HasValue || input.Width.HasValue))
            throw new InvalidData("Informe apenas a área ou as duas dimensões do ambiente.");
        var area = input.Area
            ?? Measure(input.Length, .1m, 1000, "comprimento do ambiente") * Measure(input.Width, .1m, 1000, "largura do ambiente");
        Measure(area, .01m, 1_000_000, "área do ambiente");
        if (input.Ceiling is > 3)
            throw new InvalidData("Para pé-direito acima de 3 m, use uma carga calculada pelo responsável técnico na comparação de capacidade.");
        Measure(input.Ceiling ?? 2.7m, 1, 3, "pé-direito");
        var rate = input.Sun switch
        {
            "sombra" => 600,
            "direto" => 800,
            _ => throw new InvalidData("Escolha a exposição ao sol do ambiente.")
        };
        var people = Measure(input.Occupants ?? 1, 0, 100_000, "ocupação");
        var devices = Measure(input.DeviceCount ?? (input.DeviceWatts.HasValue ? 1 : 0), 0, 10_000, "quantidade de equipamentos");
        if (devices == 0 && input.DeviceWatts is > 0)
            throw new InvalidData("Informe quantos equipamentos têm a potência indicada.");
        var power = devices == 0 ? Measure(input.DeviceWatts ?? 0, 0, 0, "potência por equipamento")
            : Measure(input.DeviceWatts, .01m, 100_000, "potência por equipamento");
        var extra = Measure(input.OtherHeatWatts ?? 0, 0, 1_000_000, "outras fontes de calor");
        var areaLoad = area * rate;
        var occupantsLoad = Math.Max(people - 1, 0) * 600;
        var equipmentLoad = (devices * power + extra) / WattsPerBtuPerHour;
        var btu = areaLoad + occupantsLoad + equipmentLoad;
        var nominal = NominalCapacities.FirstOrDefault(capacity => capacity >= btu);
        return new(Round(area), Round(areaLoad), Round(occupantsLoad), Round(equipmentLoad), decimal.Ceiling(btu * 100) / 100,
            Round(btu * WattsPerBtuPerHour / 1000, 3), nominal > 0 ? nominal : null, []);
    }

    public static ClimateColdRoomResult EstimateColdRoom(ClimateColdRoomInput input)
    {
        var length = Measure(input.Length, .1m, 100, "comprimento da câmara");
        var width = Measure(input.Width, .1m, 100, "largura da câmara");
        var height = Measure(input.Height, .1m, 30, "altura da câmara");
        var outside = Temperature(input.Outside, "temperatura externa");
        var inside = Temperature(input.Inside, "temperatura interna");
        var settings = input.Settings;
        var floor = Temperature(settings?.FloorTemperature ?? outside, "temperatura do lado externo do piso");
        var outdoorsRh = Measure(settings?.OutdoorHumidity ?? 60, 0, 100, "umidade externa");
        var indoorsRh = Measure(settings?.IndoorHumidity ?? (inside < 0 ? 100 : 90), 0, 100, "umidade interna");
        var runHours = Measure(settings?.CompressorHours ?? (inside < 0 ? 18 : 16), 1, 24, "horas diárias do compressor");
        var margin = Measure(settings?.Margin ?? 10, 0, 100, "margem");
        var thickness = Measure(settings?.ThicknessMm ?? 100, 10, 1000, "espessura do isolamento");
        var standardConductivity = input.Insulation switch
        {
            "pu" => .023m, "pir" => .019m, "eps" => .036m, "la" => .043m, "personalizado" => (decimal?)null,
            _ => throw new InvalidData("Escolha o material do isolamento.")
        };
        var u = Measure(settings?.Conductivity ?? standardConductivity, .005m, 5, "condutividade do isolamento") * 1000 / thickness;
        var volume = length * width * height;
        var floorArea = length * width;
        var wallsAndCeiling = floorArea + 2 * height * (length + width);
        var exchange = Exchanges(volume, inside < 0, settings?.DoorUse, settings?.AirChanges);
        var transmission = u * Math.Max(wallsAndCeiling * (outside - inside) + floorArea * (floor - inside), 0) * 24 / runHours;
        var externalAir = Air(outside, outdoorsRh);
        var internalAir = Air(inside, indoorsRh);
        var infiltration = volume * exchange / externalAir.SpecificVolume
            * Math.Max(externalAir.Enthalpy - internalAir.Enthalpy, 0) / (3.6m * runHours);
        var (product, respiration, coolingHours, respirationRate, estimatedRate) = ProductLoad(input.Product, inside);
        respiration *= 24 / runHours;
        var (fans, lights, people) = InternalLoads(input.Internal, inside, runHours);
        var subtotal = transmission + infiltration + product + fans + lights + people + respiration;
        var marginWatts = subtotal * margin / 100;
        var total = subtotal + marginWatts;
        return new(Round(volume), Round(wallsAndCeiling + floorArea), Round(u, 4), outdoorsRh, indoorsRh, Round(exchange),
            settings?.AirChanges is null, runHours, coolingHours, margin, Round(transmission), Round(infiltration),
            Round(product), Round(fans), Round(lights), Round(people), Round(respiration), Round(respirationRate), estimatedRate,
            Round(marginWatts),
            Round(total / WattsPerBtuPerHour), Round(total / 1000, 3), Round(total * 3.6m / KilojoulesPerKilocalorie),
            Round(total / (12000 * WattsPerBtuPerHour), 3));
    }

    private static (decimal Cooling, decimal Respiration, decimal? Hours, decimal Rate, bool EstimatedRate)
        ProductLoad(ClimateColdProductInput? input, decimal inside)
    {
        if (input is null) return (0, 0, null, 0, false);
        var dailyMass = Measure(input.DailyMass ?? 0, 0, 1_000_000, "massa recebida");
        var stock = Measure(input.StoredMass ?? dailyMass, 0, 10_000_000, "massa estocada");
        var key = string.IsNullOrWhiteSpace(input.Profile) ? "personalizado" : input.Profile;
        var profile = Foods.GetValueOrDefault(key);
        if (profile is null && key != "personalizado") throw new InvalidData("Escolha um produto da lista.");
        if (dailyMass == 0 && (input.EntryTemperature.HasValue || input.CoolingHours.HasValue))
            throw new InvalidData("Informe a massa recebida para calcular o resfriamento do produto.");
        var target = Temperature(input.TargetTemperature ?? inside, "temperatura final do produto");
        if (target < inside) throw new InvalidData("A temperatura final do produto deve ser igual ou superior à da câmara.");
        var freeze = input.FreezingPoint ?? profile?.FreezingPoint;
        if (freeze.HasValue) Measure(freeze, -55, 60, "ponto inicial de congelamento");
        var curve = profile?.Respiration;
        var estimatedRate = input.RespirationRate is null && curve is not null && target > freeze && stock > 0;
        var rate = Measure(input.RespirationRate ?? (estimatedRate ? RespirationAt(curve!, target) : 0),
            0, 1_000_000, "taxa de respiração do produto");
        if (rate > 0 && stock == 0)
            throw new InvalidData("Informe a massa estocada para calcular a carga de respiração.");
        if (rate > 0 && freeze.HasValue && target <= freeze)
            throw new InvalidData("Use taxa de respiração zero quando o produto estiver congelado.");
        var respiration = stock * rate / 1000;
        if (dailyMass == 0) return (0, respiration, null, rate, estimatedRate);

        var entry = Temperature(input.EntryTemperature, "temperatura de chegada do produto");
        if (entry <= target)
        {
            if (input.CoolingHours.HasValue) Measure(input.CoolingHours, 1, 24, "prazo de resfriamento do produto");
            return (0, respiration, null, rate, estimatedRate);
        }
        var freezingPoint = Measure(freeze, -55, 60, "ponto inicial de congelamento");
        var above = Math.Max(entry - Math.Max(target, freezingPoint), 0);
        var below = Math.Max(Math.Min(entry, freezingPoint) - target, 0);
        var crossing = entry >= freezingPoint && target < freezingPoint;
        var hours = Measure(input.CoolingHours ?? (crossing ? 12 : 24), 1, 24, "prazo de resfriamento do produto");
        var sensibleAbove = Sensible(above, input.SpecificHeatAbove, profile?.Above, "calor específico acima do congelamento");
        var sensibleBelow = Sensible(below, input.SpecificHeatBelow, profile?.Below, "calor específico abaixo do congelamento");
        var latent = crossing
            ? Measure(input.LatentHeat ?? InKilojoules(profile?.Latent), 0, 1000, "calor latente de congelamento") : 0;
        return (dailyMass * (sensibleAbove + sensibleBelow + latent) / (3.6m * hours), respiration, hours, rate, estimatedRate);
    }

    private static decimal RespirationAt((decimal Temperature, decimal Rate)[] curve, decimal temperature)
    {
        if (temperature < curve[0].Temperature || temperature > curve[^1].Temperature)
            throw new InvalidData("Informe a taxa de respiração do produto para esta temperatura final.");
        for (var i = 1; i < curve.Length; i++)
        {
            var right = curve[i];
            if (temperature > right.Temperature) continue;
            var left = curve[i - 1];
            return left.Rate + (right.Rate - left.Rate) * (temperature - left.Temperature) / (right.Temperature - left.Temperature);
        }
        return curve[^1].Rate;
    }

    private static decimal FromCarbonDioxide(decimal milliliters) => milliliters * 122 * KilojoulesPerKilocalorie / 86.4m;

    private static decimal Sensible(decimal delta, decimal? specified, decimal? standard, string label) =>
        delta == 0 ? 0 : delta * Measure(specified ?? InKilojoules(standard), .01m, 20, label);

    private static decimal? InKilojoules(decimal? value) => value * KilojoulesPerKilocalorie;

    private static (decimal Fans, decimal Lights, decimal People) InternalLoads(ClimateColdInternalInput? input, decimal temperature, decimal compressorHours)
    {
        if (input is null) return (0, 0, 0);
        var fanUnit = input.FanUnit switch
        {
            null or "" or "w" => 1m,
            "cv" => 735.49875m,
            _ => throw new InvalidData("Escolha W ou cv para os ventiladores.")
        };
        var fanPower = Measure(input.FanPower ?? 0, 0, 1_000_000, "potência total dos ventiladores") * fanUnit;
        var bulbs = Measure(input.LightingWatts ?? 0, 0, 1_000_000, "potência total da iluminação");
        var occupants = Measure(input.People ?? 0, 0, 10_000, "número de pessoas");
        var fanHours = Hours(fanPower, input.FanHours ?? (fanPower > 0 ? compressorHours : null), "horas de ventilação por dia");
        var lightHours = Hours(bulbs, input.LightingHours, "horas de iluminação por dia");
        var personHours = Hours(occupants, input.PeopleHours, "horas de permanência das pessoas por dia");
        var heatPerPerson = Math.Max(270 - 6 * temperature, 0);
        return (fanPower * fanHours / compressorHours, bulbs * lightHours / compressorHours,
            occupants * heatPerPerson * personHours / compressorHours);
    }

    private static decimal Hours(decimal quantity, decimal? hours, string label) =>
        Measure(hours ?? (quantity == 0 ? 0 : null), 0, 24, label);

    private static decimal Exchanges(decimal volume, bool frozen, string? use, decimal? entered)
    {
        var factor = use switch
        {
            null or "" or "normal" => 1m,
            "intenso" => 2m,
            "estoque" => .6m,
            _ => throw new InvalidData("Escolha a frequência de abertura da porta.")
        };
        if (entered.HasValue) return Measure(entered, 0, 1000, "trocas de ar por 24 horas");
        var cubicFeet = volume / CubicMetersPerCubicFoot;
        if (cubicFeet < DoorExchanges[0].Volume || cubicFeet > DoorExchanges[^1].Volume)
            throw new InvalidData("Para este volume, informe as trocas de ar por 24 horas nas opções avançadas.");
        for (var index = 1; index < DoorExchanges.Length; index++)
        {
            var upper = DoorExchanges[index];
            if (cubicFeet > upper.Volume) continue;
            var lower = DoorExchanges[index - 1];
            var low = frozen ? lower.Frozen : lower.Refrigerated;
            var high = frozen ? upper.Frozen : upper.Refrigerated;
            return (low + (high - low) * (cubicFeet - lower.Volume) / (upper.Volume - lower.Volume)) * factor;
        }
        throw new InvalidOperationException("A tabela de trocas de ar não cobre o volume validado.");
    }

    private static (decimal Enthalpy, decimal SpecificVolume) Air(decimal temperature, decimal humidity)
    {
        var c = (double)temperature;
        var k = c + 273.15;
        // Hyland–Wexler saturation pressure in pascals, over ice below the triple point and water above it.
        var logSaturation = c < .01
            ? -5674.5359 / k + 6.3925247 - .009677843 * k + 6.2215701e-7 * k * k
                + 2.0747825e-9 * k * k * k - 9.484024e-13 * k * k * k * k + 4.1635019 * Math.Log(k)
            : -5800.2206 / k + 1.3914993 - .048640239 * k + 4.1764768e-5 * k * k
                - 1.4452093e-8 * k * k * k + 6.5459673 * Math.Log(k);
        var vapor = Math.Exp(logSaturation) * (double)humidity / 100_000;
        var ratio = .621945 * vapor / (AtmosphericPressure - vapor);
        var enthalpy = 1.006 * c + ratio * (2501 + 1.86 * c);
        var volume = .287042 * k * (1 + 1.607858 * ratio) / AtmosphericPressure;
        return ((decimal)enthalpy, (decimal)volume);
    }

    private static decimal Temperature(decimal? value, string label) => Measure(value, -55, 60, label);

    private static decimal Measure(decimal? value, decimal min, decimal max, string label) =>
        value is decimal number && number >= min && number <= max ? number
            : throw new InvalidData(string.Create(Brazilian, $"Informe um valor válido para {label}, entre {min:0.#####} e {max:0.#####}."));

    private static decimal Round(decimal value, int digits = 2) => decimal.Round(value, digits, MidpointRounding.AwayFromZero);

    private sealed record Food(string Label, decimal FreezingPoint, decimal Above, decimal Below, decimal Latent,
        (decimal Temperature, decimal Rate)[]? Respiration = null);
}
