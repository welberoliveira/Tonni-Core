namespace Tonni.Application;

public sealed record WhatsAppWebhook(Uri Endpoint, string Token)
{
    public static WhatsAppWebhook? FromSettings(string? endpoint, string? token, bool allowLocalHttp = false)
    {
        if (string.IsNullOrWhiteSpace(token) || !Uri.TryCreate(endpoint, UriKind.Absolute, out var uri) ||
            !(uri.Scheme == Uri.UriSchemeHttps || allowLocalHttp && uri.Scheme == Uri.UriSchemeHttp && uri.IsLoopback) || uri.UserInfo.Length != 0)
            return null;
        return new(uri, token);
    }

    internal static string? BrazilianPhone(string? value)
    {
        var digits = string.Concat((value ?? "").Where(char.IsAsciiDigit));
        if (digits.Length is 10 or 11) digits = "55" + digits;
        return digits.Length is 12 or 13 && digits.StartsWith("55", StringComparison.Ordinal) ? digits : null;
    }
}
