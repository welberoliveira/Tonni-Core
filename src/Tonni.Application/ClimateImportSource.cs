using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Tonni.Application;

public sealed record ClimateImportLine(int Line, string? Client = null, string? Document = null, string? Place = null, string? Address = null,
    string? Contact = null, string? AccessNotes = null, string? Room = null, string? Use = null, string? Area = null, string? Occupants = null,
    string? RoomNotes = null, string? Manufacturer = null, string? Model = null, string? Kind = null, string? Capacity = null,
    string? Refrigerant = null, string? Code = null, string? Serial = null, string? Installation = null, string? EquipmentNotes = null, string? Error = null);

internal static partial class ClimateImportSource
{
    internal const int MaxRows = 100;
    internal const int SheetLimit = 2 * 1024 * 1024;
    internal const int TextLimit = 120_000;
    internal static readonly string[] Headers = ["Cliente", "Documento", "Local", "Endereço", "Responsável no local", "Dados de acesso",
        "Ambiente", "Uso", "Área m²", "Ocupação", "Dados do PMOC", "Fabricante", "Modelo", "Tipo", "Capacidade BTU/h",
        "Refrigerante", "Código", "Série", "Data de instalação", "Observações do equipamento"];
    private static readonly string[][] Names =
    [
        ["cliente", "nome do cliente"], ["documento", "cnpj", "cpf"], ["local", "unidade"], ["endereço", "endereco"],
        ["responsável no local", "responsavel no local", "responsável"], ["dados de acesso"], ["ambiente", "sala"], ["uso"],
        ["área m²", "area m2", "área", "area"], ["ocupação", "ocupacao"], ["dados do pmoc"],
        ["fabricante", "marca", "manufacturer", "brand"], ["modelo", "model", "model no"], ["tipo"], ["capacidade btu/h", "capacidade", "btu/h"],
        ["refrigerante", "fluido refrigerante", "refrigerant"], ["código", "codigo", "patrimônio", "patrimonio"],
        ["série", "serie", "número de série", "numero de serie", "serial number", "serial", "s/n"],
        ["data de instalação", "data de instalacao", "instalação", "instalacao"], ["observações do equipamento", "observacoes do equipamento", "observações"]
    ];
    private static readonly Dictionary<string, int> Labels = Names.SelectMany((values, index) => values.Select(value => (Key: ImportSheet.Key(value), index)))
        .DistinctBy(item => item.Key).ToDictionary(item => item.Key, item => item.index);
    private static readonly Regex Field = new(@"(?:^|[\r\n;|,.])\s*(?:(?:no|na|o|a)\s+)?(?<label>" + string.Join("|", Names.SelectMany(row => row).Distinct()
        .OrderByDescending(value => value.Length).Select(Regex.Escape)) + @")\s*(?:[:=,]\s*|\s+)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Multiline, TimeSpan.FromSeconds(1));
    private static readonly string Caption = string.Join(';', Headers);

    internal static byte[] Template() => Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(Caption + "\r\n")).ToArray();

    internal static async Task<ClimateImportLine[]> SheetAsync(Upload upload, CancellationToken ct)
    {
        var source = await ImportSheet.ReadAsync(upload, MaxRows, SheetLimit, ct);
        return Map(source.Rows, source.Date1904);
    }

    internal static ClimateImportLine[] Text(string raw, bool tabular)
    {
        var text = CompanyService.Text(raw, "Material para conferência", TextLimit);
        if (tabular || text.Split('\n', 2)[0].Contains(';') && text.Split('\n', 2)[0].Split(';').Count(value => Labels.ContainsKey(ImportSheet.Key(value))) >= 3)
            return Map(ImportSheet.ReadText(text, MaxRows), false);
        var parts = Regex.Split(text, @"\r?\n\s*\r?\n|\r?\n\s*---\s*\r?\n", RegexOptions.None, TimeSpan.FromSeconds(1))
            .Where(part => !string.IsNullOrWhiteSpace(part)).ToArray();
        if (parts.Length > MaxRows) throw new InvalidData($"Separe o material em até {MaxRows} registros.");
        var result = new List<ClimateImportLine>();
        foreach (var part in parts)
        {
            var matches = Field.Matches(part);
            if (matches.Count == 0 && parts.Length > 1) continue;
            var values = new string?[Headers.Length];
            for (var index = 0; index < matches.Count; index++)
            {
                var match = matches[index];
                var end = index + 1 < matches.Count ? matches[index + 1].Index : part.Length;
                var value = part[(match.Index + match.Length)..end].Trim().TrimEnd('.', ',', ';', '|').Trim();
                var field = Labels[ImportSheet.Key(match.Groups["label"].Value)];
                if (value.Length > 0) values[field] ??= value;
            }
            if (values[14] is null && CapacityHint().Match(part) is { Success: true } detected) values[14] = detected.Groups[1].Value;
            if (values[15] is null && RefrigerantHint().Match(part) is { Success: true } refrigerant) values[15] = refrigerant.Value.ToUpperInvariant();
            result.Add(Line(result.Count + 1, values, null));
        }
        return result.Count > 0 ? result.ToArray() : [Line(1, new string?[Headers.Length], null)];
    }

