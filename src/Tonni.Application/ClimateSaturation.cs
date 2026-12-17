using System.Globalization;

namespace Tonni.Application;

public sealed record ClimateSaturationInput(string? Fluid, string? Direction, string? PressureUnit, string? TemperatureUnit,
    string? Basis, decimal? Value, decimal? Altitude = null);
public sealed record ClimateRefrigerationInput(string? Fluid, string? PressureUnit, string? TemperatureUnit, string? Basis,
    decimal? SuctionPressure, decimal? SuctionTemperature, decimal? LiquidPressure, decimal? LiquidTemperature, decimal? Altitude = null);
public sealed record ClimateSaturationRow(decimal Temperature, decimal BubblePressure, decimal DewPressure);
public sealed record ClimateSaturationResult(string Fluid, string Direction, string Unit, decimal Bubble, decimal Dew, decimal Average, decimal? Glide,
    decimal? AtmosphericPressure, IReadOnlyList<ClimateSaturationRow> Nearby);
public sealed record ClimateLineResult(decimal MeasuredTemperature, decimal SaturationTemperature, decimal Difference);
public sealed record ClimateRefrigerationResult(string Fluid, ClimateLineResult? Superheat, ClimateLineResult? Subcooling, decimal? AtmosphericPressure);

public static class ClimateMeasurementUnits
{
    public static IReadOnlyDictionary<string, string> Pressure { get; } = new Dictionary<string, string>(StringComparer.Ordinal)
        { ["bar"] = "bar", ["psi"] = "PSI", ["kgf"] = "kgf/cm²" };
    public static IReadOnlyDictionary<string, string> Temperature { get; } = new Dictionary<string, string>(StringComparer.Ordinal)
        { ["c"] = "°C", ["f"] = "°F" };

    public static (string Pressure, string Temperature) Check(string? pressure, string? temperature)
    {
        if (pressure is null || !Pressure.ContainsKey(pressure) || temperature is null || !Temperature.ContainsKey(temperature))
            throw new InvalidData("Selecione as unidades de pressão e temperatura.");
        return (pressure, temperature);
    }
}

internal static class ClimateSaturation
{
    internal static IReadOnlyList<string> Fluids { get; } = ["R-134a", "R-404A", "R-22", "R-410A", "R-407C", "R-32", "R-290", "R-600a", "R-448A", "R-449A", "R-507A", "R-744"];
    private static readonly Lazy<Dictionary<string, Point[]>> Tables = new(Load);
    private static readonly CultureInfo Portuguese = CultureInfo.GetCultureInfo("pt-BR");
    private readonly record struct Point(double Celsius, double BubblePa, double DewPa);

    private readonly record struct Units(double PascalFactor, bool Fahrenheit, double? AtmospherePa)
    {
        public double InPressure(decimal value) => (double)value * PascalFactor + AtmospherePa.GetValueOrDefault();
        public double InTemperature(decimal value) => Fahrenheit ? ((double)value - 32) / 1.8 : (double)value;
        public double OutTemperature(double celsius) => Fahrenheit ? celsius * 1.8 + 32 : celsius;
        public double OutPressure(double pascal) => (pascal - AtmospherePa.GetValueOrDefault()) / PascalFactor;
        public double TemperatureDifference(double celsius) => Fahrenheit ? celsius * 1.8 : celsius;
        public decimal? Atmosphere => AtmospherePa.HasValue ? Rounded(AtmospherePa.Value / PascalFactor) : null;
    }

    internal static ClimateSaturationResult Convert(ClimateSaturationInput input)
    {
        var table = Find(input.Fluid);
        var units = At(input.PressureUnit, input.TemperatureUnit, input.Basis, input.Altitude);
        if (input.Value is not decimal value) throw new InvalidData("Informe o valor a converter.");
        if (input.Direction == "pressao")
        {
            var pressure = units.InPressure(value);
            var bubble = AtPressure(table, pressure, units, vapor: false);
            var dew = AtPressure(table, pressure, units, vapor: true);
            var middle = (bubble + dew) / 2;
            return new(input.Fluid!, input.Direction, ClimateMeasurementUnits.Temperature[input.TemperatureUnit!],
                Rounded(units.OutTemperature(bubble)), Rounded(units.OutTemperature(dew)), Rounded(units.OutTemperature(middle)),
                Rounded(units.TemperatureDifference(dew - bubble)), units.Atmosphere, Nearby(table, middle, units));
        }
        if (input.Direction != "temperatura") throw new InvalidData("Selecione o sentido da conversão.");
        var temperature = units.InTemperature(value);
        EnsureRange(temperature, table[0].Celsius, table[^1].Celsius, units.OutTemperature, "temperatura");
        var bubblePressure = units.OutPressure(PressureAtTemperature(table, temperature, static point => point.BubblePa));
        var dewPressure = units.OutPressure(PressureAtTemperature(table, temperature, static point => point.DewPa));
        return new(input.Fluid!, input.Direction, ClimateMeasurementUnits.Pressure[input.PressureUnit!],
            Rounded(bubblePressure), Rounded(dewPressure), Rounded((bubblePressure + dewPressure) / 2), null,
            units.Atmosphere, Nearby(table, temperature, units));
    }

