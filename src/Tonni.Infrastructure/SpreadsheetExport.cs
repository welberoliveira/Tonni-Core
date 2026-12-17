using System.Globalization;
using System.IO.Compression;
using System.Xml.Linq;

namespace Tonni.Infrastructure;

public static class SpreadsheetExport
{
    private static readonly XNamespace Sheet = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    private static readonly XNamespace Types = "http://schemas.openxmlformats.org/package/2006/content-types";
    private static readonly XNamespace Relations = "http://schemas.openxmlformats.org/package/2006/relationships";
    private static readonly XNamespace Office = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    public const string ContentType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
    public sealed record Tab(string Name, IReadOnlyList<string> Columns, IReadOnlyList<int> Widths, IEnumerable<XElement> Rows);

    public static byte[] Write(string sheetName, IReadOnlyList<string> columns, IReadOnlyList<int> widths, IEnumerable<XElement> rows) =>
        Write([new(sheetName, columns, widths, rows)]);

    public static byte[] Write(IReadOnlyList<Tab> tabs)
    {
        var indexed = tabs.Select((tab, index) => (Tab: tab, Number: index + 1, Path: $"worksheets/sheet{index + 1}.xml")).ToArray();
        using var output = new MemoryStream();
        using (var archive = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true))
        {
            Write(archive, "[Content_Types].xml", new(Types + "Types",
                new XElement(Types + "Default", new XAttribute("Extension", "rels"),
                    new XAttribute("ContentType", "application/vnd.openxmlformats-package.relationships+xml")),
                new XElement(Types + "Default", new XAttribute("Extension", "xml"), new XAttribute("ContentType", "application/xml")),
                new XElement(Types + "Override", new XAttribute("PartName", "/xl/workbook.xml"),
                    new XAttribute("ContentType", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml")),
                indexed.Select(item => new XElement(Types + "Override", new XAttribute("PartName", "/xl/" + item.Path),
                    new XAttribute("ContentType", "application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml")))));
            Write(archive, "_rels/.rels", Relationship("officeDocument", "xl/workbook.xml"));
            Write(archive, "xl/_rels/workbook.xml.rels", new(Relations + "Relationships",
                indexed.Select(item => Link("worksheet", item.Path, item.Number))));
            Write(archive, "xl/workbook.xml", new(Sheet + "workbook",
                new XElement(Sheet + "sheets", indexed.Select(item => new XElement(Sheet + "sheet", new XAttribute("name", item.Tab.Name),
                    new XAttribute("sheetId", item.Number), new XAttribute(Office + "id", $"rId{item.Number}"))))));
            foreach (var (tab, _, path) in indexed)
                Write(archive, "xl/" + path, new(Sheet + "worksheet",
                new XElement(Sheet + "cols", tab.Widths.Select((width, index) => new XElement(Sheet + "col",
                    new XAttribute("min", index + 1), new XAttribute("max", index + 1), new XAttribute("width", width),
                    new XAttribute("customWidth", 1)))),
                new XElement(Sheet + "sheetData", Row(tab.Columns.Select(Text).ToArray()), tab.Rows)));
        }
        return output.ToArray();
    }

    public static XElement Row(params XElement[] cells) => new(Sheet + "row", cells);

    public static XElement Text(string? value)
    {
        var text = string.Concat((value ?? "").EnumerateRunes().Where(rune => rune.Value is 9 or 10 or 13 or >= 32 and not (0xFFFE or 0xFFFF))
            .Select(rune => rune.ToString()));
        return new(Sheet + "c", new XAttribute("t", "inlineStr"),
            new XElement(Sheet + "is", new XElement(Sheet + "t", new XAttribute(XNamespace.Xml + "space", "preserve"), text)));
    }

    public static XElement Number(decimal value) => new(Sheet + "c", new XElement(Sheet + "v", value.ToString(CultureInfo.InvariantCulture)));

    public static XElement Day(DateOnly? date) => Text(date?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));

    private static XElement Relationship(string type, string target) => new(Relations + "Relationships",
        Link(type, target, 1));

    private static XElement Link(string type, string target, int number) => new(Relations + "Relationship",
        new XAttribute("Id", $"rId{number}"), new XAttribute("Type", Office.NamespaceName + "/" + type), new XAttribute("Target", target));

    private static void Write(ZipArchive archive, string file, XElement content)
    {
        using var stream = archive.CreateEntry(file).Open();
        new XDocument(content).Save(stream);
    }
}
