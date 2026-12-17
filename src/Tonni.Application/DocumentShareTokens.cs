using System.Net.Mail;
using System.Security.Cryptography;
using System.Text;

namespace Tonni.Application;

internal static class DocumentShareTokens
{
    public static string Create() => Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));
    public static bool IsCode(string? token) => token is { Length: 64 } && token.All(ch => ch is >= '0' and <= '9' or >= 'a' and <= 'f');
    public static string Hash(string token) => Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(token)));

    public static bool IsEmail(string? value) => value is { Length: > 0 and <= 254 }
        && MailAddress.TryCreate(value, out var parsed) && value == parsed.Address;

    public static string MaskEmail(string? address) => IsEmail(address)
        ? address![..1] + "•••" + address[address.LastIndexOf('@')..] : "Endereço protegido";

    public static string Origin(string? value, bool development, string segment)
    {
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) || !(uri.Scheme == Uri.UriSchemeHttps
                || development && uri.Scheme == Uri.UriSchemeHttp && uri.IsLoopback) || uri.UserInfo.Length != 0
            || uri.AbsolutePath != "/" || uri.Query.Length != 0 || uri.Fragment.Length != 0)
            throw new InvalidOperationException($"Configure o endereço público de {segment} no worker.");
        return uri.GetLeftPart(UriPartial.Authority);
    }
}
