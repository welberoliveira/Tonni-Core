namespace Tonni.Modules;

public static class BrazilianTaxDocument
{
    public static string? Normalize(string? value, bool allowRoot = false)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Any(ch => !char.IsAsciiLetterOrDigit(ch) && ch is not ('.' or '-' or '/' or ' ')))
            return null;
        var normalized = string.Concat(value.Where(char.IsAsciiLetterOrDigit)).ToUpperInvariant();
        return normalized.Length switch
        {
            8 when allowRoot => normalized,
            11 when normalized.All(char.IsAsciiDigit) => normalized,
            14 when char.IsAsciiDigit(normalized[12]) && char.IsAsciiDigit(normalized[13]) => normalized,
            _ => null
        };
    }

    public static bool HasValidCheckDigits(string value) => value.Length switch
    {
        11 => IsValidCpf(value),
        14 => IsValidCnpj(value),
        _ => false
    };

    public static string? Format(string? value) => value?.Length switch
    {
        11 => $"{value[..3]}.{value[3..6]}.{value[6..9]}-{value[9..]}",
        14 => $"{value[..2]}.{value[2..5]}.{value[5..8]}/{value[8..12]}-{value[12..]}",
        _ => value
    };

    public static bool IsValidCpf(string value)
    {
        if (value.Length != 11 || !value.All(char.IsAsciiDigit) || value.All(ch => ch == value[0])) return false;
        for (var length = 9; length < 11; length++)
        {
            var total = Enumerable.Range(0, length).Sum(index => (value[index] - '0') * (length + 1 - index));
            if (value[length] - '0' != total * 10 % 11 % 10) return false;
        }
        return true;
    }

    private static bool IsValidCnpj(string value)
    {
        if (!value[..12].All(ch => char.IsAsciiDigit(ch) || char.IsAsciiLetterUpper(ch))
            || !char.IsAsciiDigit(value[12]) || !char.IsAsciiDigit(value[13]) || value.All(ch => ch == value[0])) return false;
        for (var length = 12; length < 14; length++)
        {
            var total = Enumerable.Range(0, length).Sum(index => (value[index] - '0') * (2 + (length - 1 - index) % 8));
            var remainder = total % 11;
            if (value[length] - '0' != (remainder < 2 ? 0 : 11 - remainder)) return false;
        }
        return true;
    }
}
