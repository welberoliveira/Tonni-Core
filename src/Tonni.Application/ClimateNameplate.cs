using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;

namespace Tonni.Application;

public sealed record ClimateNameplateSuggestion(string? Serial, string? Manufacturer, string? Model, decimal? RatedCapacity,
    string? RatedUnit, int? CapacityBtu, string? Voltage, decimal? Current, string? Refrigerant, Guid? CatalogModelId = null,
    string? CatalogModel = null);

public sealed class ClimateNameplate(ClimateMediaReader media, ClimateAssets assets)
{
    public const string ApiPath = "/api/v1/ativos/equipamentos/ler-plaqueta";

    private const string Number = @"[0-9]+(?:(?:[.,][0-9]{1,3})|(?: [0-9]{3}))*";
    private const string Model = @"(?:MODELO|MODEL(?:\s+(?:NO\.?|NUMBER))?|MOD\.?)";
    private const string Maker = @"(?:FABRICANTE|MARCA|MANUFACTURER|BRAND)";
    private const string Serial = @"(?:N[UÚ]MERO\s+DE\s+SERIE|N[Oº°.]?\s+DE\s+SERIE|SERIE|SERIAL(?:\s+(?:NO\.?|NUMBER))?|S\s*[/.\-]?\s*N\.?)";
    private const string Capacity = @"(?:CAPACIDADE(?:\s+(?:NOMINAL|FRIGORIFICA|DE\s+(?:REFRIGERACAO|RESFRIAMENTO)))?|(?:RATED\s+)?COOLING\s+CAPACITY|CAPACIDAD(?:\s+DE\s+REFRIGERACION)?)";
    private const string Voltage = @"(?:TENSAO(?:\s+NOMINAL)?|(?:RATED\s+)?VOLTAGE|VOLTS?)";
    private const string Current = @"(?:CORRENTE(?:\s+(?:NOMINAL|ELETRICA|DE\s+OPERACAO))?|(?:RATED\s+)?CURRENT|AMPERES?)";
    private const string Refrigerant = @"(?:FLUIDO(?:\s+REFRIGERANTE)?|GAS(?:\s+REFRIGERANTE)?|REFRIGERANTE|REFRIGERANT)";
    private const string FieldBoundary = @"(?=$|[\s:;=])";
    private const string Potential = @"(?<v>[0-9]{2,4}(?:\s*[-/]\s*[0-9]{2,4})?)";
    private static readonly Regex ModelLabel = Label(Model);
    private static readonly Regex MakerLabel = Label(Maker);
    private static readonly Regex SerialLabel = Label(Serial);
    private static readonly Regex CapacityLabel = Label(Capacity);
    private static readonly Regex VoltageLabel = Label(Voltage);
    private static readonly Regex CurrentLabel = Label(Current);
    private static readonly Regex RefrigerantLabel = Label(Refrigerant);
    private static readonly Regex LabelStart = Pattern(@"^(?:" + string.Join("|", Model, Maker, Serial, Capacity, Voltage, Current, Refrigerant) + ")" + FieldBoundary);
    private static readonly Regex EquipmentText = Pattern(@"^[A-Z0-9][A-Z0-9 ._/()+-]*$");
    private static readonly Regex CapacityValue = Pattern(@"(?<![\w.,/-])(?<n>" + Number + @")\s*(?<u>BTU(?:\s*[/]?\s*H)?|TR|KCAL\s*[/]\s*H|HP)\b");
    private static readonly Regex VoltageUnit = Pattern(@"(?<![0-9.,/-])" + Potential + @"\s*V(?:AC)?\b");
    private static readonly Regex BareVoltage = Pattern(@"^" + Potential + @"$");
    private static readonly Regex CurrentValue = Pattern(@"^(?<n>" + Number + @")\s*(?:A|AMPERES?)?$");
    private static readonly Regex RefrigerantValue = Pattern(@"\b(?:R|HFC|HCFC)[ -]*(?<code>[0-9]{2,4}(?:[A-Z]{1,2}|\s+[AB])?)\b");
    private static readonly Regex GroupedInteger = Pattern(@"^[0-9]{1,3}(?<separator>[.,])[0-9]{3}(?:\k<separator>[0-9]{3})*$");
    private static readonly Regex CompactSpaces = Pattern(@"\s+");
    private static readonly Regex VoltageSeparators = Pattern(@"\s*([-/])\s*");

    public bool Available => media.Available(ClimateAssetImports.Photo);

    public async Task<ClimateNameplateSuggestion> ReadAsync(Upload photo, CancellationToken ct)
    {
        assets.Require(ClimateAssets.EquipmentPath, manage: true);
        if (!Available) throw new ExternalUnavailable("A leitura de plaquetas está indisponível neste servidor.");
        var result = Parse(await media.ReadAsync(ClimateAssetImports.Photo, photo, ct));
        if (result.Model is null) return result;
        var match = await assets.FindNameplateModelAsync(result.Model, result.Manufacturer, ct);
        return match is null ? result : result with { CatalogModelId = match.Id, CatalogModel = match.Label };
    }

