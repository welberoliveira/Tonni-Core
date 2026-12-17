using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json.Serialization;
using Tonni.Application;

namespace Tonni.Worker;

public sealed class EfiSolarPixStatement(HttpClient http, string clientId, string clientSecret, TimeProvider clock) : ISolarPixStatement, IDisposable
{
    private const int MaxPages = 20;
    private string? token;
    private DateTimeOffset tokenUntil;
    private X509Certificate2? certificate;

    internal static EfiSolarPixStatement Connect(bool sandbox, string clientId, string clientSecret, string file, string? password,
        TimeProvider clock)
    {
        var certificate = X509CertificateLoader.LoadPkcs12FromFile(file, password, X509KeyStorageFlags.EphemeralKeySet);
        if (!certificate.HasPrivateKey || certificate.NotAfter.ToUniversalTime() <= clock.GetUtcNow().UtcDateTime)
        {
            certificate.Dispose();
            throw new InvalidOperationException("Confira a chave privada e a validade do certificado Pix Efí.");
        }
        var handler = new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false, ClientCertificateOptions = ClientCertificateOption.Manual };
        handler.ClientCertificates.Add(certificate);
        var http = new HttpClient(handler)
        {
            BaseAddress = new Uri(sandbox ? "https://pix-h.api.efipay.com.br" : "https://pix.api.efipay.com.br"),
            Timeout = TimeSpan.FromSeconds(15), MaxResponseContentBufferSize = 524_288
        };
        return new(http, clientId, clientSecret, clock) { certificate = certificate };
    }

    public async Task<IReadOnlyList<SolarPixReceipt>> FindAsync(string transactionId, DateTimeOffset from, DateTimeOffset through, CancellationToken ct)
    {
        if (transactionId.Length is < 1 or > 25 || !transactionId.All(char.IsAsciiLetterOrDigit) || from >= through)
            throw new InvalidData("Confira o identificador Pix e o período de consulta.");

        var result = new List<SolarPixReceipt>(2);
        int? expectedPages = null;
        for (var page = 0; page < MaxPages; page++)
        {
            var path = $"/v2/pix?inicio={Timestamp(from)}&fim={Timestamp(through)}&txid={transactionId}&paginacao.paginaAtual={page}&paginacao.itensPorPagina=100";
            using var request = new HttpRequestMessage(HttpMethod.Get, path);
            request.Headers.Authorization = new("Bearer", await AccessTokenAsync(ct));
            using var response = await http.SendAsync(request, ct);
            if (response.StatusCode == HttpStatusCode.Unauthorized) token = null;
            response.EnsureSuccessStatusCode();
            var data = await response.Content.ReadFromJsonAsync<Statement>(ct);
            var pagination = data?.Parameters?.Pagination;
            if (data?.Pix is null || pagination is null || pagination.Current != page || pagination.Pages < 0
                || pagination.Pages == 0 && (data.Pix.Length != 0 || page != 0)
                || pagination.Pages > 0 && page >= pagination.Pages
                || expectedPages.HasValue && expectedPages != pagination.Pages)
                throw new ExternalUnavailable("A listagem do Pix foi recebida sem paginação válida.");
            expectedPages ??= pagination.Pages;

            foreach (var item in data.Pix.Where(item => item.TransactionId == transactionId))
            {
                if (!decimal.TryParse(item.Amount, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var amount)
                    || amount <= 0 || amount != decimal.Round(amount, 2) || item.ReceivedAt is not { } received)
                    throw new ExternalUnavailable("Confira o formato de valor e horário retornado pelo serviço Pix.");

                result.Add(new(item.TransactionId, item.EndToEndId, item.Key, amount, received, item.Refunds is { Length: > 0 }));
                if (result.Count == 2) return result;
            }
            if (page + 1 >= pagination.Pages) return result;
        }
        throw new ExternalUnavailable("A listagem de recebimentos excedeu o limite de páginas.");
    }

    private async Task<string> AccessTokenAsync(CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        if (token is { } active && now < tokenUntil) return active;

        using var request = new HttpRequestMessage(HttpMethod.Post, "/oauth/token");
        request.Content = JsonContent.Create(new { grant_type = "client_credentials" });
        request.Headers.Authorization = new AuthenticationHeaderValue("Basic",
            Convert.ToBase64String(Encoding.UTF8.GetBytes(clientId + ":" + clientSecret)));
        using var response = await http.SendAsync(request, ct);
        response.EnsureSuccessStatusCode();
        var value = await response.Content.ReadFromJsonAsync<BearerToken>(ct);
        if (value?.Token is not { Length: > 0 and <= 8192 } next || value.Expires <= 0
            || !string.Equals(value.Type, "Bearer", StringComparison.OrdinalIgnoreCase))
            throw new ExternalUnavailable("A autorização da consulta Pix não foi reconhecida.");

        token = next;
        tokenUntil = now.AddSeconds(Math.Min(3600, Math.Max(1, value.Expires - 30)));
        return next;
    }

    private static string Timestamp(DateTimeOffset time) => Uri.EscapeDataString(time.UtcDateTime.ToString("O", CultureInfo.InvariantCulture));

    public void Dispose()
    {
        http.Dispose();
        certificate?.Dispose();
    }

    private sealed record BearerToken([property: JsonPropertyName("access_token")] string? Token,
        [property: JsonPropertyName("token_type")] string? Type, [property: JsonPropertyName("expires_in")] int Expires);
    private sealed record Statement([property: JsonPropertyName("parametros")] Parameters? Parameters, Movement[]? Pix);
    private sealed record Parameters([property: JsonPropertyName("paginacao")] Pagination? Pagination);
    private sealed record Pagination([property: JsonPropertyName("paginaAtual")] int? Current,
        [property: JsonPropertyName("quantidadeDePaginas")] int? TotalPages)
    {
        internal int Pages => TotalPages ?? -1;
    }
    private sealed record Movement([property: JsonPropertyName("txid")] string? TransactionId, string? EndToEndId,
        [property: JsonPropertyName("chave")] string? Key, [property: JsonPropertyName("valor")] string? Amount,
        [property: JsonPropertyName("horario")] DateTimeOffset? ReceivedAt,
        [property: JsonPropertyName("devolucoes")] System.Text.Json.JsonElement[]? Refunds);
}
