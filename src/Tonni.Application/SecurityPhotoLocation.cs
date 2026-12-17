using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record SecurityPhotoLocation(decimal? Latitude, decimal? Longitude, DateTimeOffset? RecordedAt, decimal? AccuracyMeters = null)
{
    [System.Text.Json.Serialization.JsonIgnore]
    public string Coordinates => FormattableString.Invariant($"GPS {Latitude:F6}, {Longitude:F6}");
    [System.Text.Json.Serialization.JsonIgnore]
    public string LocalDateTime => SecurityScheduling.LocalDateTime(RecordedAt!.Value).ToString("dd/MM/yyyy HH:mm:ss", CultureInfo.InvariantCulture);
}

public sealed record SecurityPhotoLocationConfiguration(bool Enabled, int Version);

internal sealed record SecurityStampedPhoto(SecurityPhotoLocation Location, string InputHash);

public sealed partial class WorkService
{
    public const string SecurityPhotoLocationPath = "/configuracao/localizacao-fotos";
    public const string SecurityPhotoLocationTitle = "Localização nas fotos";
    private const string PhotoStampKey = "photoStamp";
    private const int PhotoDataLimit = 3_000_000;

    public async Task<SecurityPhotoLocationConfiguration> ReadSecurityPhotoLocationAsync(CancellationToken ct)
    {
        RequireSecurityWorkflowConfiguration();
        var settings = await CurrentSettingsAsync(ct);
        return new(SecurityPhotoLocationEnabled(ReadRules(settings)), settings?.Version ?? 1);
    }

    public async Task SaveSecurityPhotoLocationAsync(SecurityPhotoLocationConfiguration input, CancellationToken ct)
    {
        RequireSecurityWorkflowConfiguration();
        var current = await CurrentSettingsAsync(ct);
        if (input.Version != (current?.Version ?? 1)) throw new ConcurrentEdit();
        var rules = ReadRules(current);
        if (input.Enabled == SecurityPhotoLocationEnabled(rules)) return;
        var checklists = rules.GetValueOrDefault(SecurityVisitTiming.Stage) ?? new FlowRule(null, [], false);
        rules[SecurityVisitTiming.Stage] = checklists with { StampSecurityPhotos = input.Enabled ? true : null };
        await ConfigureAsync(new(rules, current?.DocumentTitle ?? product.CaseName, current?.DocumentRevisionId), ct, input.Version);
    }

    private static bool SecurityPhotoLocationEnabled(IReadOnlyDictionary<string, FlowRule> rules) =>
        rules.GetValueOrDefault(SecurityVisitTiming.Stage)?.StampSecurityPhotos == true;

    private SecurityStampedPhoto? ValidateSecurityPhotoLocation(WorkAction action, Stage? stage, IReadOnlyDictionary<string, FlowRule> rules)
    {
        if (action.PhotoLocation is not { } location) return null;
        if (product.Slug != "seguranca" || stage?.FieldWork != true || !SecurityPhotoLocationEnabled(rules))
            throw new InvalidData("A localização das fotos não está habilitada para esta etapa.");
        if (action.Evidence is not { Length: > 0 } evidence || !ValidImage(evidence, PhotoDataLimit))
            throw new InvalidData("Anexe uma foto JPEG ou PNG válida para registrar a localização.");
        if (location.Latitude is null or < -90 or > 90 || location.Longitude is null or < -180 or > 180
            || location.AccuracyMeters is < 0 or > 40_100_000 || location.RecordedAt is not DateTimeOffset at
            || at.Year < 2000 || at > DateTimeOffset.UtcNow.AddMinutes(5))
            throw new InvalidData("As coordenadas ou o horário da localização são inválidos.");
        var normalized = new SecurityPhotoLocation(decimal.Round(location.Latitude.Value, 6), decimal.Round(location.Longitude.Value, 6),
            DateTimeOffset.FromUnixTimeSeconds(at.ToUnixTimeSeconds()), location.AccuracyMeters is decimal accuracy ? decimal.Round(accuracy, 1) : null);
        var bytes = Convert.FromBase64String(evidence[(evidence.IndexOf(',') + 1)..]);
        return new(normalized, Convert.ToHexString(SHA256.HashData(bytes)));
    }

    private static void CheckPhotoReplay(string? evidence, SecurityStampedPhoto? expected)
    {
        if (ReadSecurityPhotoStamp(evidence) != expected) throw new ConcurrentEdit("Identificador de operação já usado com outra evidência de localização.");
    }

    internal static SecurityStampedPhoto? ReadSecurityPhotoStamp(string? evidence)
    {
        if (string.IsNullOrWhiteSpace(evidence)) return null;
        using var data = JsonDocument.Parse(evidence);
        return data.RootElement.TryGetProperty(PhotoStampKey, out var stamp) ? stamp.Deserialize<SecurityStampedPhoto>(Json) : null;
    }

    public static SecurityPhotoLocation? ReadSecurityPhotoLocation(string? evidence) => ReadSecurityPhotoStamp(evidence)?.Location;

    private static bool HasSecurityPhotoStamp(string? evidence) =>
        evidence?.Contains("\"" + PhotoStampKey + "\":", StringComparison.Ordinal) == true;

    private static string StampSecurityPhoto(string input, SecurityStampedPhoto stamp)
    {
        var bytes = Convert.FromBase64String(input[(input.IndexOf(',') + 1)..]);
        var result = EvidencePhotoStamp.Mark(bytes, stamp.Location.Coordinates, stamp.Location.LocalDateTime)
            ?? throw new InvalidData("A imagem da evidência não pode ser aberta. Selecione outra foto.");
        var output = "data:image/jpeg;base64," + Convert.ToBase64String(result);
        if (output.Length > PhotoDataLimit) throw new InvalidData("Use uma foto menor para registrar a evidência com localização.");
        return output;
    }
}