    private static ClimateImportLine[] Map(IReadOnlyList<ImportSheet.Row> source, bool date1904)
    {
        if (source.Count < 2) throw new InvalidData("Inclua o cabeçalho e pelo menos uma linha no modelo.");
        if (source.Count > MaxRows + 1) throw new InvalidData($"Importe até {MaxRows} linhas por envio.");
        var header = source[0];
        var columns = header.Cells.Where(pair => Labels.ContainsKey(ImportSheet.Key(pair.Value.Value)))
            .ToLookup(pair => Labels[ImportSheet.Key(pair.Value.Value)], pair => pair.Key);
        if (header.Error is not null || columns.Count == 0 || columns.Any(group => group.Count() != 1))
            throw new InvalidData("Confira os nomes e a ordem das colunas no modelo. Use apenas uma coluna por campo.");
        var result = new List<ClimateImportLine>();
        foreach (var row in source.Skip(1))
        {
            var values = new string?[Headers.Length];
            var error = row.Error;
            foreach (var column in columns)
            {
                var cell = row.Cells.GetValueOrDefault(column.Single());
                if (cell is null) continue;
                if (cell.Formula) error ??= "Substitua fórmulas e células com erro por valores.";
                if (column.Key is 1 or 16 or 17 && cell.Numeric && cell.Value.Length > 0)
                    error ??= "Formate documento, código e série como texto para preservar zeros e identificadores longos.";
                values[column.Key] = cell.Value.Trim();
                if (column.Key == 18 && cell.Value.Length > 0 && ImportSheet.Date(cell.Value, cell.Numeric, date1904) is DateOnly day)
                    values[column.Key] = day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            }
            result.Add(Line(row.Line, values, error));
        }
        return result.ToArray();
    }

    internal static string Csv(IEnumerable<ClimateImportLine> rows)
    {
        static string Cell(string? value)
        {
            var text = value is null ? "" : value.Replace("\r", " ", StringComparison.Ordinal).Replace("\n", " ", StringComparison.Ordinal);
            return "\"" + text.Replace("\"", "\"\"") + "\"";
        }
        return Caption + "\n" + string.Join('\n', rows.Select(row => string.Join(';', Values(row).Select(Cell))));
    }

    internal static ClimateImportLine[] FromFields(string?[] values, int[] lineNumbers)
    {
        if (lineNumbers.Length is < 1 or > MaxRows || values.Length != lineNumbers.Length * Headers.Length
            || lineNumbers.Any(number => number is < 1 or > 1_048_576) || lineNumbers.Distinct().Count() != lineNumbers.Length
            || values.Sum(value => (long)(value?.Length ?? 0)) > TextLimit)
            throw new InvalidData("Confira o número de registros e os campos da revisão.");
        return lineNumbers.Select((number, index) => Line(number, values.Skip(index * Headers.Length).Take(Headers.Length).ToArray(), null)).ToArray();
    }

    internal static string?[] Values(ClimateImportLine row) => [row.Client, row.Document, row.Place, row.Address, row.Contact, row.AccessNotes,
        row.Room, row.Use, row.Area, row.Occupants, row.RoomNotes, row.Manufacturer, row.Model, row.Kind, row.Capacity,
        row.Refrigerant, row.Code, row.Serial, row.Installation, row.EquipmentNotes];
    private static ClimateImportLine Line(int number, string?[] v, string? error) => new(number, v[0], v[1], v[2], v[3], v[4], v[5],
        v[6], v[7], v[8], v[9], v[10], v[11], v[12], v[13], v[14], v[15], v[16], v[17], v[18], v[19], error);

    [GeneratedRegex(@"(?<!\d)(\d[\d., ]{2,11})\s*BTU(?:\s*/\s*h)?\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex CapacityHint();
    [GeneratedRegex(@"\bR\s*-?\s*(?:22|32|134A|290|404A|407C|410A|454B|600A)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex RefrigerantHint();
}
