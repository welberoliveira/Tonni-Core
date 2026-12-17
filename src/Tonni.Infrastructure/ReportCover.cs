using SkiaSharp;

namespace Tonni.Infrastructure;

public sealed record ReportImage(byte[] Jpeg, int Width, int Height)
{
    public (int Width, int Height) Fit(int width, int height)
    {
        var scale = Math.Min((double)width / Width, (double)height / Height);
        return (Math.Max(1, (int)(Width * scale)), Math.Max(1, (int)(Height * scale)));
    }

    public static ReportImage? Normalize(byte[] input, int maxSide, bool allowWebp = false)
    {
        using var target = ReadNormalized(input, maxSide, allowWebp);
        using var jpeg = target?.Encode(SKEncodedImageFormat.Jpeg, 85);
        return jpeg is null ? null : new(jpeg.ToArray(), target!.Width, target.Height);
    }

    public static byte[]? NormalizeLogo(byte[] input, int maxSide)
    {
        using var bitmap = ReadNormalized(input, maxSide, allowWebp: false, transparent: true);
        using var png = bitmap?.Encode(SKEncodedImageFormat.Png, 100);
        return png?.ToArray();
    }

    internal static SKBitmap? ReadNormalized(byte[] input, int maxSide, bool allowWebp, bool transparent = false)
    {
        using var data = SKData.CreateCopy(input);
        using var codec = SKCodec.Create(data);
        if (codec is null || !(codec.EncodedFormat is SKEncodedImageFormat.Png or SKEncodedImageFormat.Jpeg
            || allowWebp && codec.EncodedFormat == SKEncodedImageFormat.Webp))
            return null;
        var info = codec.Info;
        if (info.Width is < 1 or > 8192 || info.Height is < 1 or > 8192 || (long)info.Width * info.Height > 16_000_000)
            return null;
        var pixels = new SKImageInfo(info.Width, info.Height, SKColorType.Rgba8888, SKAlphaType.Premul);
        using var source = new SKBitmap(pixels);
        if (codec.GetPixels(pixels, source.GetPixels()) != SKCodecResult.Success)
            return null;
        var scale = Math.Min(1, (double)maxSide / Math.Max(info.Width, info.Height));
        var width = Math.Max(1, (int)(info.Width * scale));
        var height = Math.Max(1, (int)(info.Height * scale));
        var origin = codec.EncodedOrigin;
        var rotated = origin is SKEncodedOrigin.LeftTop or SKEncodedOrigin.RightTop or SKEncodedOrigin.RightBottom or SKEncodedOrigin.LeftBottom;
        var target = new SKBitmap(rotated ? height : width, rotated ? width : height);
        using var canvas = new SKCanvas(target);
        canvas.Clear(transparent ? SKColors.Transparent : SKColors.White);
        switch (origin)
        {
            case SKEncodedOrigin.TopRight: canvas.Translate(width, 0); canvas.Scale(-1, 1); break;
            case SKEncodedOrigin.BottomRight: canvas.Translate(width, height); canvas.RotateDegrees(180); break;
            case SKEncodedOrigin.BottomLeft: canvas.Translate(0, height); canvas.Scale(1, -1); break;
            case SKEncodedOrigin.LeftTop: canvas.RotateDegrees(90); canvas.Scale(1, -1); break;
            case SKEncodedOrigin.RightTop: canvas.Translate(height, 0); canvas.RotateDegrees(90); break;
            case SKEncodedOrigin.RightBottom: canvas.Translate(height, width); canvas.RotateDegrees(90); canvas.Scale(-1, 1); break;
            case SKEncodedOrigin.LeftBottom: canvas.Translate(0, width); canvas.RotateDegrees(-90); break;
        }
        canvas.DrawBitmap(source, new SKRect(0, 0, width, height), new SKSamplingOptions(SKFilterMode.Linear));
        canvas.Flush();
        return target;
    }

    public static bool ContainsDrawnSignature(byte[] input)
    {
        using var data = SKData.CreateCopy(input);
        using var codec = SKCodec.Create(data);
        if (codec is null || codec.EncodedFormat != SKEncodedImageFormat.Png || codec.Info.Width is < 32 or > 1024
            || codec.Info.Height is < 16 or > 512) return false;
        var info = new SKImageInfo(codec.Info.Width, codec.Info.Height, SKColorType.Rgba8888, SKAlphaType.Premul);
        using var bitmap = new SKBitmap(info);
        if (codec.GetPixels(info, bitmap.GetPixels()) != SKCodecResult.Success) return false;
        return bitmap.Pixels.Count(pixel => pixel.Alpha >= 32 && Math.Min(pixel.Red, Math.Min(pixel.Green, pixel.Blue)) < 220) >= 12;
    }
}

public sealed record ReportCover(string Title, string Subtitle, ReportImage? Logo, ReportImage? Artwork, bool Preview = false)
{
    internal IReadOnlyList<(ReportImage Image, string Description, int Width, int Height)> Pictures()
    {
        var pictures = new List<(ReportImage, string, int, int)>();
        if (Logo is not null)
        {
            var size = Logo.Fit(164, 60);
            pictures.Add((Logo, "Logotipo da empresa", size.Width, size.Height));
        }
        if (Artwork is not null)
        {
            var size = Artwork.Fit(475, 515);
            pictures.Add((Artwork, "Capa personalizada", size.Width, size.Height));
        }
        return pictures;
    }
}
