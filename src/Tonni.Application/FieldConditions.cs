using System.Globalization;
using Tonni.Modules;

namespace Tonni.Application;

internal static class FieldConditions
{
    public const string Always = "Sempre";
    public const string Filled = "Campo preenchido";
    public const string EqualsValue = "Valor igual";
    public static IReadOnlyList<string> Choices { get; } = [Always, Filled, EqualsValue];

    public static (string? Field, string? Value) Validate(Stage stage, string? condition, string? field, string? value)
    {
        if (condition is null || !Choices.Contains(condition)) throw new InvalidData("Selecione uma condição.");
        if (condition == Always) return (null, null);
        var selected = stage.Fields.FirstOrDefault(item => item.Key == field) ?? throw new InvalidData("Selecione um campo da etapa escolhida.");
        return (selected.Key, condition == EqualsValue ? Normalize(stage, selected.Key, CompanyService.Text(value, "Valor esperado", 180)) : null);
    }

    public static Dictionary<string, string> Example(Stage stage, string? field, string? sample) =>
        field is not null && !string.IsNullOrWhiteSpace(sample) ? new() { [field] = Normalize(stage, field, sample) } : [];

    public static bool Matches(Stage stage, string condition, string? field, string? expected, IReadOnlyDictionary<string, string> values)
    {
        var value = field is null ? null : values.GetValueOrDefault(field);
        return condition switch
        {
            Always => true,
            Filled => !string.IsNullOrWhiteSpace(value),
            EqualsValue => value is not null && expected is not null && Equal(stage.Fields.FirstOrDefault(item => item.Key == field)?.Kind, value, expected),
            _ => false
        };
    }

    private static bool Equal(string? kind, string actual, string expected)
    {
        if (kind is "decimal" or "money" or "integer")
            return decimal.TryParse(actual, NumberStyles.Number, CultureInfo.InvariantCulture, out var left)
                && decimal.TryParse(expected, NumberStyles.Number, CultureInfo.InvariantCulture, out var right) && left == right;
        if (kind == "check") return (actual is "true" or "on") && (expected is "true" or "on");
        return actual.Equals(expected, StringComparison.OrdinalIgnoreCase);
    }

    private static string Normalize(Stage stage, string field, string value) => WorkService.ValidateFields(
        stage with { Fields = stage.Fields.Where(item => item.Key == field).ToArray() }, new Dictionary<string, string?> { [field] = value })[field];
}
