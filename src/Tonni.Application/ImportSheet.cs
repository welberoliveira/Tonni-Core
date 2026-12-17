using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using Microsoft.VisualBasic.FileIO;

namespace Tonni.Application;

internal static class ImportSheet
{
    internal sealed record Cell(string Value = "", bool Formula = false, bool Numeric = false);
    internal sealed record Row(int Line, IReadOnlyDictionary<int, Cell> Cells, string? Error = null);

    private static readonly string[] DateFormats = ["yyyy-MM-dd", "dd/MM/yyyy", "d/M/yyyy", "yyyy-MM-dd'T'HH:mm:ss", "yyyy-MM-dd'T'HH:mm:ss'Z'"];
    private static readonly XNamespace Main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    private static readonly XNamespace DocumentRelationships = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private static readonly XNamespace PackageRelationships = "http://schemas.openxmlformats.org/package/2006/relationships";

    internal static async Task<(IReadOnlyList<Row> Rows, bool Date1904)> ReadAsync(Upload upload, int maxRows, int maxBytes, CancellationToken ct)
    {
        if (upload.Length < 1 || upload.Length > maxBytes) throw new InvalidData($"Selecione uma planilha de até {maxBytes / (1024 * 1024)} MB.");
        using var content = new MemoryStream((int)upload.Length);
        await upload.Content.CopyToAsync(content, ct);
        if (content.Length != upload.Length) throw new InvalidData("O arquivo de importação chegou incompleto.");
        try
        {
            return Path.GetExtension(upload.Name).ToLowerInvariant() switch
            {
                ".csv" => (ReadText(new UTF8Encoding(false, true).GetString(content.ToArray()), maxRows), false),
                ".xlsx" => ReadWorkbook(content, maxRows, []).Values.Single(),
                _ => throw new InvalidData("Selecione um arquivo CSV ou XLSX.")
            };
        }
        catch (DecoderFallbackException) { throw new InvalidData("Salve o CSV no formato UTF-8 e selecione o arquivo novamente."); }
        catch (Exception error) when (error is InvalidDataException or XmlException or NotSupportedException)
        { throw new InvalidData("Não foi possível ler a planilha XLSX. Salve um novo arquivo com o modelo de importação."); }
    }

    internal static async Task<IReadOnlyDictionary<string, (IReadOnlyList<Row> Rows, bool Date1904)>> ReadTabsAsync(
        Upload upload, IReadOnlyList<string> tabs, int maxRows, int maxBytes, CancellationToken ct)
    {
        if (!string.Equals(Path.GetExtension(upload.Name), ".xlsx", StringComparison.OrdinalIgnoreCase))
            throw new InvalidData("Selecione a planilha XLSX do modelo.");
        if (upload.Length < 1 || upload.Length > maxBytes) throw new InvalidData($"Selecione uma planilha de até {maxBytes / (1024 * 1024)} MB.");
        using var content = new MemoryStream((int)upload.Length);
        await upload.Content.CopyToAsync(content, ct);
        if (content.Length != upload.Length) throw new InvalidData("O arquivo de importação chegou incompleto.");
        try { return ReadWorkbook(content, maxRows, tabs); }
        catch (Exception error) when (error is InvalidDataException or XmlException or NotSupportedException)
        { throw new InvalidData("Não foi possível ler a planilha XLSX. Salve um novo arquivo com o modelo de importação."); }
    }

    internal static Row[] ReadText(string text, int maxRows) => ReadCsv(text)
        .Where(row => row.Error is not null || row.Cells.Values.Any(cell => !string.IsNullOrWhiteSpace(cell.Value)))
        .Take(maxRows + 2).ToArray();

