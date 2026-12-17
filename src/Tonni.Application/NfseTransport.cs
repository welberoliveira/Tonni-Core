using System.IO.Compression;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using Microsoft.Extensions.Configuration;

namespace Tonni.Application;

public sealed record NfseCredentials(string? Certificate, string? Password, string? DpsXsd);
public sealed record NfseOutcome(string Status, string Message, string? Key = null, byte[]? Invoice = null);

public sealed class NfseTransport(Func<Guid, Guid, NfseCredentials> credentials)
{
    private static readonly Uri Restricted = new("https://sefin.producaorestrita.nfse.gov.br/API/SefinNacional/");

    public static NfseTransport FromConfiguration(IConfiguration config) => new((company, branch) =>
    {
        var data = config.GetSection($"Tonni:Nfse:Credenciais:{company:D}:{branch:D}");
        return config.GetValue<bool>("Tonni:Nfse:HabilitarProducaoRestrita")
            ? new(data["Certificado"], data["Senha"], config["Tonni:Nfse:DpsXsd"])
            : new(null, null, null);
    });

    public NfseCredentials Material(Guid company, Guid branch) => credentials(company, branch);
    public bool IsConfigured(Guid company, Guid branch)
    {
        var material = Material(company, branch);
        return File.Exists(material.Certificate) && File.Exists(material.DpsXsd);
    }

    public async Task<NfseOutcome> RunAsync(Guid company, Guid branch, string dps, byte[] xml, bool query, CancellationToken ct)
    {
        var material = Material(company, branch);
        if (!File.Exists(material.Certificate)) return Missing(query);
        X509Certificate2 certificate;
        try { certificate = X509CertificateLoader.LoadPkcs12FromFile(material.Certificate!, material.Password, X509KeyStorageFlags.EphemeralKeySet); }
        catch (Exception error) when (error is CryptographicException or IOException or UnauthorizedAccessException) { return Missing(query); }
        using (certificate)
        {
            var now = DateTime.UtcNow;
            if (!certificate.HasPrivateKey || certificate.NotBefore.ToUniversalTime() > now || certificate.NotAfter.ToUniversalTime() <= now)
                return Missing(query);
            using var handler = new HttpClientHandler { AllowAutoRedirect = false, ClientCertificateOptions = ClientCertificateOption.Manual };
            handler.ClientCertificates.Add(certificate);
            using var client = new HttpClient(handler) { BaseAddress = Restricted, Timeout = TimeSpan.FromSeconds(20) };
            return await ExchangeAsync(client, dps, xml, query, ct);
        }
    }

    public static async Task<NfseOutcome> ExchangeAsync(HttpClient client, string dps, byte[] xml, bool query, CancellationToken ct)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(TimeSpan.FromSeconds(25));
        var requestToken = deadline.Token;
        try
        {
            if (query) return await LocateAsync(client, dps, requestToken) ?? Uncertain("A SEFIN ainda não localizou uma nota para esta DPS.");
            using var request = new HttpRequestMessage(HttpMethod.Post, "nfse") { Content = JsonContent.Create(new { dpsXmlGZipB64 = Compress(xml) }) };
            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, requestToken);
            if (response.IsSuccessStatusCode)
            {
                using var accepted = await ReadJsonAsync(response, requestToken);
                return Invoice(accepted.RootElement, dps, null);
            }

