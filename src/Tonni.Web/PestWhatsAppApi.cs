using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.EntityFrameworkCore;
using MySql.Data.MySqlClient;
using Tonni.Application;

namespace Tonni.Web;

public sealed record PestWhatsAppLink(string Number, string Url);

public sealed class PestWhatsAppSettings(IConfiguration configuration)
{
    internal const string Phrase = "Quero um orçamento";
    private IConfigurationSection Section => configuration.GetSection("Tonni:WhatsAppCaptacao");
    internal string? Secret => Section["SegredoAplicativo"] is { Length: >= 16 and <= 512 } value ? value : null;
    internal string? Verification => Section["TokenVerificacao"] is { Length: >= 20 and <= 512 } value ? value : null;
    internal bool Enabled => Secret is not null && Verification is not null;

    internal (Guid Company, Guid Branch)? Destination(string? account, string? phoneId)
    {
        if (!Digits(account, 1, 30) || !Digits(phoneId, 1, 30) || ReadChannel(Section.GetSection("Canais").GetSection(phoneId!)) is not { } channel
            || channel.Account != account) return null;
        return (channel.Company, channel.Branch);
    }

    public IReadOnlyList<PestWhatsAppLink> Links(Guid company, Guid branch)
    {
        if (!Enabled) return [];
        return Section.GetSection("Canais").GetChildren().Select(ReadChannel).OfType<Channel>()
            .Where(channel => channel.Company == company && channel.Branch == branch)
            .Select(channel => channel.Number).OfType<string>().Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)
            .Select(number => new PestWhatsAppLink("+" + number, $"https://wa.me/{number}?text={Uri.EscapeDataString(Phrase)}")).ToArray();
    }

    internal static bool Digits(string? value, int minimum, int maximum) =>
        value is not null && value.Length >= minimum && value.Length <= maximum && value.All(char.IsAsciiDigit);

    private sealed record Channel(Guid Company, Guid Branch, string Account, string? Number);

    private static Channel? ReadChannel(IConfigurationSection entry)
    {
        var account = entry["ContaWhatsApp"];
        var number = entry["NumeroPublico"];
        if (!Digits(entry.Key, 1, 30) || !Digits(account, 1, 30) || !Guid.TryParse(entry["Empresa"], out var company) || company == Guid.Empty
            || !Guid.TryParse(entry["Filial"], out var branch) || branch == Guid.Empty) return null;
        return new(company, branch, account!, Digits(number, 8, 15) ? number : null);
    }
}

internal static class PestWhatsAppApi
{
    public const string Path = "/api/v1/captacao/whatsapp";
    private const int BodyLimit = 3 * 1024 * 1024;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { MaxDepth = 32 };
    private static readonly CompareInfo Portuguese = CultureInfo.GetCultureInfo("pt-BR").CompareInfo;
    private static readonly string[] Phrases = [PestWhatsAppSettings.Phrase, "Gostaria de um orçamento", "Solicito um orçamento", "Orçamento"];

    private sealed record Envelope([property: JsonPropertyName("object")] string? Object, Entry?[]? Entry);
    private sealed record Entry(string? Id, Change?[]? Changes);
    private sealed record Change(string? Field, Delivery? Value);
    private sealed record Delivery(Metadata? Metadata, Contact?[]? Contacts, Message?[]? Messages);
    private sealed record Metadata([property: JsonPropertyName("phone_number_id")] string? PhoneId);
    private sealed record Contact([property: JsonPropertyName("wa_id")] string? Id, [property: JsonPropertyName("user_id")] string? UserId,
        Profile? Profile);
    private sealed record Profile(string? Name);
    private sealed record Message(string? Id, string? From, [property: JsonPropertyName("from_user_id")] string? UserId, string? Timestamp,
        string? Type, MessageText? Text);
    private sealed record MessageText(string? Body);

    public static void MapPestWhatsAppApi(this WebApplication app)
    {
        var callback = app.MapGroup(Path).AllowAnonymous().RequireRateLimiting("captacao-whatsapp");
        callback.MapGet("", Verify).WithName("VerificarCanalWhatsAppDedetizacao");
        callback.MapPost("", ReceiveAsync).WithName("ReceberOrcamentoWhatsAppDedetizacao");
    }

    private static IResult Verify(HttpRequest request, PestWhatsAppSettings settings, IHostEnvironment environment)
    {
        if (!settings.Enabled || settings.Verification is not { } token) return Results.NotFound();
        if (!Secure(request, environment)) return Results.StatusCode(StatusCodes.Status400BadRequest);
        var query = request.Query;
        var candidate = query["hub.verify_token"];
        var challenge = query["hub.challenge"];
        if (query["hub.mode"] != "subscribe" || candidate.Count != 1 || candidate[0] is not { Length: > 0 and <= 512 } value
            || challenge.Count != 1 || challenge[0] is not { Length: > 0 and <= 256 } response
            || !CryptographicOperations.FixedTimeEquals(Digest(token), Digest(value))) return Results.StatusCode(StatusCodes.Status403Forbidden);
        return Results.Text(response, "text/plain", Encoding.UTF8);
    }