    private static IEnumerable<Row> ReadCsv(string data)
    {
        var text = data.TrimStart('\uFEFF');
        var physical = text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n').Split('\n');
        var header = physical.FirstOrDefault(line => !string.IsNullOrWhiteSpace(line)) ?? "";
        var delimiter = new[] { ';', ',', '\t' }.MaxBy(value => header.Count(character => character == value));
        using var parser = new TextFieldParser(new StringReader(text));
        parser.SetDelimiters(delimiter.ToString());
        while (!parser.EndOfData)
        {
            var line = checked((int)parser.LineNumber);
            while (line <= physical.Length && string.IsNullOrWhiteSpace(physical[line - 1])) line++;
            Row row;
            try
            {
                var fields = parser.ReadFields() ?? [];
                row = new(line, fields.Select((value, index) => (value, index)).ToDictionary(field => field.index, field => new Cell(field.value)));
            }
            catch (MalformedLineException)
            {
                row = new((int)parser.ErrorLineNumber, new Dictionary<int, Cell>(), "Confira as aspas e os separadores da linha.");
            }
            yield return row;
        }
    }

    private static Dictionary<string, (IReadOnlyList<Row> Rows, bool Date1904)> ReadWorkbook(Stream stream, int maxRows, IReadOnlyList<string> tabs)
    {
        stream.Position = 0;
        using var archive = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: true);
        var workbook = XmlEntry(archive, "xl/workbook.xml", 512_000);
        const string noSheet = "Inclua uma aba de dados visível na planilha XLSX.";
        var sheets = workbook.Root?.Element(Main + "sheets")?.Elements(Main + "sheet")
            .Where(item => (string?)item.Attribute("state") is not ("hidden" or "veryHidden")).ToArray() ?? [];
        if (sheets.Length == 0) throw new InvalidData(noSheet);
        var relationships = XmlEntry(archive, "xl/_rels/workbook.xml.rels", 512_000).Root!.Elements(PackageRelationships + "Relationship");
        var shared = archive.GetEntry("xl/sharedStrings.xml") is null ? [] : XmlEntry(archive, "xl/sharedStrings.xml", 4_000_000).Root!
            .Elements(Main + "si").Select(CellText).ToArray();
        var date1904 = (string?)workbook.Root?.Element(Main + "workbookPr")?.Attribute("date1904") is "1" or "true";
        var result = new Dictionary<string, (IReadOnlyList<Row>, bool)>();
        foreach (var name in tabs.Count == 0 ? new[] { "" } : tabs)
        {
            var matching = name.Length == 0 ? sheets.Take(1).ToArray() : sheets.Where(item => (string?)item.Attribute("name") == name).ToArray();
            if (matching.Length != 1) throw new InvalidData($"Inclua uma única aba visível chamada “{name}”.");
            var sheetId = (string?)matching[0].Attribute(DocumentRelationships + "id") ?? throw new InvalidData(noSheet);
            result.Add(name, (ReadTab(archive, relationships, shared, sheetId, maxRows), date1904));
        }
        return result;
    }

    private static IReadOnlyList<Row> ReadTab(ZipArchive archive, IEnumerable<XElement> relationships, string[] shared, string sheetId, int maxRows)
    {
        const string noSheet = "Inclua uma aba de dados visível na planilha XLSX.";
        var relationship = relationships
            .FirstOrDefault(item => (string?)item.Attribute("Id") == sheetId && (string?)item.Attribute("TargetMode") != "External"
                && ((string?)item.Attribute("Type"))?.EndsWith("/worksheet", StringComparison.Ordinal) == true);
        var path = (string?)relationship?.Attribute("Target") ?? throw new InvalidData(noSheet);
        if (path.Split('/').Any(part => part is ".." or ".") || path.Contains('\\') || path.Contains(':')) throw new InvalidData(noSheet);
        path = path.StartsWith('/') ? path[1..] : "xl/" + path;
        if (!path.StartsWith("xl/worksheets/", StringComparison.Ordinal)) throw new InvalidData(noSheet);
        var data = XmlEntry(archive, path, 8_000_000).Root?.Element(Main + "sheetData") ?? throw new InvalidData(noSheet);
        var rows = new List<Row>();
        var previous = 0;
        foreach (var row in data.Elements(Main + "row"))
        {
            var line = int.TryParse((string?)row.Attribute("r"), out var current) ? current : previous + 1;
            if (line <= previous || line > 1_048_576) throw new InvalidData("A numeração das linhas da planilha é inválida.");
            previous = line;
            var cells = new Dictionary<int, Cell>();
            var column = 0;
            foreach (var node in row.Elements(Main + "c"))
            {
                var reference = (string?)node.Attribute("r");
                if (reference is not null) column = Column(reference);
                if (!cells.TryAdd(column++, ReadCell(node, shared))) throw new InvalidData($"Confira as células repetidas na linha {line}.");
            }
            if (cells.Values.Any(cell => cell.Formula || !string.IsNullOrWhiteSpace(cell.Value))) rows.Add(new(line, cells));
            if (rows.Count > maxRows + 1) throw new InvalidData($"Separe a planilha em arquivos de até {maxRows} linhas de dados.");
        }
        return rows;
    }

    private static Cell ReadCell(XElement node, string[] shared)
    {
        if (node.Element(Main + "f") is not null) return new(Formula: true);
        var value = node.Element(Main + "v")?.Value ?? "";
        return (string?)node.Attribute("t") switch
        {
            "inlineStr" => new(CellText(node.Element(Main + "is"))),
            "s" when int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var index) && index < shared.Length => new(shared[index]),
            "s" => throw new InvalidData("A planilha XLSX contém uma referência de texto inválida."),
            "b" or "e" => new(Formula: true),
            null or "n" => new(value, Numeric: true),
            _ => new(value)
        };
    }

    private static string CellText(XElement? text) => text is null ? "" : string.Concat(text.Elements()
        .Where(item => item.Name == Main + "t" || item.Name == Main + "r")
        .Select(item => item.Name == Main + "t" ? item.Value : item.Element(Main + "t")?.Value));

    private static int Column(string reference)
    {
        var index = 0;
        foreach (var letter in reference.TakeWhile(letter => letter is >= 'A' and <= 'Z'))
        {
            index = index * 26 + letter - 'A' + 1;
            if (index > 16384) throw new InvalidData("A planilha contém uma coluna inválida.");
        }
        if (index == 0) throw new InvalidData("A planilha contém uma coluna inválida.");
        return index - 1;
    }

    private static XDocument XmlEntry(ZipArchive archive, string path, int maximum)
    {
        var entry = archive.GetEntry(path) ?? throw new InvalidDataException();
        if (entry.Length > maximum) throw new InvalidData("A planilha é grande demais. Use menos linhas por aba.");
        using var source = entry.Open();
        using var reader = XmlReader.Create(source, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null,
            MaxCharactersInDocument = maximum });
        var doc = XDocument.Load(reader);
        return doc.Root is null ? throw new InvalidDataException() : doc;
    }

    internal static DateOnly? Date(string value, bool numeric, bool date1904)
    {
        if (value.Length == 0) return null;
        if (DateOnly.TryParseExact(value, DateFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)) return date;
        if (DateTime.TryParseExact(value, DateFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var timestamp))
            return DateOnly.FromDateTime(timestamp);
        if (!numeric || !int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var serial)) return null;
        if (date1904 && serial <= 2_957_003) return new DateOnly(1904, 1, 1).AddDays(serial);
        if (!date1904 && serial is > 0 and <= 2_958_465 and not 60) return new DateOnly(1899, 12, 31).AddDays(serial >= 61 ? serial - 1 : serial);
        return null;
    }

    internal static string Key(string value) => string.Concat(value.Trim().Normalize(NormalizationForm.FormD)
        .Where(character => CharUnicodeInfo.GetUnicodeCategory(character) != UnicodeCategory.NonSpacingMark)).ToUpperInvariant();
}
