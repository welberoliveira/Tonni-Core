using System.Globalization;

namespace Tonni.Modules;

public static class RecordCode
{
    public const string OrderPrefix = "OP";
    public const string TicketPrefix = "CH";
    private const int SeriesSize = 999;
    private const int AlphabetSize = 26;
    public const int Capacity = SeriesSize * AlphabetSize * AlphabetSize;

    public static string Format(int sequence, string prefix)
    {
        if (sequence == 0) return "";
        ArgumentOutOfRangeException.ThrowIfNegative(sequence);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(sequence, Capacity);
        var series = (sequence - 1) / SeriesSize;
        var first = (char)('A' + (prefix[0] - 'A' + series / AlphabetSize) % AlphabetSize);
        var second = (char)('A' + (prefix[1] - 'A' + series) % AlphabetSize);
        var number = (sequence - 1) % SeriesSize + 1;
        return string.Create(CultureInfo.InvariantCulture, $"{first}{second}{number:D3}");
    }

    public static ushort? Parse(string code, string prefix)
    {
        if (code.Length is < 5 or > 7) return null;
        var digits = code.AsSpan(2);
        if (digits.IndexOfAnyExceptInRange('0', '9') != -1
            || !ushort.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out var number) || number == 0) return null;
        if (digits.Length > 3)
            return number > SeriesSize && digits[0] != '0' && code.AsSpan(0, 2).Equals(prefix, StringComparison.OrdinalIgnoreCase)
                ? number : null;

        var first = char.ToUpperInvariant(code[0]) - 'A';
        var second = char.ToUpperInvariant(code[1]) - 'A';
        if (first is < 0 or >= AlphabetSize || second is < 0 or >= AlphabetSize) return null;
        var series = (first - (prefix[0] - 'A') + AlphabetSize) % AlphabetSize * AlphabetSize
            + (second - (prefix[1] - 'A') + AlphabetSize) % AlphabetSize;
        var sequence = series * SeriesSize + number;
        return sequence <= ushort.MaxValue ? (ushort)sequence : null;
    }

    public static string? LegacyIdPrefix(string code, string label, int minimumLength = 8)
    {
        if (code.Length <= label.Length || code[label.Length] != '-'
            || !code.AsSpan(0, label.Length).Equals(label, StringComparison.OrdinalIgnoreCase)) return null;
        var fragment = code[(label.Length + 1)..];
        return fragment.Length >= minimumLength && fragment.Length <= 32 && fragment.All(Uri.IsHexDigit)
            ? fragment.ToLowerInvariant() : null;
    }
}
