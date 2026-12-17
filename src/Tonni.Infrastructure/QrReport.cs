using System.Runtime.InteropServices;
using SkiaSharp;
using ZXing;
using ZXing.QrCode;
using ZXing.QrCode.Internal;

namespace Tonni.Infrastructure;

public static class QrReport
{
    public static ReportImage Render(string value)
    {
        var writer = new BarcodeWriterPixelData
        {
            Format = BarcodeFormat.QR_CODE,
            Options = new QrCodeEncodingOptions { Width = 360, Height = 360, Margin = 4, ErrorCorrection = ErrorCorrectionLevel.M }
        };
        var code = writer.Write(value);
        using var bitmap = new SKBitmap(code.Width, code.Height, SKColorType.Bgra8888, SKAlphaType.Opaque);
        Marshal.Copy(code.Pixels, 0, bitmap.GetPixels(), code.Pixels.Length);
        using var jpeg = bitmap.Encode(SKEncodedImageFormat.Jpeg, 100);
        return new(jpeg.ToArray(), code.Width, code.Height);
    }
}
