using System.Globalization;

namespace Tonni.Infrastructure;

public sealed record ReportLine(string Text, ReportColor? Background = null, ReportFigure? Figure = null, bool KeepWithNext = false);

public readonly record struct ReportColor(byte Red, byte Green, byte Blue)
{
    public string Hex => $"{Red:X2}{Green:X2}{Blue:X2}";
    public bool LightInk => Luminance(Red) * 0.2126 + Luminance(Green) * 0.7152 + Luminance(Blue) * 0.0722 < 0.179;
    internal string Pdf => FormattableString.Invariant($"{Red / 255d:0.####} {Green / 255d:0.####} {Blue / 255d:0.####}");

    public static ReportColor? Parse(string? color) =>
        color is { Length: 7 } && color[0] == '#'
        && uint.TryParse(color.AsSpan(1), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var value)
            ? new((byte)(value >> 16), (byte)(value >> 8), (byte)value)
            : null;

    private static double Luminance(byte channel)
    {
        var value = channel / 255d;
        return value <= 0.04045 ? value / 12.92 : Math.Pow((value + 0.055) / 1.055, 2.4);
    }
}
