using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using Tonni.Modules;

namespace Tonni.Infrastructure;

public static class IdentitySecurity
{
    private const string Alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
    private static readonly PasswordHasher<Credential> Hasher = new(Options.Create(new PasswordHasherOptions { IterationCount = 210_000 }));
    private static readonly string UnknownPassword = HashPassword("Conta inexistente " + Token());

    public static string Token() => Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
    public static string Hash(string input) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(input)));
    public static string HashPassword(string password) => Hasher.HashPassword(new Credential(), password);
    public static PasswordVerificationResult Verify(string? hash, string password)
    {
        var verified = Hasher.VerifyHashedPassword(new Credential(), hash ?? UnknownPassword, password);
        return hash is null ? PasswordVerificationResult.Failed : verified;
    }

    public static string? ValidatePassword(string? password, string? confirmation) =>
        password is not { Length: >= 15 and <= 128 } ? "Use uma senha de 15 a 128 caracteres."
        : password != confirmation ? "As senhas precisam ser iguais." : null;

    public static string CreateSecret()
    {
        var bytes = RandomNumberGenerator.GetBytes(20);
        var output = new StringBuilder(32);
        int bits = 0, buffer = 0;
        foreach (var value in bytes)
        {
            buffer = (buffer << 8) | value;
            bits += 8;
            while (bits >= 5)
            {
                bits -= 5;
                output.Append(Alphabet[(buffer >> bits) & 31]);
            }
        }
        return output.ToString();
    }

    public static long? MatchTotp(string secret, string code, DateTimeOffset now, long lastUsed)
    {
        if (code.Length != 6 || !code.All(char.IsAsciiDigit)) return null;
        Span<byte> key = stackalloc byte[20];
        int bits = 0, buffer = 0, index = 0;
        foreach (var letter in secret)
        {
            var value = Alphabet.IndexOf(letter);
            if (value < 0) return null;
            buffer = (buffer << 5) | value;
            bits += 5;
            if (bits < 8) continue;
            bits -= 8;
            if (index == key.Length) return null;
            key[index++] = (byte)(buffer >> bits);
        }
        if (index != key.Length) return null;

        var current = now.ToUnixTimeSeconds() / 30;
        Span<byte> counter = stackalloc byte[8];
        for (var step = current - 1; step <= current + 1; step++)
        {
            if (step <= lastUsed) continue;
            BinaryPrimitives.WriteInt64BigEndian(counter, step);
            var digest = HMACSHA1.HashData(key, counter);
            var offset = digest[^1] & 15;
            var number = (BinaryPrimitives.ReadInt32BigEndian(digest.AsSpan(offset, 4)) & int.MaxValue) % 1_000_000;
            var expected = number.ToString("D6", System.Globalization.CultureInfo.InvariantCulture);
            if (CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(expected), Encoding.ASCII.GetBytes(code))) return step;
        }
        return null;
    }

    public static IDataProtectionBuilder UseTonniIdentityKeys(this IDataProtectionBuilder builder, Product product, string directory)
    {
        builder.SetApplicationName("tonni-" + product.Slug).PersistKeysToFileSystem(Directory.CreateDirectory(Path.GetFullPath(directory)));
        if (OperatingSystem.IsWindows()) builder.ProtectKeysWithDpapi();
        return builder;
    }
}

public sealed record IdentityMessage(string Email, string Title, string Message);

public static class IdentityOutbox
{
    private const string Purpose = "Tonni.Identidade.Email.v1";

    public static void Add(TonniDb db, IDataProtectionProvider protection, IdentityMessage message, DateTimeOffset expires, DateTimeOffset now,
        Guid? company = null) =>
        db.IdentityMails.Add(new IdentityMail { Payload = protection.CreateProtector(Purpose).Protect(JsonSerializer.Serialize(message)),
            CompanyId = IdentityModel.ScopesMailByCompany(db.ProductSlug) ? company : null, Expires = expires, Available = now });

    public static IdentityMessage Read(IDataProtectionProvider protection, string payload) =>
        JsonSerializer.Deserialize<IdentityMessage>(protection.CreateProtector(Purpose).Unprotect(payload))
            ?? throw new InvalidOperationException("Mensagem de identidade inválida.");
}
