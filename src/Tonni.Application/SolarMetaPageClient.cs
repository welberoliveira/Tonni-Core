using System.Globalization;
using System.Net.Mail;
using System.Text.Json;

namespace Tonni.Application;

public sealed record SolarMetaPublication(string Text, DateTimeOffset Published, string? Link);
public sealed record SolarMetaPageSlice<T>(T[] Rows, string? Next);
internal sealed record SolarMetaRemoteLead(string Id, string Form, string Name, string? Email, string? Phone, DateTimeOffset Submitted);

public sealed partial class SolarMetaClient
{
    internal async Task<string> PageCredentialAsync(string token, string page, CancellationToken ct)
    {
        using var document = await ReadAsync(token, page, "id,access_token", ct, optional: true);
        var credential = document is null ? null : ReadText(document.RootElement, "access_token");
        if (document is null || ReadText(document.RootElement, "id") != page || credential is not { Length: >= 8 and <= 2048 }
            || credential.Any(ch => ch is <= ' ' or > '~'))
            throw new InvalidData("A Meta não confirmou a credencial da página vinculada. Verifique a conexão e as permissões da página.");
        return credential;
    }

    internal async Task<SolarMetaPageSlice<SolarMetaPublication>> PublicationsAsync(string pageToken, string page, string? cursor, CancellationToken ct)
    {
        var (data, next) = await ReadSliceAsync(pageToken, page + "/published_posts", "message,created_time,permalink_url", cursor, 20, ct);
        var rows = new List<SolarMetaPublication>();
        foreach (var item in data)
        {
            if (!TryTimestamp(item, out var date)) continue;
            var text = ReadText(item, "message")?.Trim() ?? "";
            if (text.Length > 1500) text = text[..1500] + "…";
            var link = PublicationLink(ReadText(item, "permalink_url"));
            rows.Add(new(text, date, link));
        }
        return new(rows.ToArray(), next);
    }

    internal async Task<SolarMetaPageSlice<SolarMetaAsset>> LeadFormsAsync(string pageToken, string page, string? cursor, CancellationToken ct)
    {
        var (data, next) = await ReadSliceAsync(pageToken, page + "/leadgen_forms", "id,name", cursor, 100, ct);
        return new(data.Select(row => Asset(row, ads: false)).OfType<SolarMetaAsset>().DistinctBy(row => row.Id).ToArray(), next);
    }

    internal async Task<SolarMetaPageSlice<SolarMetaRemoteLead>> FormLeadsAsync(string pageToken, string form, string? cursor, CancellationToken ct)
    {
        var (data, next) = await ReadSliceAsync(pageToken, form + "/leads", "id,form_id,created_time,field_data", cursor, 20, ct);
        var rows = new List<SolarMetaRemoteLead>();
        foreach (var item in data)
        {
            var id = ReadText(item, "id");
            if (!IsId(id) || ReadText(item, "form_id") is { } reported && reported != form || !TryTimestamp(item, out var submitted)) continue;
            if (!item.TryGetProperty("field_data", out var fields) || fields.ValueKind != JsonValueKind.Array) continue;
            var name = ContactField(fields, "full_name", 150);
            name ??= string.Join(" ", new[] { ContactField(fields, "first_name", 70), ContactField(fields, "last_name", 70) }.OfType<string>());
            var email = ContactField(fields, "email", 254);
            if (email is not null && (!MailAddress.TryCreate(email, out var parsed) || parsed.Address != email)) email = null;
            var phone = ContactField(fields, "phone_number", 40);
            if (name.Length == 0 && email is null && phone is null) continue;
            rows.Add(new(id!, form, name.Length == 0 ? "Contato do Facebook" : name, email, phone, submitted));
        }
        return new(rows.DistinctBy(row => row.Id).ToArray(), next);
    }

    private async Task<(JsonElement[] Data, string? Next)> ReadSliceAsync(string token, string resource, string fields, string? cursor,
        int limit, CancellationToken ct)
    {
        var query = fields + "&limit=" + limit.ToString(CultureInfo.InvariantCulture);
        if (cursor is not null) query += "&after=" + Uri.EscapeDataString(cursor);
        using var document = await ReadAsync(token, resource, query, ct);
        if (document is null || !document.RootElement.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Array)
            throw new InvalidData("A Meta devolveu uma página de resultados inválida.");
        var root = document.RootElement;
        string? next = null;
        if (root.TryGetProperty("paging", out var paging) && ReadText(paging, "next") is { Length: > 0 }
            && paging.TryGetProperty("cursors", out var cursors) && ReadText(cursors, "after") is { Length: > 0 and <= 512 } after
            && !string.Equals(cursor, after, StringComparison.Ordinal)) next = after;
        return (data.EnumerateArray().Take(limit).Select(item => item.Clone()).ToArray(), next);
    }

    private static bool TryTimestamp(JsonElement item, out DateTimeOffset timestamp)
    {
        if (long.TryParse(ReadNumber(item, "created_time"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var seconds)
            && seconds >= DateTimeOffset.MinValue.ToUnixTimeSeconds() && seconds <= DateTimeOffset.MaxValue.ToUnixTimeSeconds())
        {
            timestamp = DateTimeOffset.FromUnixTimeSeconds(seconds);
            return true;
        }
        return DateTimeOffset.TryParse(ReadText(item, "created_time"), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out timestamp);
    }

    private static string? PublicationLink(string? value)
    {
        if (value is not { Length: > 0 and <= 1800 } || !Uri.TryCreate(value, UriKind.Absolute, out var uri) || uri.Scheme != "https"
            || !uri.IsDefaultPort || uri.UserInfo.Length != 0) return null;
        var host = uri.IdnHost;
        return host.Equals("facebook.com", StringComparison.OrdinalIgnoreCase) || host.EndsWith(".facebook.com", StringComparison.OrdinalIgnoreCase)
            ? uri.AbsoluteUri : null;
    }

    private static string? ContactField(JsonElement fields, string key, int max)
    {
        foreach (var field in fields.EnumerateArray())
        {
            if (ReadText(field, "name") != key || !field.TryGetProperty("values", out var values) || values.ValueKind != JsonValueKind.Array
                || values.GetArrayLength() == 0 || values[0].ValueKind != JsonValueKind.String) continue;
            var text = values[0].GetString()?.Trim();
            if (text is { Length: > 0 } && text.Length <= max && !text.Any(char.IsControl)) return text;
        }
        return null;
    }
}