    private static async Task<IResult> ReceiveAsync(HttpRequest request, PestWhatsAppSettings settings, IHostEnvironment environment,
        PestIntake intake, CancellationToken ct)
    {
        if (!settings.Enabled || settings.Secret is not { } secret) return Results.NotFound();
        if (!Secure(request, environment)) return Results.StatusCode(StatusCodes.Status400BadRequest);
        var signature = request.Headers["X-Hub-Signature-256"];
        if (signature.Count != 1 || signature[0] is not { Length: 71 } header || !header.StartsWith("sha256=", StringComparison.Ordinal)
            || !header.AsSpan(7).ContainsOnlyHex()) return Results.StatusCode(StatusCodes.Status401Unauthorized);
        if (!request.HasJsonContentType()) return Results.StatusCode(StatusCodes.Status415UnsupportedMediaType);
        if (request.ContentLength > BodyLimit) return Results.StatusCode(StatusCodes.Status413PayloadTooLarge);
        if (request.HttpContext.Features.Get<IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } limit) limit.MaxRequestBodySize = BodyLimit;
        try
        {
            using var body = new MemoryStream();
            var buffer = new byte[8192];
            int read;
            while ((read = await request.Body.ReadAsync(buffer, ct)) > 0)
            {
                if (body.Length + read > BodyLimit) return Results.StatusCode(StatusCodes.Status413PayloadTooLarge);
                body.Write(buffer, 0, read);
            }
            var bytes = body.GetBuffer().AsMemory(0, (int)body.Length);
            if (!CryptographicOperations.FixedTimeEquals(Convert.FromHexString(header.AsSpan(7)),
                HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), bytes.Span))) return Results.StatusCode(StatusCodes.Status401Unauthorized);
            var payload = JsonSerializer.Deserialize<Envelope>(bytes.Span, Json);
            if (payload?.Object == "whatsapp_business_account") await ProcessAsync(payload, settings, intake, ct);
            return Results.Ok();
        }
        catch (BadHttpRequestException error) when (error.StatusCode == 413) { return Results.StatusCode(StatusCodes.Status413PayloadTooLarge); }
        catch (JsonException) { return Results.StatusCode(StatusCodes.Status400BadRequest); }
        catch (Exception error) when (error is MySqlException { Number: 1205 or 1213 }
            || error is DbUpdateException { InnerException: MySqlException { Number: 1062 or 1205 or 1213 } })
        { return Results.StatusCode(StatusCodes.Status503ServiceUnavailable); }
    }

    private static async Task ProcessAsync(Envelope payload, PestWhatsAppSettings settings, PestIntake intake, CancellationToken ct)
    {
        var latest = DateTimeOffset.UtcNow.AddMinutes(5).ToUnixTimeSeconds();
        foreach (var entry in payload.Entry ?? [])
        foreach (var change in entry?.Changes ?? [])
        {
            if (change is not { Field: "messages", Value: { } delivery } || delivery.Metadata?.PhoneId is not { } phoneId
                || settings.Destination(entry!.Id, phoneId) is not { } scope) continue;
            foreach (var message in delivery.Messages ?? [])
            {
                if (message is not { Type: "text", Text.Body: { Length: > 0 and <= 8192 } text, Id: { Length: > 0 and <= 320 } id }
                    || !long.TryParse(message.Timestamp, NumberStyles.None, CultureInfo.InvariantCulture, out var seconds)
                    || seconds < 946684800 || seconds > latest || !IsQuoteRequest(text)) continue;
                var phone = PestWhatsAppSettings.Digits(message.From, 8, 15) ? message.From : null;
                var userId = UserId(message.UserId);
                if (phone is null && userId is null) continue;
                var name = delivery.Contacts?.FirstOrDefault(contact => contact is not null
                    && (userId is not null && contact.UserId == userId || phone is not null && contact.Id == phone))?.Profile?.Name?.Trim();
                if (name?.Length > 150) name = null;
                await intake.ReceiveWhatsAppAsync(scope.Company, scope.Branch, $"{entry.Id}/{phoneId}/{id}", new(phone, userId, name), text,
                    DateTimeOffset.FromUnixTimeSeconds(seconds), ct);
            }
        }
    }

    private static bool IsQuoteRequest(string text)
    {
        var start = text.TrimStart().Normalize();
        return Phrases.Any(phrase => start.Length >= phrase.Length
            && Portuguese.Compare(start, 0, phrase.Length, phrase, 0, phrase.Length, CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) == 0
            && (start.Length == phrase.Length || !char.IsLetterOrDigit(start[phrase.Length])));
    }

    private static string? UserId(string? value) => value is { Length: >= 3 and <= 64 }
        && value.All(character => char.IsAsciiLetterOrDigit(character) || character is '.' or '_' or '-') ? value : null;

    private static bool ContainsOnlyHex(this ReadOnlySpan<char> value)
    {
        foreach (var character in value)
            if (!char.IsAsciiHexDigit(character)) return false;
        return true;
    }

    private static bool Secure(HttpRequest request, IHostEnvironment environment) => request.IsHttps
        || environment.IsDevelopment() && request.HttpContext.Connection.RemoteIpAddress is { } remote && IPAddress.IsLoopback(remote);

    private static byte[] Digest(string value) => SHA256.HashData(Encoding.UTF8.GetBytes(value));
}
