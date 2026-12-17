using System.Text.Json.Serialization;
using Tonni.Infrastructure;

namespace Tonni.Application;

public sealed record ClimateQuoteStyleInput(string? Style, int Version);

public sealed record ClimateQuotePresentation(string Style, string Color,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string[]? ProviderIdentification = null)
{
    public const string Path = "/configuracoes/estilo-orcamento";
    public const string Title = "Estilo do orçamento";
    public const string Institutional = "institucional";
    public const string Strong = "marca-forte";

    public static IReadOnlyList<(string Value, string Label)> Styles { get; } =
        [(Institutional, "Institucional (claro)"), (Strong, "Marca forte (escuro)")];

    [JsonIgnore]
    public ReportColor Accent => ReportColor.Parse(Color) ?? new ReportColor(13, 93, 115);

    [JsonIgnore]
    public ReportColor Background
    {
        get
        {
            var color = Accent;
            return Style == Strong ? new(Darken(color.Red), Darken(color.Green), Darken(color.Blue))
                : new(Lighten(color.Red), Lighten(color.Green), Lighten(color.Blue));
        }
    }

    private static byte Darken(byte channel) => (byte)Math.Round(8 + channel * 0.32);
    private static byte Lighten(byte channel) => (byte)Math.Round(236 + channel * 0.075);
}