    internal static ClimateRefrigerationResult LineTemperatures(ClimateRefrigerationInput input)
    {
        var table = Find(input.Fluid);
        var units = At(input.PressureUnit, input.TemperatureUnit, input.Basis, input.Altitude);
        var superheat = Line(input.SuctionPressure, input.SuctionTemperature, "sucção", true);
        var subcooling = Line(input.LiquidPressure, input.LiquidTemperature, "linha de líquido", false);
        if (superheat is null && subcooling is null) throw new InvalidData("Informe a pressão e a temperatura de pelo menos uma linha.");
        return new(input.Fluid!, superheat, subcooling, units.Atmosphere);

        ClimateLineResult? Line(decimal? pressure, decimal? temperature, string label, bool suction)
        {
            if (!pressure.HasValue && !temperature.HasValue) return null;
            if (pressure is not decimal readPressure || temperature is not decimal readTemperature)
                throw new InvalidData($"Informe a pressão e a temperatura da {label}.");
            var measured = units.InTemperature(readTemperature);
            EnsureRange(measured, -150, 250, units.OutTemperature, $"temperatura medida da {label}");
            var saturation = AtPressure(table, units.InPressure(readPressure), units, vapor: suction);
            var difference = suction ? measured - saturation : saturation - measured;
            return new(Rounded(units.OutTemperature(measured)), Rounded(units.OutTemperature(saturation)), Rounded(units.TemperatureDifference(difference)));
        }
    }

    private static Units At(string? pressure, string? temperature, string? basis, decimal? altitude)
    {
        var selected = ClimateMeasurementUnits.Check(pressure, temperature);
        var factor = selected.Pressure switch { "psi" => 6894.757, "kgf" => 98066.5, _ => 100_000 };
        if (basis is not ("manometrica" or "absoluta")) throw new InvalidData("Selecione a referência da pressão.");
        if (basis == "absoluta") return new(factor, selected.Temperature == "f", null);
        var elevation = (double)altitude.GetValueOrDefault();
        if (elevation is < -500 or > 9000) throw new InvalidData("Informe uma altitude entre −500 e 9.000 metros.");
        var atmosphere = 101325 * Math.Pow(1 - 0.00649 * elevation / 288.14, 5.256);
        return new(factor, selected.Temperature == "f", atmosphere);
    }

    private static double AtPressure(Point[] points, double pressure, Units units, bool vapor)
    {
        Func<Point, double> sample = vapor ? static point => point.DewPa : static point => point.BubblePa;
        var label = vapor ? "pressão na linha de vapor saturado" : "pressão na linha de líquido saturado";
        EnsureRange(pressure, sample(points[0]), sample(points[^1]), units.OutPressure, label);
        return Interpolate(points, Math.Log(pressure), point => Math.Log(sample(point)), static point => point.Celsius);
    }

    private static double PressureAtTemperature(Point[] table, double celsius, Func<Point, double> line) =>
        Math.Exp(Interpolate(table, celsius, static point => point.Celsius, point => Math.Log(line(point))));

    private static double Interpolate(Point[] points, double value, Func<Point, double> coordinate, Func<Point, double> evaluate)
    {
        var upper = Array.FindIndex(points, point => coordinate(point) >= value);
        if (upper == 0) return evaluate(points[0]);
        if (upper == -1) throw new InvalidOperationException("O valor não está na faixa validada da tabela.");
        var lower = points[upper - 1];
        var higher = points[upper];
        var fraction = (value - coordinate(lower)) / (coordinate(higher) - coordinate(lower));
        return evaluate(lower) + fraction * (evaluate(higher) - evaluate(lower));
    }

    private static ClimateSaturationRow[] Nearby(Point[] table, double center, Units units)
    {
        var nearest = Array.FindIndex(table, point => point.Celsius >= center);
        return table.Skip(Math.Clamp(nearest - 2, 0, table.Length - 5)).Take(5)
            .Select(point => new ClimateSaturationRow(Rounded(units.OutTemperature(point.Celsius)),
                Rounded(units.OutPressure(point.BubblePa)), Rounded(units.OutPressure(point.DewPa)))).ToArray();
    }

    private static Point[] Find(string? fluid) => fluid is not null && Tables.Value.TryGetValue(fluid, out var table)
        ? table : throw new InvalidData("Selecione um fluido refrigerante da tabela.");

    private static void EnsureRange(double value, double minimum, double maximum, Func<double, double> display, string name)
    {
        if (value < minimum || value > maximum)
            throw new InvalidData($"A {name} está fora da faixa da tabela ({display(minimum).ToString("0.###", Portuguese)} a {display(maximum).ToString("0.###", Portuguese)}).");
    }

    private static decimal Rounded(double value) => decimal.Round((decimal)value, 2, MidpointRounding.AwayFromZero);

    private static Dictionary<string, Point[]> Load()
    {
        using var stream = typeof(ClimateSaturation).Assembly.GetManifestResourceStream("Tonni.Application.ClimateSaturation.csv")
            ?? throw new InvalidOperationException("A tabela de saturação não foi incorporada à aplicação.");
        using var reader = new StreamReader(stream);
        var found = new Dictionary<string, List<Point>>(StringComparer.Ordinal);
        reader.ReadLine();
        while (reader.ReadLine() is { } line)
        {
            var values = line.Split(',');
            if (!found.TryGetValue(values[0], out var points)) found.Add(values[0], points = []);
            points.Add(new(Decode(values[1]), Decode(values[2]), Decode(values[3])));
        }
        return found.ToDictionary(item => item.Key, item => item.Value.ToArray(), StringComparer.Ordinal);

        static double Decode(string value) => double.Parse(value, CultureInfo.InvariantCulture);
    }
}