            if (response.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.UnprocessableEntity or HttpStatusCode.Conflict)
            {
                using var rejected = await ReadJsonAsync(response, requestToken);
                var rejection = Rejection(rejected.RootElement);
                var recovered = await LocateAsync(client, dps, requestToken);
                return recovered ?? (rejection is not null ? new(Nfse.Rejected, rejection)
                    : Uncertain("A SEFIN retornou uma resposta de erro sem confirmação sobre a emissão."));
            }
            return Uncertain("A SEFIN não confirmou o envio. Consulte a DPS antes de outra tentativa.");
        }
        catch (Exception error) when (!ct.IsCancellationRequested && error is HttpRequestException or OperationCanceledException or IOException
            or System.IO.InvalidDataException or JsonException or FormatException)
        {
            return Uncertain("A comunicação com a SEFIN foi interrompida ou o retorno não pôde ser conferido. Consulte a DPS.");
        }
    }

    private static async Task<NfseOutcome?> LocateAsync(HttpClient client, string dps, CancellationToken ct)
    {
        using var query = new HttpRequestMessage(HttpMethod.Get, "dps/" + Uri.EscapeDataString(dps));
        using var located = await client.SendAsync(query, HttpCompletionOption.ResponseHeadersRead, ct);
        if (located.StatusCode == HttpStatusCode.NotFound) return null;
        if (!located.IsSuccessStatusCode) return Uncertain("A SEFIN não confirmou a consulta pelo identificador da DPS.");
        using var result = await ReadJsonAsync(located, ct);
        var key = String(result.RootElement, "chaveAcesso");
        if (!IsRestricted(result.RootElement) || !NfseXml.ValidKey(key))
            return Uncertain("A chave retornada pela consulta não pôde ser conferida.");
        using var request = new HttpRequestMessage(HttpMethod.Get, "nfse/" + key);
        using var invoice = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
        if (!invoice.IsSuccessStatusCode) return Uncertain("A SEFIN localizou uma chave. O XML da nota ainda aguarda confirmação.");
        using var response = await ReadJsonAsync(invoice, ct);
        return Invoice(response.RootElement, dps, key);
    }

    private static NfseOutcome Invoice(JsonElement root, string dps, string? recoveredKey)
    {
        var key = String(root, "chaveAcesso");
        if (!IsRestricted(root) || !NfseXml.ValidKey(key) || (recoveredKey is null ? String(root, "idDps") != dps : recoveredKey != key))
            return Uncertain("O identificador, a chave ou o ambiente retornado pela SEFIN diverge do envio.");
        var encoded = String(root, "nfseXmlGZipB64");
        if (string.IsNullOrEmpty(encoded)) return Uncertain("A SEFIN retornou a chave sem o XML da nota.");
        using var input = new MemoryStream(Convert.FromBase64String(encoded), writable: false);
        using var inflate = new GZipStream(input, CompressionMode.Decompress);
        using var result = new MemoryStream();
        var buffer = new byte[8192];
        int read;
        while ((read = inflate.Read(buffer)) > 0)
        {
            if (result.Length + read > NfseXml.Limit) return Uncertain("O XML retornado ultrapassou o limite de leitura.");
            result.Write(buffer, 0, read);
        }
        var bytes = result.ToArray();
        return NfseXml.MatchesInvoice(bytes, dps, key!)
            ? new(Nfse.Authorized, "NFS-e autorizada pela SEFIN em Produção Restrita.", key, bytes)
            : Uncertain("O XML retornado não corresponde à DPS, à chave e ao ambiente do envio.");
    }

    private static async Task<JsonDocument> ReadJsonAsync(HttpResponseMessage response, CancellationToken ct)
    {
        if (response.Content.Headers.ContentLength > NfseXml.Limit * 2L) throw new IOException();
        await using var body = await response.Content.ReadAsStreamAsync(ct);
        using var result = new MemoryStream();
        var buffer = new byte[8192];
        int read;
        while ((read = await body.ReadAsync(buffer, ct)) > 0)
        {
            if (result.Length + read > NfseXml.Limit * 2L) throw new IOException();
            result.Write(buffer, 0, read);
        }
        return JsonDocument.Parse(result.ToArray());
    }

    private static bool IsRestricted(JsonElement root) => Property(root, "tipoAmbiente").ValueKind == JsonValueKind.Number
        && Property(root, "tipoAmbiente").TryGetInt32(out var environment) && environment == 2;

    private static string? Rejection(JsonElement root)
    {
        var errors = Property(root, "erros");
        if (!IsRestricted(root) || errors.ValueKind != JsonValueKind.Array || errors.GetArrayLength() == 0) return null;
        var codes = errors.EnumerateArray().Select(item => String(item, "codigo"))
            .Where(code => code is { Length: > 0 and <= 16 } && code.All(char.IsAsciiLetterOrDigit)).Distinct().Take(5).ToArray();
        return codes.Length == 0 ? "A SEFIN rejeitou a DPS em Produção Restrita." : "Rejeição da SEFIN. Códigos: " + string.Join(", ", codes) + ".";
    }

    private static JsonElement Property(JsonElement parent, string key)
    {
        if (parent.ValueKind == JsonValueKind.Object)
            foreach (var property in parent.EnumerateObject())
                if (property.Name.Equals(key, StringComparison.OrdinalIgnoreCase)) return property.Value;
        return default;
    }

    private static string? String(JsonElement parent, string key) => Property(parent, key) is { ValueKind: JsonValueKind.String } value ? value.GetString() : null;
    private static NfseOutcome Uncertain(string message) => new(Nfse.Uncertain, message);
    private static NfseOutcome Missing(bool query) => new(query ? Nfse.Uncertain : Nfse.Blocked,
        "Configure um certificado A1 válido para a filial em Produção Restrita.");

    private static string Compress(byte[] bytes)
    {
        using var output = new MemoryStream();
        using (var gzip = new GZipStream(output, CompressionLevel.Fastest, leaveOpen: true)) gzip.Write(bytes);
        return Convert.ToBase64String(output.ToArray());
    }
}
