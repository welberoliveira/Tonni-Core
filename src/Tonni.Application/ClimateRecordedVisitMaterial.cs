using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Tonni.Application;

public sealed record ClimateRecordedVisitSuggestion(string Text, string? EquipmentCode, DateOnly? Day, TimeOnly? Time,
    string? Service, string? Cause, string? Temperature, string? CleaningProduct, string? Note);

public sealed partial class ClimateRecordedVisitMaterial(ClimateMediaReader reader)
{
    private static readonly CultureInfo Pt = CultureInfo.GetCultureInfo("pt-BR");

    public bool ImageAvailable => reader.Available(ClimateAssetImports.Photo);
    public bool AudioAvailable => reader.Available(ClimateAssetImports.Audio);
    public bool SheetAvailable => reader.Available(ClimateAssetImports.Pdf);

    public async Task<ClimateRecordedVisitSuggestion> PrepareAsync(Upload? upload, string? text, CancellationToken ct)
    {
        if (upload is not null && !string.IsNullOrWhiteSpace(text))
            throw new InvalidData("Selecione um arquivo ou cole o texto do material.");
        if (upload is not null)
        {
            var type = Path.GetExtension(upload.Name).ToLowerInvariant() switch
            {
                ".pdf" => ClimateAssetImports.Pdf,
                ".png" or ".jpg" or ".jpeg" or ".webp" => ClimateAssetImports.Photo,
                ".wav" or ".mp3" or ".m4a" or ".ogg" or ".webm" => ClimateAssetImports.Audio,
                _ => throw new InvalidData("Escolha uma imagem, um PDF ou um áudio compatível.")
            };
            text = await reader.ReadAsync(type, upload, ct);
        }
        return Parse(text);
    }

    internal static ClimateRecordedVisitSuggestion Parse(string? raw)
    {
        var transcript = CompanyService.Text(raw, "Material do atendimento", ClimateImportSource.TextLimit);
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var line in transcript.Split('\n'))
        {
            var separator = line.IndexOf(':');
            if (separator is < 1 or > 45) continue;
            var label = Label(line[..separator]);
            var value = line[(separator + 1)..].Trim();
            if (value.Length != 0) values.TryAdd(label, value);
        }

        string? Field(int limit, params string[] labels) =>
            labels.Select(label => values.GetValueOrDefault(label)).FirstOrDefault(value => value is not null && value.Length <= limit);

        var equipment = Field(160, "equipamento", "codigo do equipamento", "patrimonio");
        var codeMatch = EquipmentPattern().Match(equipment ?? "");
        var date = Field(80, "data da visita", "data da manutencao", "data do conserto", "data", "data do atendimento");
        if (date is null)
        {
            var dates = DatePattern().Matches(transcript).Select(match => match.Value).Distinct().Take(2).ToArray();
            if (dates.Length == 1) date = dates[0];
        }
        var dateMatch = DatePattern().Match(date ?? "");
        var day = DateOnly.TryParseExact(dateMatch.Value,
            ["yyyy-MM-dd", "d/M/yyyy", "dd/MM/yyyy", "d 'de' MMMM 'de' yyyy", "dd 'de' MMMM 'de' yyyy"],
            Pt, DateTimeStyles.None, out var found) && found.Year >= 2000 && found <= ClimateAgenda.LocalDay(DateTimeOffset.UtcNow) ? found : (DateOnly?)null;
        var time = Field(12, "hora", "horario", "hora da visita", "hora do atendimento");
        if (time is null)
        {
            var times = TimePattern().Matches(transcript).Select(match => match.Value).Distinct().Take(2).ToArray();
            if (times.Length == 1) time = times[0];
        }
        var hasTime = TimeOnly.TryParseExact(time?.ToLowerInvariant().Replace('h', ':'), ["H:mm", "HH:mm"],
            CultureInfo.InvariantCulture, DateTimeStyles.None, out var hour);
        var temperature = Field(36, "temperatura", "temperatura registrada");
        var heat = ValuePattern().Match(temperature ?? "");
        var service = Field(300, "servico executado", "servico", "o que foi feito", "atividade", "atividades");
        var narrative = ServicePattern().Match(transcript);
        if (service is null && narrative.Success) service = narrative.Value.Trim();
        return new(transcript, codeMatch.Success ? codeMatch.Value.ToUpperInvariant() : null, day, hasTime ? hour : null,
            service, Field(300, "causa do defeito", "causa"),
            heat.Success ? heat.Value : null, Field(120, "produto de limpeza", "produto usado"), Field(3000, "observacoes", "observacao", "nota"));
    }

    private static string Label(string value)
    {
        var normalized = value.Trim().ToLowerInvariant().Normalize(NormalizationForm.FormD);
        return string.Concat(normalized.Where(character => CharUnicodeInfo.GetUnicodeCategory(character) != UnicodeCategory.NonSpacingMark));
    }

    [GeneratedRegex(@"(?<!\w)[A-Za-z]{2}\d{3}(?!\w)", RegexOptions.CultureInvariant)]
    private static partial Regex EquipmentPattern();

    [GeneratedRegex(@"(?<!\d)(?:\d{4}-\d{2}-\d{2}|\d{1,2}/\d{1,2}/\d{4}|\d{1,2} de [\p{L}]+ de \d{4})(?!\d)", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex DatePattern();

    [GeneratedRegex(@"(?<!\w)\d{1,2}[:h]\d{2}(?!\w)", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex TimePattern();

    [GeneratedRegex(@"\b(?:realizei|executei|foi feit[oa]|foi realizad[oa])\s+[^.!?;\r\n]{1,260}(?=[.!?;\r\n]|$)", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex ServicePattern();

    [GeneratedRegex(@"^[+-]?\d{1,3}(?:[.,]\d{1,2})?(?=\s|°|$)", RegexOptions.CultureInvariant)]
    private static partial Regex ValuePattern();
}
