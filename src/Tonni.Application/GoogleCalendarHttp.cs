using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Tonni.Application;

public interface IRentalCalendarToken
{
    Task<string> GetAsync(Guid branch, CancellationToken ct);
}

public sealed class GoogleCalendarHttp(HttpClient client, IRentalCalendarToken tokens) : IRentalCalendarRemote
{
    private const string BaseUrl = "https://www.googleapis.com/calendar/v3/calendars/";
    private const string Marker = "tonniEvent";
    private const string Silent = "?sendUpdates=none";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull };
    private enum Remote { Missing, Owned, Deleted }
    private sealed record When(DateOnly? Date, DateTimeOffset? DateTime, string? TimeZone);

    public async Task ProbeAsync(Guid branch, string calendar, CancellationToken ct)
    {
        var token = await tokens.GetAsync(branch, ct);
        await CheckCalendarAsync(token, Events(calendar), ct);
    }

    public async Task<RentalCalendarWrite> PutAsync(Guid branch, string calendar, string id, RentalCalendarEvent data, CancellationToken ct)
    {
        var token = await tokens.GetAsync(branch, ct);
        var path = Events(calendar);
        var endpoint = path + "/" + Uri.EscapeDataString(id);
        var existing = await ReadAsync(token, endpoint, id, ct);
        if (existing == Remote.Deleted) return RentalCalendarWrite.Deleted;
        var start = Date(data.StartDay, data.StartTime);
        var end = Date(data.EndDay, data.EndTime);
        var tags = new { @private = new Dictionary<string, string> { [Marker] = id } };
        if (existing == Remote.Missing)
        {
            using var inserted = await SendAsync(token, HttpMethod.Post, path + Silent,
                new { id, summary = data.Title, start, end, visibility = "private", extendedProperties = tags }, ct);
            if (inserted.IsSuccessStatusCode) return RentalCalendarWrite.Saved;
            if (inserted.StatusCode != HttpStatusCode.Conflict) Check(inserted);
            existing = await ReadAsync(token, endpoint, id, ct);
            if (existing == Remote.Deleted) return RentalCalendarWrite.Deleted;
            if (existing != Remote.Owned) throw new ExternalUnavailable("O Google ainda não confirmou a criação do evento.");
        }
        using var updated = await SendAsync(token, HttpMethod.Patch, endpoint + Silent,
            new { summary = data.Title, start, end, visibility = "private" }, ct);
        if (updated.StatusCode is HttpStatusCode.Gone or HttpStatusCode.NotFound) return RentalCalendarWrite.Deleted;
        Check(updated);
        return RentalCalendarWrite.Saved;
    }

    public async Task RemoveAsync(Guid branch, string calendar, string id, CancellationToken ct)
    {
        var token = await tokens.GetAsync(branch, ct);
        var path = Events(calendar);
        var endpoint = path + "/" + Uri.EscapeDataString(id);
        var existing = await ReadAsync(token, endpoint, id, ct);
        if (existing == Remote.Deleted) return;
        if (existing == Remote.Missing)
        {
            await CheckCalendarAsync(token, path, ct);
            return;
        }
        using var removed = await SendAsync(token, HttpMethod.Delete, endpoint + Silent, null, ct);
        if (removed.StatusCode == HttpStatusCode.Gone) return;
        if (removed.StatusCode == HttpStatusCode.NotFound) await CheckCalendarAsync(token, path, ct);
        else Check(removed);
    }

    private async Task<Remote> ReadAsync(string token, string endpoint, string id, CancellationToken ct)
    {
        using var response = await SendAsync(token, HttpMethod.Get, endpoint + "?fields=status,extendedProperties/private", null, ct);
        if (response.StatusCode == HttpStatusCode.NotFound) return Remote.Missing;
        if (response.StatusCode == HttpStatusCode.Gone) return Remote.Deleted;
        Check(response);
        using var body = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
        var item = body.RootElement;
        if (item.TryGetProperty("status", out var status) && status.GetString() == "cancelled") return Remote.Deleted;
        if (!item.TryGetProperty("extendedProperties", out var data) || !data.TryGetProperty("private", out var local)
            || !local.TryGetProperty(Marker, out var key) || key.GetString() != id) throw new AccessDenied();
        return Remote.Owned;
    }

    private async Task CheckCalendarAsync(string token, string events, CancellationToken ct)
    {
        using var response = await SendAsync(token, HttpMethod.Get, events + "?maxResults=1&fields=kind", null, ct);
        Check(response);
    }

    private async Task<HttpResponseMessage> SendAsync(string token, HttpMethod action, string url, object? body, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(action, url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        if (body is not null) request.Content = JsonContent.Create(body, options: Json);
        return await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
    }

    private static string Events(string calendar) => BaseUrl + Uri.EscapeDataString(calendar) + "/events";
    private static When Date(DateOnly? day, DateTimeOffset? time) => new(day, time, time.HasValue ? "America/Sao_Paulo" : null);

    private static void Check(HttpResponseMessage response)
    {
        if (!response.IsSuccessStatusCode) throw new ExternalUnavailable($"Google Calendar respondeu com HTTP {(int)response.StatusCode}.");
    }
}
