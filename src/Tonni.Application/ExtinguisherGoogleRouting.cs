using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;

namespace Tonni.Application;

internal sealed record ExtinguisherRoutePoint(double Latitude, double Longitude)
{
    public bool Valid => double.IsFinite(Latitude) && double.IsFinite(Longitude)
        && Latitude is >= -90 and <= 90 && Longitude is >= -180 and <= 180;
}

internal sealed record ExtinguisherRouteEstimate(int[] Sequence, decimal Kilometres, int Minutes);

public sealed class ExtinguisherGoogleRouting(HttpClient client, string? key)
{
    public bool Configured => !string.IsNullOrWhiteSpace(key) && key.All(ch => char.IsAsciiLetterOrDigit(ch) || ch is '-' or '_');

    internal async Task<ExtinguisherRoutePoint> GeocodeAsync(string address, string label, CancellationToken ct)
    {
        using var request = Request(HttpMethod.Get, "https://geocode.googleapis.com/v4/geocode/address/"
            + Uri.EscapeDataString(address) + "?regionCode=BR&languageCode=pt-BR", "results.location,results.granularity");
        var body = await ReadAsync<Locations>(request, ct);
        if (body.Results is not [{ Granularity: "ROOFTOP" or "RANGE_INTERPOLATED", Location: { Valid: true } point }])
            throw new InvalidData($"Confira o endereço {label}. O Google Maps precisa localizar um ponto com número na via.");
        return point;
    }

    internal async Task<ExtinguisherRouteEstimate> RouteAsync(ExtinguisherRoutePoint origin, ExtinguisherRoutePoint[] stops,
        bool optimize, CancellationToken ct)
    {
        optimize = optimize && stops.Length > 1;
        var fields = optimize ? "routes.distanceMeters,routes.duration,routes.optimizedIntermediateWaypointIndex"
            : "routes.distanceMeters,routes.duration";
        using var request = Request(HttpMethod.Post, "https://routes.googleapis.com/directions/v2:computeRoutes", fields);
        static object Waypoint(ExtinguisherRoutePoint point) => new { location = new { latLng = new { point.Latitude, point.Longitude } } };
        request.Content = JsonContent.Create(new
        {
            origin = Waypoint(origin), destination = Waypoint(origin), intermediates = stops.Select(Waypoint).ToArray(),
            travelMode = "DRIVE", optimizeWaypointOrder = optimize
        });
        var body = await ReadAsync<Directions>(request, ct);
        if (body.Routes is not [var route] || route.DistanceMeters is < 0 or > 100_000_000
            || !Duration(route.Duration, out var minutes))
            throw new ExternalUnavailable("O Google Maps não devolveu distância e duração válidas para o roteiro.");
        var sequence = optimize ? route.OptimizedIntermediateWaypointIndex : Enumerable.Range(0, stops.Length).ToArray();
        if (sequence is null || sequence.Length != stops.Length || sequence.Distinct().Count() != stops.Length
            || sequence.Any(index => index < 0 || index >= stops.Length))
            throw new ExternalUnavailable("O Google Maps devolveu uma sequência incompleta de paradas.");
        return new(sequence, Math.Round(route.DistanceMeters / 1000m, 3), minutes);
    }

    private HttpRequestMessage Request(HttpMethod method, string uri, string fields)
    {
        if (!Configured) throw new ExternalUnavailable("Configure a chave do Google Maps no servidor para usar este provedor.");
        var request = new HttpRequestMessage(method, uri);
        request.Headers.Add("X-Goog-Api-Key", key);
        request.Headers.Add("X-Goog-FieldMask", fields);
        return request;
    }

    private async Task<T> ReadAsync<T>(HttpRequestMessage request, CancellationToken ct) where T : class
    {
        try
        {
            using var response = await client.SendAsync(request, ct);
            if (!response.IsSuccessStatusCode) throw new ExternalUnavailable("O Google Maps recusou a solicitação ou está indisponível.");
            return await response.Content.ReadFromJsonAsync<T>(ct) ?? throw new ExternalUnavailable("O Google Maps retornou uma resposta vazia.");
        }
        catch (Exception error) when (error is HttpRequestException or JsonException or NotSupportedException
            || error is OperationCanceledException && !ct.IsCancellationRequested)
        {
            throw new ExternalUnavailable("O Google Maps não respondeu com dados válidos dentro do prazo.");
        }
    }

    private static bool Duration(string? value, out int minutes)
    {
        minutes = 0;
        if (value is null || !value.EndsWith('s') ||
            !decimal.TryParse(value.AsSpan(0, value.Length - 1), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var seconds)
            || seconds is < 0 or > 7_200_000m) return false;
        minutes = (int)Math.Ceiling(seconds / 60);
        return true;
    }

    private sealed record GeocodeResult(ExtinguisherRoutePoint? Location, string? Granularity);
    private sealed record Locations(GeocodeResult[]? Results);
    private sealed record Direction(int DistanceMeters, string? Duration, int[]? OptimizedIntermediateWaypointIndex);
    private sealed record Directions(Direction[]? Routes);
}
