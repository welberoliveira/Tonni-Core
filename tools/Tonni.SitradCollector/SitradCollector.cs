using System.Globalization;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Net.Security;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Tonni.Modules;

namespace Tonni.SitradCollector;

public sealed record CollectorResult(int Registered, int Unavailable);

public sealed class SitradCollector(HttpClient tonni, Uri productBase, Guid connection, string key, Uri source,
    Func<string?, HttpClient> sourceClient)
{
    private const int JsonLimit = 1024 * 1024;
    private readonly Dictionary<Guid, DateTimeOffset> lastPoll = [];

    public static Uri HttpsBase(string? value, string expectedPath)
    {
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) || !uri.IsWellFormedOriginalString() || uri.Scheme != Uri.UriSchemeHttps
            || uri.Port < 1 || uri.Query.Length != 0 || uri.Fragment.Length != 0 || uri.UserInfo.Length != 0
            || !string.Equals(uri.AbsolutePath.TrimEnd('/'), expectedPath, StringComparison.Ordinal))
            throw new InvalidOperationException("Informe a URL HTTPS completa, sem credenciais ou parâmetros.");
        return new UriBuilder(uri) { Path = expectedPath + "/" }.Uri;
    }

    public static HttpClient CreateHttpClient(string? certificateSha256 = null)
    {
        var handler = new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false };
        if (certificateSha256 is not null)
        {
            if (certificateSha256.Length != 64 || !certificateSha256.All(Uri.IsHexDigit))
                throw new InvalidOperationException("Impressão do certificado Sitrad inválida.");
            var expected = Convert.FromHexString(certificateSha256);
            handler.ServerCertificateCustomValidationCallback = (_, certificate, _, errors) =>
                certificate is not null && (errors & ~SslPolicyErrors.RemoteCertificateChainErrors) == SslPolicyErrors.None
                && DateTime.UtcNow >= certificate.NotBefore.ToUniversalTime() && DateTime.UtcNow <= certificate.NotAfter.ToUniversalTime()
                && CryptographicOperations.FixedTimeEquals(expected, certificate.GetCertHash(HashAlgorithmName.SHA256));
        }
        return new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(15) };
    }

    public async Task<CollectorResult> CollectAsync(DateTimeOffset now, CancellationToken ct)
    {
        using var configurationRequest = TonniRequest(HttpMethod.Get, "configuracao");
        using var configurationResponse = await tonni.SendAsync(configurationRequest, HttpCompletionOption.ResponseHeadersRead, ct);
        var configuration = await ReadAsync<SitradCollectorConfiguration>(configurationResponse, ct);
        if (HttpsBase(configuration.Server, "/api/v1") != source)
            throw new InvalidOperationException("A origem Sitrad difere da origem autorizada na instalação.");

        var registered = 0;
        var unavailable = 0;
        var reachedVendor = false;
        var current = configuration.Points.Select(point => point.Sensor).ToHashSet();
        foreach (var previous in lastPoll.Keys.Where(sensor => !current.Contains(sensor)).ToArray()) lastPoll.Remove(previous);
        using var api = sourceClient(configuration.CertificateSha256);
        var basic = Convert.ToBase64String(Encoding.UTF8.GetBytes(configuration.Username + ":" + configuration.Password));
        var due = configuration.Points.Where(point => !lastPoll.TryGetValue(point.Sensor, out var last)
            || now - last >= TimeSpan.FromMinutes(point.SampleMinutes));
        foreach (var instrument in due.GroupBy(point => point.Instrument))
        {
            foreach (var points in instrument.Chunk(25))
            {
                var codes = string.Join(",", points.Select(point => Uri.EscapeDataString(point.Channel)));
                using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(source, $"instruments/{instrument.Key}/values?codes={codes}"));
                request.Headers.Authorization = new AuthenticationHeaderValue("Basic", basic);
                request.Headers.Accept.ParseAdd("application/json");
                InstrumentValues result;
                using var budget = CancellationTokenSource.CreateLinkedTokenSource(ct);
                budget.CancelAfter(TimeSpan.FromSeconds(18));
                try
                {
                    using var response = await api.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, budget.Token);
                    result = await ReadAsync<InstrumentValues>(response, budget.Token);
                    reachedVendor = true;
                }
                catch (Exception error) when (!ct.IsCancellationRequested && error is HttpRequestException or JsonException or OperationCanceledException or IOException)
                {
                    unavailable += points.Length;
                    continue;
                }
                foreach (var point in points)
                {
                    var measurement = LastMeasurement(result, point, now);
                    if (measurement is null)
                    {
                        unavailable++;
                        continue;
                    }
                    var measured = measurement.Value.Timestamp;
                    var stamp = measured.AddTicks(-measured.Ticks % TimeSpan.TicksPerSecond);
                    var raw = Encoding.UTF8.GetBytes(FormattableString.Invariant($"{point.Sensor:D}/{stamp:O}"));
                    var operation = new Guid(SHA256.HashData(raw).AsSpan(0, 16));
                    using var reading = TonniRequest(HttpMethod.Post, $"sensores/{point.Sensor:D}/leituras");
                    reading.Content = JsonContent.Create(new { Operation = operation, Temperature = measurement.Value.Value, Measured = stamp });
                    try
                    {
                        using var response = await tonni.SendAsync(reading, HttpCompletionOption.ResponseHeadersRead, ct);
                        if (response.IsSuccessStatusCode)
                        {
                            lastPoll[point.Sensor] = now;
                            registered++;
                        }
                        else unavailable++;
                    }
                    catch (Exception error) when (!ct.IsCancellationRequested && error is HttpRequestException or OperationCanceledException)
                    { unavailable++; }
                }
            }
        }
        if (reachedVendor)
        {
            using var contact = TonniRequest(HttpMethod.Post, "contato");
            try
            {
                using var response = await tonni.SendAsync(contact, HttpCompletionOption.ResponseHeadersRead, ct);
                response.EnsureSuccessStatusCode();
            }
            catch (Exception error) when (!ct.IsCancellationRequested && error is HttpRequestException or OperationCanceledException)
            { /* A próxima coleta confirma o contato novamente. */ }
        }
        return new(registered, unavailable);
    }

    private HttpRequestMessage TonniRequest(HttpMethod method, string suffix)
    {
        var request = new HttpRequestMessage(method, new Uri(productBase, $"api/v1/sitrad/coletor/{connection:D}/{suffix}"));
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
        request.Headers.Accept.ParseAdd("application/json");
        return request;
    }

    private static async Task<T> ReadAsync<T>(HttpResponseMessage response, CancellationToken ct)
    {
        if (!response.IsSuccessStatusCode || response.Content.Headers.ContentLength > JsonLimit)
            throw new HttpRequestException("Falha na consulta HTTPS do coletor.", null, response.StatusCode);
        await response.Content.LoadIntoBufferAsync(JsonLimit, ct);
        return await response.Content.ReadFromJsonAsync<T>(cancellationToken: ct) ?? throw new JsonException("Resposta vazia.");
    }

    private static (DateTimeOffset Timestamp, decimal Value)? LastMeasurement(InstrumentValues result, SitradCollectorPoint point, DateTimeOffset now)
    {
        var channel = result.Results?.Where(item => string.Equals(item.Code, point.Channel, StringComparison.Ordinal)).Take(2).ToArray();
        if (channel is not { Length: 1 } || channel[0].Values is not { } values) return null;

        (DateTimeOffset Timestamp, decimal Value)? newest = null;
        foreach (var sample in values)
        {
            if (sample.IsFailPayload == true || sample.Date is not { } date || !HasExplicitZone(date)
                || !DateTimeOffset.TryParseExact(date, ["yyyy-MM-dd'T'HH:mm:ssK", "yyyy-MM-dd'T'HH:mm:ss.FFFFFFFK"],
                    CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var timestamp)
                || timestamp > now.AddMinutes(2) || timestamp < now.AddDays(-7)
                || newest is { } current && timestamp <= current.Timestamp) continue;

            var celsius = sample.MeasurementUnityId == 1 || sample.MeasurementUnityId is null && sample.MeasurementUnity == "°C";
            var fahrenheit = sample.MeasurementUnityId == 2 || sample.MeasurementUnityId is null && sample.MeasurementUnity == "°F";
            if (!celsius && !fahrenheit || !TryTemperature(sample.Value, out var value) || value is < -500 or > 2000) continue;
            if (celsius && point.Unit == "°F") value = value * 9 / 5 + 32;
            if (fahrenheit && point.Unit == "°C") value = (value - 32) * 5 / 9;
            newest = (timestamp.ToUniversalTime(), decimal.Round(value, 3));
        }
        return newest;
    }

    private static bool HasExplicitZone(string date) => date.EndsWith('Z') || date.Length >= 6 && date[^6] is '+' or '-';

    private static bool TryTemperature(JsonElement value, out decimal number)
    {
        if (value.ValueKind == JsonValueKind.Number) return value.TryGetDecimal(out number);
        return decimal.TryParse(value.ValueKind == JsonValueKind.String ? value.GetString() : null,
            NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out number);
    }

    private sealed record InstrumentValues(PropertyValues[]? Results);
    private sealed record PropertyValues(string? Code, Sample[]? Values);
    private sealed record Sample(string? Date, JsonElement Value, bool? IsFailPayload,
        [property: JsonNumberHandling(JsonNumberHandling.AllowReadingFromString)] int? MeasurementUnityId, string? MeasurementUnity);
}