    public static ClimateNameplateSuggestion Parse(string text)
    {
        var lines = text.Split(['\r', '\n'], StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Select(Normalize).Where(line => line.Length > 0).ToArray();
        var unlabelled = lines.Where((line, index) => !LabelStart.IsMatch(line)
            && (index == 0 || !ExpectsValue(lines[index - 1]))).ToArray();
        var serial = TextValue(lines, SerialLabel, 100);
        var maker = TextValue(lines, MakerLabel, 120);
        var model = TextValue(lines, ModelLabel, 150);

        var labelledCapacity = Capacities(Values(lines, CapacityLabel), allowHp: true).ToArray();
        var capacities = labelledCapacity.Length > 0 ? labelledCapacity : Capacities(unlabelled, allowHp: false).ToArray();
        var btuOptions = capacities.Where(value => value.Unit == "BTU/h").ToArray();
        var capacity = Unique((btuOptions.Length > 0 ? btuOptions : capacities).Select(value => (CapacityReading?)value));
        var btu = capacity is { Unit: "BTU/h", Amount: var amount } && amount == decimal.Truncate(amount) ? (int?)amount : null;

        var labelledVoltage = Values(lines, VoltageLabel).ToArray();
        var voltages = labelledVoltage.Length > 0
            ? VoltageMatches(labelledVoltage, allowBare: true) : VoltageMatches(unlabelled, allowBare: false);
        var current = Unique(Values(lines, CurrentLabel).Select(value => ReadNumber(CurrentValue.Match(value).Groups["n"].Value, groupThousands: false))
            .Where(value => value is >= 0 and <= 100000));
        var refrigerants = Values(lines, RefrigerantLabel).ToArray();
        var refrigerant = Unique((refrigerants.Length > 0 ? refrigerants : unlabelled)
            .SelectMany(line => RefrigerantValue.Matches(line).Select(match => "R-" + match.Groups["code"].Value.Replace(" ", ""))));

        return new(serial, maker, model, capacity?.Amount, capacity?.Unit, btu, Unique(voltages), current, refrigerant);
    }

    private sealed record CapacityReading(decimal Amount, string Unit);

    private static IEnumerable<CapacityReading> Capacities(IEnumerable<string> lines, bool allowHp)
    {
        foreach (var line in lines)
        foreach (Match match in CapacityValue.Matches(line))
        {
            var unit = match.Groups["u"].Value.Replace(" ", "") switch
            {
                "TR" => "TR", "KCAL/H" => "kcal/h", "HP" => "HP", _ => "BTU/h"
            };
            if (unit == "HP" && !allowHp) continue;
            var reading = ReadNumber(match.Groups["n"].Value, groupThousands: unit is "BTU/h" or "kcal/h");
            if (reading is > 0 and <= 10000000) yield return new(reading.Value, unit);
        }
    }

    private static IEnumerable<string> VoltageMatches(IEnumerable<string> lines, bool allowBare)
    {
        foreach (var line in lines)
        {
            var matches = VoltageUnit.Matches(line);
            if (matches.Count == 0 && allowBare)
                matches = BareVoltage.Matches(line);
            foreach (Match match in matches)
                yield return VoltageSeparators.Replace(match.Groups["v"].Value, "$1") + " V";
        }
    }

    private static string? TextValue(string[] lines, Regex label, int limit) =>
        Unique(Values(lines, label).Where(value => value.Length <= limit && EquipmentText.IsMatch(value)));

    private static IEnumerable<string> Values(string[] lines, Regex label)
    {
        for (var index = 0; index < lines.Length; index++)
        {
            var match = label.Match(lines[index]);
            if (!match.Success) continue;
            var value = match.Groups["value"].Value.Trim();
            if (value.Length > 0) yield return value;
            else if (index + 1 < lines.Length && !LabelStart.IsMatch(lines[index + 1]))
                yield return lines[index + 1];
        }
    }

    private static decimal? ReadNumber(string number, bool groupThousands)
    {
        var compact = number.Replace(" ", "");
        var last = compact.LastIndexOfAny(['.', ',']);
        if (last >= 0)
        {
            if (groupThousands && GroupedInteger.IsMatch(compact))
                compact = compact.Replace(".", "").Replace(",", "");
            else
            {
                if (compact.Length - last - 1 is < 1 or > 2) return null;
                var whole = compact[..last];
                if (whole.Contains('.') || whole.Contains(','))
                {
                    if (!GroupedInteger.IsMatch(whole) || whole.Contains(compact[last])) return null;
                    whole = whole.Replace(".", "").Replace(",", "");
                }
                compact = whole + "." + compact[(last + 1)..];
            }
        }
        return decimal.TryParse(compact, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var value) ? value : null;
    }

    private static bool ExpectsValue(string line)
    {
        var match = LabelStart.Match(line);
        return match.Success && line[match.Length..].Trim(' ', ':', '=', ';').Length == 0;
    }

    private static T? Unique<T>(IEnumerable<T> items)
    {
        var distinct = items.Distinct().Take(2).ToArray();
        return distinct.Length == 1 ? distinct[0] : default;
    }

    private static Regex Label(string label) => Pattern("^" + label + FieldBoundary + @"\s*[:;=]?\s*(?<value>.*)$");
    private static Regex Pattern(string pattern) => new(pattern, RegexOptions.CultureInvariant | RegexOptions.Compiled, TimeSpan.FromMilliseconds(150));
    private static string Normalize(string text) => CompactSpaces.Replace(
        new string(text.Normalize(NormalizationForm.FormD).Where(value => CharUnicodeInfo.GetUnicodeCategory(value) != UnicodeCategory.NonSpacingMark)
            .ToArray()).Replace('–', '-').Replace('—', '-').Replace('−', '-').ToUpperInvariant(), " ").Trim();
}

public sealed partial class ClimateAssets
{
    internal async Task<ClimateChoice?> FindNameplateModelAsync(string name, string? manufacturer, CancellationToken ct)
    {
        Require(EquipmentPath);
        var models = Local(db.ClimateModels).AsNoTracking().Where(row => row.Active && (row.Name == name || row.ModelCode == name));
        if (manufacturer is not null) models = models.Where(row => row.Manufacturer == manufacturer);
        var matches = await ModelChoices(models).Take(2).ToArrayAsync(ct);
        return matches.Length == 1 ? matches[0] : null;
    }
}

