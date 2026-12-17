using System.Globalization;
using System.Text;

namespace Tonni.Infrastructure;

public sealed record PdfEmbeddedFile(string Name, byte[] Content);
public sealed record ReportFigure(string Caption, ReportImage Image, int MaxWidth = 270, int MaxHeight = 86);
public sealed record ReportBrand(string Name, ReportColor Color, string Contact, ReportImage? Logo, ReportColor? Accent = null,
    IReadOnlyList<string>? Identification = null);

public static class PdfReport
{
    public static byte[] Create(string title, IEnumerable<string> lines, IReadOnlyList<PdfEmbeddedFile>? attachments = null, ReportCover? cover = null,
        ReportFigure? figure = null, string? footerLine = null, ReportBrand? brand = null) =>
        CreateCore(title, lines.Select(line => new ReportLine(line)), attachments, cover, figure, footerLine, brand);

    public static byte[] CreateStyled(string title, IEnumerable<ReportLine> lines, ReportCover? cover = null,
        string? footerLine = null, ReportBrand? brand = null) =>
        CreateCore(title, lines, null, cover, null, footerLine, brand);

    private static byte[] CreateCore(string title, IEnumerable<ReportLine> lines, IReadOnlyList<PdfEmbeddedFile>? attachments, ReportCover? cover,
        ReportFigure? figure, string? footerLine, ReportBrand? brand)
    {
        using var stream = new MemoryStream();
        List<long> positions = [0];
        var body = new List<ReportLine> { new(title) };
        if (brand?.Identification is { Count: > 0 } identification)
            lines = identification.Select(text => new ReportLine(text)).Concat(lines.Prepend(new ReportLine("")));
        foreach (var item in lines)
        {
            if (item.Figure is not null)
            {
                body.Add(item);
                continue;
            }
            var text = item.Text.Replace('\r', ' ').Split('\n');
            foreach (var line in text)
            {
                var rest = line.Trim();
                const int lineLimit = 87;
                while (rest.Length > lineLimit)
                {
                    var boundary = rest.LastIndexOf(' ', lineLimit);
                    if (boundary <= 0) boundary = lineLimit;
                    body.Add(item with { Text = rest[..boundary] });
                    rest = rest[boundary..].TrimStart();
                }
                body.Add(item with { Text = rest });
            }
        }
        if (figure is not null)
        {
            var lastText = Math.Max(0, body.FindLastIndex(line => line.Text.Length > 0 || line.Background.HasValue));
            body.RemoveRange(lastText + 1, body.Count - lastText - 1);
        }
        var firstLine = brand is null ? 785 : 733;
        var pageRows = brand is null ? 42 : 39;
        static (int Width, int Height) InlineSize(ReportFigure picture) =>
            picture.Image.Fit(Math.Min(picture.MaxWidth, 480), Math.Min(picture.MaxHeight, 460));
        var pageLines = new List<ReportLine>();
        var prepared = new List<ReportLine[]>();
        static int OccupiedRows(ReportLine line) => line.Figure is { } picture ? 2 + (InlineSize(picture).Height + 16) / 17 : 1;
        for (var index = 0; index < body.Count; index++)
        {
            var line = body[index];
            var rows = OccupiedRows(line);
            var required = rows + (line.KeepWithNext && index + 1 < body.Count ? OccupiedRows(body[index + 1]) : 0);
            if (pageLines.Count > 0 && pageLines.Count + required > pageRows)
            {
                prepared.Add(pageLines.ToArray());
                pageLines.Clear();
            }
            pageLines.Add(line);
            for (var row = 1; row < rows; row++) pageLines.Add(new(""));
        }
        prepared.Add(pageLines.ToArray());
        var pages = prepared.ToArray();
        var figureSize = figure?.Image.Fit(figure.MaxWidth, figure.MaxHeight);
        int CaptionY(int lines) => firstLine - 6 - lines * 17;
        if (figureSize is { } size && CaptionY(pages[^1].Length) - size.Height - 10 < 46) pages = [.. pages, []];
        void Write(string data) => stream.Write(Encoding.Latin1.GetBytes(data));
        void Object(int index, string data)
        {
            positions.Add(stream.Position);
            Write($"{index} 0 obj\n{data}\nendobj\n");
        }
        static string Escape(string value) => value.Replace("\\", "\\\\").Replace("(", "\\(").Replace(")", "\\)");
        var files = attachments?.OrderBy(file => file.Name, StringComparer.Ordinal).ToArray() ?? [];
        if (files.Any(file => file.Name.Length == 0 || !file.Name.All(character => char.IsAsciiLetterOrDigit(character) || character is '.' or '-' or '_'))
            || files.Select(file => file.Name).Distinct(StringComparer.Ordinal).Count() != files.Length)
            throw new ArgumentException("Os nomes dos anexos devem ser únicos e conter apenas letras ASCII, números, pontos, hífens ou sublinhados.", nameof(attachments));
        var pictures = cover?.Pictures() ?? [];
        var hasCover = pictures.Count > 0;
        var pageCount = pages.Length + (hasCover ? 1 : 0);
        var attachmentStart = 4 + pageCount * 2;
        var imageStart = attachmentStart + files.Length * 2;
        var names = files.Length == 0 ? "" : " /Names << /EmbeddedFiles << /Names [" + string.Join(" ",
            files.Select((file, index) => $"({file.Name}) {attachmentStart + index * 2} 0 R")) + "] >> >>";
        Write("%PDF-1.4\n%âãÏÓ\n");
        Object(1, $"<< /Type /Catalog /Pages 2 0 R{names} >>");
        Object(2, $"<< /Type /Pages /Count {pageCount} /Kids [{string.Join(" ", Enumerable.Range(0, pageCount).Select(i => $"{4 + i * 2} 0 R"))}] >>");
        Object(3, "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>");
        var brandIndex = imageStart + pictures.Count + (figure is null ? 0 : 1);
        var inlineIndex = brandIndex + (brand?.Logo is null ? 0 : 1);
        void Page(int page, string content, params string[] references)
        {
            if (brand is not null)
            {
                var band = new StringBuilder($"q {brand.Color.Pdf} rg 39 757 517 57 re f Q\n");
                if (brand.Accent is { } accent) band.Append($"q {accent.Pdf} rg 39 757 517 4 re f Q\n");
                var left = 52;
                if (brand.Logo is { } logo)
                {
                    var size = logo.Fit(64, 36);
                    band.Append("q 1 1 1 rg 49 765 74 41 re f Q\n");
                    band.Append($"q {size.Width} 0 0 {size.Height} {54 + (64 - size.Width) / 2} {767 + (36 - size.Height) / 2} cm /Marca Do Q\n");
                    references = [.. references, $"/Marca {brandIndex} 0 R"];
                    left = 136;
                }
                var ink = brand.Color.LightInk ? "1 1 1" : "0 0 0";
                void HeaderText(string label, int y, double maximum)
                {
                    if (label.Length == 0) return;
                    var size = Math.Min(maximum, (541 - left) / (label.Length * 0.93));
                    band.Append(FormattableString.Invariant($"q {ink} rg BT /F1 {size:0.0} Tf {left} {y} Td ({Escape(label)}) Tj ET Q\n"));
                }
                static string[] HeaderLines(string text)
                {
                    const int max = 58;
                    if (text.Length <= max) return text.Length == 0 ? [] : [text];
                    var split = text.LastIndexOf(' ', max);
                    if (split < Math.Max(24, text.Length - max)) split = max;
                    return [text[..split], text[split..].TrimStart()];
                }
                var name = HeaderLines(brand.Name);
                var contact = HeaderLines(brand.Contact);
                var y = 781 + (name.Length * 13 + contact.Length * 11 - 13) / 2;
                foreach (var line in name)
                {
                    HeaderText(line, y, 15);
                    y -= 13;
                }
                foreach (var line in contact)
                {
                    HeaderText(line, y - 1, 10);
                    y -= 11;
                }
                content = band.Append(content).ToString();
            }
            var resources = references.Length == 0 ? "" : $" /XObject << {string.Join(" ", references)} >>";
            if (!string.IsNullOrEmpty(footerLine))
            {
                var footer = footerLine.Replace('\r', ' ').Replace('\n', ' ');
                const int maximum = 80;
                if (footer.Length > maximum)
                {
                    var split = footer.LastIndexOf(' ', maximum);
                    if (split < 24) split = maximum;
                    ContentFooter(footer[..split], 50);
                    ContentFooter(footer[split..].TrimStart(), 39);
                }
                else ContentFooter(footer, 48);
                void ContentFooter(string line, int y)
                {
                    var size = Math.Min(9d, 500d / Math.Max(1, line.Length * 0.91));
                    content += FormattableString.Invariant($"BT /F1 {size:0.0} Tf 46 {y} Td ({Escape(line)}) Tj ET\n");
                }
            }
            Object(page, $"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Resources << /Font << /F1 3 0 R >>{resources} >> /Contents {page + 1} 0 R >>");
            Object(page + 1, $"<< /Length {Encoding.Latin1.GetByteCount(content)} >>\nstream\n{content}endstream");
        }
        if (hasCover)
        {
            var heading = cover!.Preview ? "(Pr\u00e9via para confer\u00eancia) Tj T* " : "";
            var content = new StringBuilder($"BT /F1 21 Tf 28 TL 60 750 Td ({Escape(cover.Title)}) Tj T* /F1 12 Tf {heading}({Escape(cover.Subtitle)}) Tj ET\n");
            var references = new List<string>(pictures.Count);
            var top = 674;
            for (var i = 0; i < pictures.Count; i++)
            {
                var picture = pictures[i];
                var x = (595 - picture.Width) / 2;
                var y = top - picture.Height;
                references.Add($"/Im{i} {imageStart + i} 0 R");
                content.Append($"q {picture.Width} 0 0 {picture.Height} {x} {y} cm /Im{i} Do Q\n");
                top = y - 16;
            }
            Page(4, content.ToString(), references.ToArray());
        }
        for (var i = 0; i < pages.Length; i++)
        {
            var page = (hasCover ? 6 : 4) + 2 * i;
            var backgrounds = new StringBuilder();
            var references = new List<string>();
            var text = new StringBuilder($"BT /F1 11 Tf 17 TL 46 {firstLine} Td\n");
            for (var lineIndex = 0; lineIndex < pages[i].Length; lineIndex++)
            {
                var line = pages[i][lineIndex];
                if (line.Background is { } color)
                {
                    var y = firstLine - 4 - lineIndex * 17;
                    backgrounds.Append($"q {color.Pdf} rg 39 {y} 517 16 re f Q\n");
                    if (color.LightInk) text.Append("1 1 1 rg ");
                }
                if (line.Figure is { } picture)
                {
                    var dimensions = InlineSize(picture);
                    var y = firstLine - lineIndex * 17 - 10 - dimensions.Height;
                    var reference = $"/Evidencia{inlineIndex}";
                    references.Add($"{reference} {inlineIndex++} 0 R");
                    backgrounds.Append($"q {dimensions.Width} 0 0 {dimensions.Height} 46 {y} cm {reference} Do Q\n");
                }
                text.Append($"({Escape(line.Text)}) Tj T*");
                if (line.Background is { LightInk: true }) text.Append(" 0 0 0 rg");
                text.Append('\n');
            }
            var content = backgrounds.Append(text).Append("ET\n");
            if (figure is not null && figureSize is { } placed && i == pages.Length - 1)
            {
                var captionY = CaptionY(pages[i].Length);
                var imageY = captionY - placed.Height - 10;
                content.Append($"BT /F1 11 Tf 46 {captionY} Td ({Escape(figure.Caption)}) Tj ET\n");
                content.Append($"q {placed.Width} 0 0 {placed.Height} 46 {imageY} cm /Figura Do Q\n");
                references.Add($"/Figura {imageStart + pictures.Count} 0 R");
            }
            Page(page, content.ToString(), references.ToArray());
        }
        for (var i = 0; i < files.Length; i++)
        {
            var file = files[i];
            var specification = attachmentStart + i * 2;
            var embedded = specification + 1;
            Object(specification, $"<< /Type /Filespec /F ({file.Name}) /EF << /F {embedded} 0 R >> >>");
            positions.Add(stream.Position);
            Write($"{embedded} 0 obj\n<< /Type /EmbeddedFile /Subtype /application#2Fpdf /Length {file.Content.Length} >>\nstream\n");
            stream.Write(file.Content);
            Write("\nendstream\nendobj\n");
        }
        var images = pictures.Select(picture => picture.Image);
        if (figure is not null) images = images.Append(figure.Image);
        if (brand?.Logo is { } companyLogo) images = images.Append(companyLogo);
        images = images.Concat(body.Where(line => line.Figure is not null).Select(line => line.Figure!.Image));
        var imageIndex = imageStart;
        foreach (var image in images)
        {
            positions.Add(stream.Position);
            Write($"{imageIndex++} 0 obj\n<< /Type /XObject /Subtype /Image /Width {image.Width} /Height {image.Height} " +
                $"/ColorSpace /DeviceRGB /BitsPerComponent 8 /Filter /DCTDecode /Length {image.Jpeg.Length} >>\nstream\n");
            stream.Write(image.Jpeg);
            Write("\nendstream\nendobj\n");
        }
        var start = stream.Position;
        Write($"xref\n0 {positions.Count}\n0000000000 65535 f \n");
        foreach (var item in positions.Skip(1)) Write(item.ToString("D10", CultureInfo.InvariantCulture) + " 00000 n \n");
        Write($"trailer\n<< /Size {positions.Count} /Root 1 0 R >>\nstartxref\n{start}\n%%EOF\n");
        return stream.ToArray();
    }
}
