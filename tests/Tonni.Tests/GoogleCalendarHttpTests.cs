using System.Net;
using System.Text;
using System.Text.Json;
using Tonni.Application;
using Xunit;

namespace Tonni.Tests;

public sealed class GoogleCalendarHttpTests
{
    private const string Calendar = "tonni-test@group.calendar.google.com";
    private const string Id = "0ab19edaa86f";
    private static readonly string Owned = JsonSerializer.Serialize(new
    {
        status = "confirmed",
        extendedProperties = new { @private = new { tonniEvent = Id } }
    });

    [Fact]
    public async Task GoogleCalendarCreatesPrivateEventsAndRepairsARepeatedInsertion()
    {
        var handler = new SimulatedGoogle(
            (HttpStatusCode.NotFound, "{}"), (HttpStatusCode.Conflict, "{}"), (HttpStatusCode.OK, Owned), (HttpStatusCode.OK, "{}"));
        using var client = new HttpClient(handler);
        var api = new GoogleCalendarHttp(client, new TestToken());
        var day = new DateOnly(2026, 1, 28);
        var eventData = new RentalCalendarEvent("Tonni · Locação RE001", day, day.AddDays(3));
        Assert.Equal(RentalCalendarWrite.Saved, await api.PutAsync(Guid.NewGuid(), Calendar, Id, eventData, CancellationToken.None));
        Assert.Equal(["GET", "POST", "GET", "PATCH"], handler.Calls.Select(call => call.Method));
        Assert.All(handler.Calls, call => Assert.Equal("www.googleapis.com", call.Url.Host));
        Assert.Contains("sendUpdates=none", handler.Calls[1].Url.Query);
        using var insert = JsonDocument.Parse(handler.Calls[1].Body!);
        Assert.Equal(Id, insert.RootElement.GetProperty("id").GetString());
        Assert.Equal("private", insert.RootElement.GetProperty("visibility").GetString());
        Assert.Equal("2026-01-28", insert.RootElement.GetProperty("start").GetProperty("date").GetString());
        Assert.Equal("2026-01-31", insert.RootElement.GetProperty("end").GetProperty("date").GetString());
        Assert.False(insert.RootElement.TryGetProperty("attendees", out _));
        Assert.False(insert.RootElement.TryGetProperty("location", out _));
        using var update = JsonDocument.Parse(handler.Calls[3].Body!);
        Assert.False(update.RootElement.TryGetProperty("id", out _));
    }

    [Fact]
    public async Task GoogleCalendarNeverDeletesAThirdPartyEventAndDistinguishesDeletedIds()
    {
        var handler = new SimulatedGoogle((HttpStatusCode.OK, """{"status":"confirmed"}"""),
            (HttpStatusCode.Gone, "{}"), (HttpStatusCode.NotFound, "{}"), (HttpStatusCode.OK, "{}"),
            (HttpStatusCode.OK, Owned), (HttpStatusCode.NoContent, ""));
        using var client = new HttpClient(handler);
        var api = new GoogleCalendarHttp(client, new TestToken());
        var branch = Guid.NewGuid();
        var ct = CancellationToken.None;
        await Assert.ThrowsAsync<AccessDenied>(() => api.RemoveAsync(branch, Calendar, Id, ct));
        Assert.Single(handler.Calls);
        var timestamp = new DateTimeOffset(2026, 1, 28, 8, 0, 0, TimeSpan.FromHours(-3));
        Assert.Equal(RentalCalendarWrite.Deleted, await api.PutAsync(branch, Calendar, Id,
            new("Tonni · Entrega de locação RE001", null, null, timestamp, timestamp.AddHours(1)), ct));
        await api.RemoveAsync(branch, Calendar, Id, ct);
        Assert.Contains("maxResults=1", handler.Calls[3].Url.Query);
        await api.RemoveAsync(branch, Calendar, Id, ct);
        Assert.Equal("DELETE", handler.Calls.Last().Method);
    }

    private sealed class TestToken : IRentalCalendarToken
    {
        public Task<string> GetAsync(Guid branch, CancellationToken ct) => Task.FromResult("ficticio");
    }

    private sealed class SimulatedGoogle(params (HttpStatusCode Status, string Json)[] replies) : HttpMessageHandler
    {
        public List<(string Method, Uri Url, string? Body)> Calls { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Assert.Equal("ficticio", request.Headers.Authorization?.Parameter);
            var reply = replies[Calls.Count];
            Calls.Add((request.Method.Method, request.RequestUri!, request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken)));
            return new(reply.Status) { Content = new StringContent(reply.Json, Encoding.UTF8, "application/json") };
        }
    }
}
