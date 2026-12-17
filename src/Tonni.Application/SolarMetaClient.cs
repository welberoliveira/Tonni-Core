using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Tonni.Application;

public sealed record SolarMetaAsset(string Id, string Name);
public sealed record SolarMetaCatalog(SolarMetaAsset[] Accounts, SolarMetaAsset[] Pages, bool PartialAccounts, bool PartialPages);
public sealed record SolarMetaAdResult(SolarMetaAsset Account, long? Impressions, long? Clicks, decimal? Spend, string? Currency);

public sealed partial class SolarMetaClient(HttpClient http, string version, string? appSecret = null)
{
    public const string OfficialOrigin = "https://graph.facebook.com/";
    public const string DefaultVersion = "v27.0";
    private const int MaximumPages = 5;
    private const int PageSize = 100;
    private const string InvalidCredential = "A Meta recusou o código de acesso. Confira a validade e as permissões da credencial.";
    private const string Unavailable = "A consulta à Meta está indisponível. Tente novamente.";

    public async Task<SolarMetaCatalog> CatalogAsync(string token, IReadOnlyList<string> extraAccounts, string? extraPage, CancellationToken ct)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(TimeSpan.FromSeconds(15));
        try { return await LoadCatalogAsync(token, extraAccounts, extraPage, deadline.Token); }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { throw new InvalidData(Unavailable); }
    }

    private async Task<SolarMetaCatalog> LoadCatalogAsync(string token, IReadOnlyList<string> extraAccounts, string? extraPage, CancellationToken ct)
    {
        using var identity = await ReadAsync(token, "me", "id", ct);
        if (identity is null || !IsId(ReadText(identity.RootElement, "id")))
            throw new InvalidData("A Meta devolveu uma identidade de acesso inválida.");
        var accountsQuery = ListAsync(token, "me/adaccounts", "id,account_id,name", ads: true, ct);
        var pagesQuery = ListAsync(token, "me/accounts", "id,name", ads: false, ct);
        await Task.WhenAll(accountsQuery, pagesQuery);
        var (accounts, partialAccounts) = await accountsQuery;
        var (pages, partialPages) = await pagesQuery;

        foreach (var id in extraAccounts.Where(id => !accounts.ContainsKey(id)))
        {
            using var account = await ReadAsync(token, "act_" + id, "id,account_id,name", ct, optional: true);
            if (account is not null && Asset(account.RootElement, ads: true) is { } item && item.Id == id) accounts[id] = item;
        }
        if (extraPage is not null && !pages.ContainsKey(extraPage))
        {
            using var page = await ReadAsync(token, extraPage, "id,name,access_token", ct, optional: true);
            if (page is not null && Asset(page.RootElement, ads: false) is { } item && item.Id == extraPage
                && ReadText(page.RootElement, "access_token") is { Length: > 0 }) pages[extraPage] = item;
        }

        return new(accounts.Values.OrderBy(row => row.Name).ThenBy(row => row.Id).ToArray(),
            pages.Values.OrderBy(row => row.Name).ThenBy(row => row.Id).ToArray(), partialAccounts, partialPages);
    }

    public async Task<SolarMetaAdResult> AdResultAsync(string token, SolarMetaAsset account, DateOnly from, DateOnly to, bool finance, CancellationToken ct)
    {
        var range = JsonSerializer.Serialize(new { since = from, until = to });
        var fields = (finance ? "impressions,clicks,spend,account_currency" : "impressions,clicks")
            + "&level=account&time_range=" + Uri.EscapeDataString(range);
        using var response = await ReadAsync(token, "act_" + account.Id + "/insights", fields, ct, optional: true);
        if (response is null) return new(account, null, null, null, null);
        if (!response.RootElement.TryGetProperty("data", out var rows) || rows.ValueKind != JsonValueKind.Array || rows.GetArrayLength() > 1)
            throw new InvalidData("A Meta devolveu um relatório de anúncios inválido.");
        if (rows.GetArrayLength() == 0) return new(account, 0, 0, null, null);
        var row = rows[0];
        var currency = finance ? ReadText(row, "account_currency") : null;
        if (currency is not { Length: 3 } || currency.Any(ch => !char.IsAsciiLetterUpper(ch))) currency = null;
        var cost = decimal.TryParse(ReadNumber(row, "spend"), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var amount) && amount >= 0
            ? (decimal?)amount : null;
        return new(account, ReadCount(row, "impressions"), ReadCount(row, "clicks"), currency is null ? null : cost, currency);
    }

    private static long? ReadCount(JsonElement item, string name) =>
        long.TryParse(ReadNumber(item, name), NumberStyles.None, CultureInfo.InvariantCulture, out var count) ? count : null;

    private static string? ReadNumber(JsonElement item, string name) => item.ValueKind == JsonValueKind.Object
        && item.TryGetProperty(name, out var number) && number.ValueKind is JsonValueKind.Number or JsonValueKind.String
        ? number.ToString() : null;

    private async Task<(Dictionary<string, SolarMetaAsset> Rows, bool Partial)> ListAsync(string token, string resource, string fields,
        bool ads, CancellationToken ct)
    {
        var rows = new Dictionary<string, SolarMetaAsset>(StringComparer.Ordinal);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        string? cursor = null;
        for (var page = 0; page < MaximumPages; page++)
        {
            var query = fields + "&limit=" + PageSize;
            if (cursor is not null) query += "&after=" + Uri.EscapeDataString(cursor);
            using var document = await ReadAsync(token, resource, query, ct, optional: true);
            if (document is null) return (rows, true);
            var root = document.RootElement;
            if (!root.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Array)
                throw new InvalidData("A Meta devolveu uma resposta de ativos inválida.");
            foreach (var node in data.EnumerateArray())
                if (Asset(node, ads) is { } item) rows.TryAdd(item.Id, item);

            if (!root.TryGetProperty("paging", out var paging) || ReadText(paging, "next") is not { Length: > 0 })
                return (rows, false);
            cursor = paging.TryGetProperty("cursors", out var cursors) ? ReadText(cursors, "after") : null;
            if (cursor is not { Length: > 0 and <= 512 } || !seen.Add(cursor)) return (rows, true);
        }
        return (rows, true);
    }

    private async Task<JsonDocument?> ReadAsync(string token, string resource, string fields, CancellationToken ct, bool optional = false)
    {
        if (!Regex.IsMatch(version, @"\Av[0-9]{1,3}\.[0-9]{1,2}\z", RegexOptions.CultureInvariant | RegexOptions.NonBacktracking))
            throw new InvalidData("A versão da API Meta configurada no servidor é inválida.");
        var address = version + "/" + resource + "?fields=" + fields;
        if (!string.IsNullOrWhiteSpace(appSecret))
        {
            var proof = HMACSHA256.HashData(Encoding.UTF8.GetBytes(appSecret), Encoding.UTF8.GetBytes(token));
            address += "&appsecret_proof=" + Convert.ToHexStringLower(proof);
        }
        using var request = new HttpRequestMessage(HttpMethod.Get, address);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        try
        {
            using var response = await http.SendAsync(request, ct);
            if ((int)response.StatusCode >= 500 || response.StatusCode == HttpStatusCode.TooManyRequests)
                throw new InvalidData(Unavailable);
            if ((int)response.StatusCode is >= 300 and < 400)
                throw new InvalidData("A Meta retornou um redirecionamento inesperado.");
            if (response.StatusCode == HttpStatusCode.Unauthorized) throw new InvalidData(InvalidCredential);
            await using var stream = await response.Content.ReadAsStreamAsync(ct);
            var document = await JsonDocument.ParseAsync(stream, cancellationToken: ct);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                document.Dispose();
                throw new InvalidData("A Meta devolveu uma resposta inválida.");
            }
            if (response.IsSuccessStatusCode && !root.TryGetProperty("error", out _)) return document;
            var code = root.TryGetProperty("error", out var error) && error.ValueKind == JsonValueKind.Object
                && error.TryGetProperty("code", out var field) && field.ValueKind == JsonValueKind.Number && field.TryGetInt32(out var number) ? number : 0;
            document.Dispose();
            if (code == 190) throw new InvalidData(InvalidCredential);
            if (optional && (code is 10 or 100 or 200 or 803 || response.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.NotFound)) return null;
            throw new InvalidData("A Meta não autorizou a consulta. Confira as permissões e os ativos atribuídos à credencial.");
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { throw new InvalidData(Unavailable); }
        catch (HttpRequestException) { throw new InvalidData(Unavailable); }
        catch (JsonException) { throw new InvalidData("A Meta devolveu uma resposta inválida."); }
    }

    private static SolarMetaAsset? Asset(JsonElement element, bool ads)
    {
        var id = ReadText(element, ads ? "account_id" : "id") ?? ReadText(element, "id");
        if (ads && id?.StartsWith("act_", StringComparison.Ordinal) == true) id = id[4..];
        if (!IsId(id)) return null;
        var name = ReadText(element, "name")?.Trim();
        return new(id!, string.IsNullOrEmpty(name) ? id! : name[..Math.Min(name.Length, 150)]);
    }

    internal static bool IsId(string? value) => value is { Length: > 0 and <= 25 } && value.All(char.IsAsciiDigit);
    private static string? ReadText(JsonElement element, string key) => element.ValueKind == JsonValueKind.Object
        && element.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
}
