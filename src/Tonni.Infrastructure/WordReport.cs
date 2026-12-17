using System.IO.Compression;
using System.Text;
using System.Xml.Linq;

namespace Tonni.Infrastructure;

public static class WordReport
{
    public const string MediaType = "application/vnd.openxmlformats-officedocument.wordprocessingml.document";

    public static byte[] Create(string title, IEnumerable<string> lines, ReportCover? cover = null) =>
        CreateStyled(title, lines.Select(line => new ReportLine(line)), cover);

    public static byte[] CreateStyled(string title, IEnumerable<ReportLine> lines, ReportCover? cover = null)
    {
        using var stream = new MemoryStream();
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            void Entry(string path, string xml)
            {
                using var writer = new StreamWriter(archive.CreateEntry(path).Open(), new UTF8Encoding(false));
                writer.Write(xml);
            }
            var pictures = cover?.Pictures() ?? [];
            var types = """
                <Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types">
                  <Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml" />
                  <Default Extension="xml" ContentType="application/xml" />
                  <Override PartName="/word/document.xml" ContentType="application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml" />
                </Types>
                """;
            if (pictures.Count > 0)
                types = types.Replace("</Types>", "<Default Extension=\"jpg\" ContentType=\"image/jpeg\" /></Types>", StringComparison.Ordinal);
            Entry("[Content_Types].xml", types);
            Entry("_rels/.rels", """
                <Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">
                  <Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="word/document.xml" />
                </Relationships>
                """);
            XNamespace word = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";
            XElement Paragraph(string text, bool bold, ReportColor? background = null)
            {
                var paragraph = new XElement(word + "p");
                if (background is { } color)
                    paragraph.Add(new XElement(word + "pPr", new XElement(word + "shd", new XAttribute(word + "val", "clear"),
                        new XAttribute(word + "fill", color.Hex))));
                paragraph.Add(new XElement(word + "r",
                    bold || background.HasValue ? new XElement(word + "rPr", new XElement(word + "b"),
                        background.HasValue ? new XElement(word + "color", new XAttribute(word + "val", background.Value.LightInk ? "FFFFFF" : "000000")) : null) : null,
                    new XElement(word + "t", new XAttribute(XNamespace.Xml + "space", "preserve"), text)));
                return paragraph;
            }
            var body = new XElement(word + "body", Paragraph(title, true), lines.SelectMany(line => line.Text.ReplaceLineEndings("\n").Split('\n')
                .Select(text => Paragraph(text, false, line.Background))));
            if (pictures.Count > 0)
            {
                XNamespace relationships = "http://schemas.openxmlformats.org/package/2006/relationships";
                const string imageType = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/image";
                var pictureLinks = new XElement(relationships + "Relationships");
                var front = new List<XElement> { Paragraph(cover!.Title, true), Paragraph(cover.Subtitle, false) };
                if (cover!.Preview) front.Insert(1, Paragraph("Prévia para conferência", false));
                for (var i = 0; i < pictures.Count; i++)
                {
                    var picture = pictures[i];
                    var number = i + 1;
                    var name = $"media/capa-{number}.jpg";
                    var link = $"rId{number}";
                    pictureLinks.Add(new XElement(relationships + "Relationship",
                        new XAttribute("Id", link), new XAttribute("Type", imageType), new XAttribute("Target", name)));
                    using (var media = archive.CreateEntry("word/" + name, CompressionLevel.NoCompression).Open())
                        media.Write(picture.Image.Jpeg);
                    front.Add(Drawing(word, number, link, picture.Description, picture.Width, picture.Height));
                }
                front.Add(new XElement(word + "p", new XElement(word + "r", new XElement(word + "br", new XAttribute(word + "type", "page")))));
                body.AddFirst(front);
                body.Add(new XElement(word + "sectPr",
                    new XElement(word + "pgSz", new XAttribute(word + "w", 11906), new XAttribute(word + "h", 16838)),
                    new XElement(word + "pgMar", new XAttribute(word + "top", 1080), new XAttribute(word + "right", 1080),
                        new XAttribute(word + "bottom", 1080), new XAttribute(word + "left", 1080),
                        new XAttribute(word + "header", 360), new XAttribute(word + "footer", 360), new XAttribute(word + "gutter", 0))));
                Entry("word/_rels/document.xml.rels", pictureLinks.ToString(SaveOptions.DisableFormatting));
            }
            Entry("word/document.xml", new XElement(word + "document", body).ToString(SaveOptions.DisableFormatting));
        }
        return stream.ToArray();
    }

    private static XElement Drawing(XNamespace word, int id, string relationship, string description, int width, int height)
    {
        XNamespace wp = "http://schemas.openxmlformats.org/drawingml/2006/wordprocessingDrawing";
        XNamespace a = "http://schemas.openxmlformats.org/drawingml/2006/main";
        XNamespace pic = "http://schemas.openxmlformats.org/drawingml/2006/picture";
        XNamespace r = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
        var x = width * 12700;
        var y = height * 12700;
        var graphic = new XElement(pic + "pic",
            new XElement(pic + "nvPicPr", new XElement(pic + "cNvPr", new XAttribute("id", id), new XAttribute("name", description)),
                new XElement(pic + "cNvPicPr")),
            new XElement(pic + "blipFill", new XElement(a + "blip", new XAttribute(r + "embed", relationship)),
                new XElement(a + "stretch", new XElement(a + "fillRect"))),
            new XElement(pic + "spPr", new XElement(a + "xfrm",
                new XElement(a + "off", new XAttribute("x", 0), new XAttribute("y", 0)),
                new XElement(a + "ext", new XAttribute("cx", x), new XAttribute("cy", y))),
                new XElement(a + "prstGeom", new XAttribute("prst", "rect"), new XElement(a + "avLst"))));
        return new XElement(word + "p", new XElement(word + "pPr", new XElement(word + "jc", new XAttribute(word + "val", "center"))),
            new XElement(word + "r", new XElement(word + "drawing", new XElement(wp + "inline",
                new XElement(wp + "extent", new XAttribute("cx", x), new XAttribute("cy", y)),
                new XElement(wp + "docPr", new XAttribute("id", id), new XAttribute("name", description), new XAttribute("descr", description)),
                new XElement(a + "graphic", new XElement(a + "graphicData", new XAttribute("uri", pic.NamespaceName), graphic))))));
    }
}
