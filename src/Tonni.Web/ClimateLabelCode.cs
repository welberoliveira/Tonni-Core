using System.Text;
using Tonni.Application;
using ZXing;
using ZXing.QrCode;
using ZXing.QrCode.Internal;

namespace Tonni.Web;

internal static class ClimateLabelCode
{
    public const int ImageLimit = 768;
    public const string EquipmentPath = "/equipamentos/";

    public static string Render(ProductSession session, Guid id)
    {
        var link = session.PublicOrigin + session.Product.Prefix + EquipmentPath + id.ToString("D");
        return QrLabel.Render(link);
    }

    public static Guid Decode(ProductSession session, byte[] pixels, int width, int height)
    {
        var reader = new BarcodeReaderGeneric { AutoRotate = true };
        reader.Options.PossibleFormats = [BarcodeFormat.QR_CODE];
        reader.Options.TryHarder = true;
        var result = reader.Decode(pixels, width, height, RGBLuminanceSource.BitmapFormat.Gray8);
        if (result is null) throw new InvalidData("Nenhum QR legível na imagem. Fotografe a etiqueta de perto e com boa iluminação.");

        var prefix = session.Product.Prefix + EquipmentPath;
        if (!Uri.TryCreate(result.Text, UriKind.Absolute, out var link)
            || !string.Equals(link.GetLeftPart(UriPartial.Authority), session.PublicOrigin, StringComparison.OrdinalIgnoreCase)
            || link.UserInfo.Length != 0 || link.Query.Length != 0 || link.Fragment.Length != 0
            || !link.AbsolutePath.StartsWith(prefix, StringComparison.Ordinal)
            || !Guid.TryParseExact(link.AbsolutePath.AsSpan(prefix.Length), "D", out var id))
            throw new InvalidData("O QR lido não é uma etiqueta de equipamento deste endereço Tonni.");
        return id;
    }
}

internal static class QrLabel
{
    public static string Render(string link)
    {
        var writer = new BarcodeWriterSvg
        {
            Format = BarcodeFormat.QR_CODE,
            Options = new QrCodeEncodingOptions { Width = 240, Height = 240, Margin = 4, ErrorCorrection = ErrorCorrectionLevel.M }
        };
        return "data:image/svg+xml;base64," + Convert.ToBase64String(Encoding.UTF8.GetBytes(writer.Write(link).Content));
    }
}
