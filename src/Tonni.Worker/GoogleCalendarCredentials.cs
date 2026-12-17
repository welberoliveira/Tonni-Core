using System.Collections.Concurrent;
using System.Text.Json;
using Google.Apis.Auth.OAuth2;
using Microsoft.Extensions.Configuration;
using Tonni.Application;

namespace Tonni.Worker;

internal sealed class GoogleCalendarCredentials(IConfiguration configuration) : IRentalCalendarToken
{
    private const string Scope = "https://www.googleapis.com/auth/calendar.events";
    private const string TokenEndpoint = "https://oauth2.googleapis.com/token";
    private readonly ConcurrentDictionary<string, GoogleCredential> credentials = new(StringComparer.Ordinal);

    public async Task<string> GetAsync(Guid branch, CancellationToken ct)
    {
        var file = configuration[$"{RentalCalendarDestinations.BranchKey(branch)}:ServiceAccountFile"];
        if (string.IsNullOrWhiteSpace(file) || !Path.IsPathFullyQualified(file) || !File.Exists(file))
            throw new ExternalUnavailable("Configure a conta de serviço do Google Calendar para a filial.");
        if (!credentials.TryGetValue(file, out var credential))
        {
            await using var stream = File.OpenRead(file);
            if (stream.Length > 65_536) throw new InvalidData("Arquivo de credencial do Google Calendar inválido.");
            using var document = await JsonDocument.ParseAsync(stream, cancellationToken: ct);
            if (document.RootElement.ValueKind != JsonValueKind.Object
                || !document.RootElement.TryGetProperty("type", out var kind) || kind.GetString() != "service_account"
                || !document.RootElement.TryGetProperty("token_uri", out var endpoint) || endpoint.GetString() != TokenEndpoint)
                throw new InvalidData("Use a credencial de uma conta de serviço do Google.");
            credential = CredentialFactory.FromJson(document.RootElement.GetRawText(), "service_account").CreateScoped(Scope);
            credentials[file] = credential;
        }
        return await ((ITokenAccess)credential).GetAccessTokenForRequestAsync(cancellationToken: ct);
    }
}
