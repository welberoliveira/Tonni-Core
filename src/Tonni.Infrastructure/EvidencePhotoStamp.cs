using SkiaSharp;

namespace Tonni.Infrastructure;

public static class EvidencePhotoStamp
{
    // Five columns and seven rows. The stamp only uses numeric dates, coordinates and ASCII punctuation.
    private static readonly IReadOnlyDictionary<char, byte[]> Glyphs = new Dictionary<char, byte[]>
    {
        ['0'] = [14, 17, 19, 21, 25, 17, 14],
        ['1'] = [4, 12, 4, 4, 4, 4, 14],
        ['2'] = [14, 17, 1, 2, 4, 8, 31],
        ['3'] = [30, 1, 1, 14, 1, 1, 30],
        ['4'] = [2, 6, 10, 18, 31, 2, 2],
        ['5'] = [31, 16, 16, 30, 1, 1, 30],
        ['6'] = [6, 8, 16, 30, 17, 17, 14],
        ['7'] = [31, 1, 2, 4, 8, 8, 8],
        ['8'] = [14, 17, 17, 14, 17, 17, 14],
        ['9'] = [14, 17, 17, 15, 1, 2, 12],
        ['G'] = [14, 17, 16, 23, 17, 17, 14],
        ['P'] = [30, 17, 17, 30, 16, 16, 16],
        ['S'] = [15, 16, 16, 14, 1, 1, 30],
        ['-'] = [0, 0, 0, 31, 0, 0, 0],
        ['.'] = [0, 0, 0, 0, 0, 12, 12],
        [','] = [0, 0, 0, 0, 0, 12, 8],
        [':'] = [0, 12, 12, 0, 12, 12, 0],
        ['/'] = [1, 1, 2, 4, 8, 16, 16]
    };

    public static byte[]? Mark(byte[] input, string coordinates, string time)
    {
        using var source = ReportImage.ReadNormalized(input, 1280, false);
        if (source is null) return null;

        var width = Math.Max(source.Width, 360);
        var height = Math.Max(source.Height, 90);
        var scale = width >= 960 ? 3 : 2;
        var inset = scale * 5;
        var stampWidth = Math.Max(coordinates.Length, time.Length) * 6 * scale + inset * 2;
        var stampHeight = 18 * scale + inset * 2;
        using var output = new SKBitmap(width, height);
        using var canvas = new SKCanvas(output);
        canvas.Clear(SKColors.White);
        var pictureScale = Math.Min((float)width / source.Width, (float)height / source.Height);
        var photoWidth = source.Width * pictureScale;
        var photoHeight = source.Height * pictureScale;
        var left = (width - photoWidth) / 2;
        var top = (height - photoHeight) / 2;
        canvas.DrawBitmap(source, new SKRect(left, top, left + photoWidth, top + photoHeight), new SKSamplingOptions(SKFilterMode.Linear));
        var x = width - stampWidth - inset;
        var y = height - stampHeight - inset;
        using var background = new SKPaint { Color = new SKColor(12, 18, 27, 230) };
        using var lettering = new SKPaint { Color = SKColors.White };
        canvas.DrawRect(x, y, stampWidth, stampHeight, background);
        DrawLine(canvas, lettering, coordinates, x + inset, y + inset, scale);
        DrawLine(canvas, lettering, time, x + inset, y + inset + 10 * scale, scale);
        canvas.Flush();
        using var jpeg = output.Encode(SKEncodedImageFormat.Jpeg, 85);
        return jpeg?.ToArray();
    }

    private static void DrawLine(SKCanvas canvas, SKPaint paint, string text, int x, int y, int scale)
    {
        foreach (var character in text)
        {
            if (Glyphs.TryGetValue(character, out var rows))
            {
                for (var row = 0; row < rows.Length; row++)
                for (var column = 0; column < 5; column++)
                    if ((rows[row] & (1 << (4 - column))) != 0)
                        canvas.DrawRect(x + column * scale, y + row * scale, scale, scale, paint);
            }
            x += 6 * scale;
        }
    }
}
