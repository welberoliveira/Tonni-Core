using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record SolarInput(double Latitude, double Longitude, double Power, double Loss, decimal? Tilt = null, decimal? Aspect = null);
public sealed record SolarEstimate(decimal AnnualKwh, string Source, string Premises, decimal? PlaneIrradiation = null,
    string? RadiationDatabase = null, int? HistoricalFrom = null, int? HistoricalUntil = null);
public sealed record DeliveryPoint(int Id, string Address);
public sealed record RouteInput(double Latitude, double Longitude, DeliveryPoint[] Stops);
public sealed record RouteEstimate(int[] Sequence, decimal Kilometres, int Minutes, string Source);

public sealed class ExternalEstimates(HttpClient client, Access access, Product product, string? routeKey)
{
    public Task<SolarEstimate> SolarAsync(SolarInput input, CancellationToken ct)
    {
        Authorize("energia-solar");
        return EstimateSolarAsync(client, input, ct);
    }

    public static async Task<SolarEstimate> EstimateSolarAsync(HttpClient client, SolarInput input, CancellationToken ct)
    {
        Coordinates(input.Latitude, input.Longitude);
        if (!double.IsFinite(input.Power) || input.Power is <=0 or >10000 || !double.IsFinite(input.Loss) || input.Loss is <0 or >60)
            throw new InvalidData("Informe potência positiva de até 10.000 kWp e perdas de 0 a 60%.");
        if (input.Tilt is <0 or >90 || input.Aspect is <-180 or >180)
            throw new InvalidData("Confira a inclinação e a orientação dos módulos.");
        var parameters = FormattableString.Invariant($"lat={input.Latitude:F5}&lon={input.Longitude:F5}&peakpower={input.Power:F3}&loss={input.Loss:F2}&outputformat=json");
        if (input.Tilt.HasValue) parameters += FormattableString.Invariant($"&angle={input.Tilt:F2}");
        if (input.Aspect.HasValue) parameters += FormattableString.Invariant($"&aspect={input.Aspect:F2}");
        using var response = await client.GetAsync("https://re.jrc.ec.europa.eu/api/v5_3/PVcalc?" + parameters, ct);
        using var output = await ParseAsync(response, "PVGIS", ct);
        if (!output.RootElement.TryGetProperty("outputs", out var data) || !data.TryGetProperty("totals", out var totals)
            || !totals.TryGetProperty("fixed", out var plane) || !plane.TryGetProperty("E_y", out var energy)
            || !energy.TryGetDecimal(out var result) || result <= 0) throw new ExternalUnavailable("O PVGIS retornou um cálculo sem geração anual.");
        decimal? planeIrradiation = plane.TryGetProperty("H(i)_y", out var irradiation) && irradiation.TryGetDecimal(out var radiationValue)
            ? Math.Round(radiationValue, 2) : null;
        string? database = null;
        int? historicalFrom = null, historicalUntil = null;
        if (output.RootElement.TryGetProperty("inputs", out var inputs) && inputs.TryGetProperty("meteo_data", out var weather))
        {
            database = weather.TryGetProperty("radiation_db", out var source) && source.ValueKind == JsonValueKind.String ? source.GetString() : null;
            historicalFrom = weather.TryGetProperty("year_min", out var min) && min.TryGetInt32(out var start) ? start : null;
            historicalUntil = weather.TryGetProperty("year_max", out var max) && max.TryGetInt32(out var finish) ? finish : null;
        }
        return new SolarEstimate(Math.Round(result, 2), "PVGIS 5.3 · Comissão Europeia",
            FormattableString.Invariant($"{input.Power:F3} kWp · perdas de {input.Loss:F2}% · {input.Latitude:F5}, {input.Longitude:F5}"),
            planeIrradiation, database, historicalFrom, historicalUntil);
    }

    public Task<RouteEstimate> RouteAsync(RouteInput input, CancellationToken ct)
    {
        Authorize("agua-e-gas");
        return EstimateRouteAsync(client, routeKey, input, ct);
    }

    public static async Task<RouteEstimate> EstimateRouteAsync(HttpClient client, string? routeKey, RouteInput input, CancellationToken ct)
    {
        Coordinates(input.Latitude, input.Longitude);
        if (string.IsNullOrWhiteSpace(routeKey)) throw new ExternalUnavailable("Configure a chave de roteirização. A sequência manual está disponível na operação.");
        if (input.Stops is not { Length: >=1 and <=15 } || input.Stops.Any(item => item.Id < 1)
            || input.Stops.Select(item => item.Id).Distinct().Count() != input.Stops.Length)
            throw new InvalidData("Informe de 1 a 15 paradas numeradas sem repetição.");
        var jobs = new List<object>();
        foreach (var item in input.Stops)
        {
            var address = CompanyService.Text(item.Address, "Endereço", 250);
            var url = "https://api.openrouteservice.org/geocode/search?boundary.country=BR&size=1&text=" + Uri.EscapeDataString(address);
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            request.Headers.TryAddWithoutValidation("Authorization", routeKey);
            using var response = await client.SendAsync(request, ct);
            using var result = await ParseAsync(response, "openrouteservice", ct);
            var matches = result.RootElement.GetProperty("features");
            if (matches.GetArrayLength() == 0) throw new InvalidData($"Confirme o endereço da parada {item.Id}.");
            var xy = matches[0].GetProperty("geometry").GetProperty("coordinates").EnumerateArray().Take(2).Select(value => value.GetDouble()).ToArray();
            jobs.Add(new { id = item.Id, location = xy });
        }

        using var requestRoute = new HttpRequestMessage(HttpMethod.Post, "https://api.openrouteservice.org/optimization");
        requestRoute.Headers.TryAddWithoutValidation("Authorization", routeKey);
        requestRoute.Content = JsonContent.Create(new
        {
            jobs, vehicles = new[] { new { id = 1, profile = "driving-car", start = new[] { input.Longitude, input.Latitude } } }
        });
        using var routeResponse = await client.SendAsync(requestRoute, ct);
        using var route = await ParseAsync(routeResponse, "openrouteservice", ct);
        var routes = route.RootElement.GetProperty("routes");
        if (routes.GetArrayLength() == 0) throw new ExternalUnavailable("O serviço não encontrou uma rota para estas paradas.");
        var first = routes[0];
        var order = first.GetProperty("steps").EnumerateArray().Where(step => step.GetProperty("type").GetString() == "job")
            .Select(step => step.TryGetProperty("job", out var id) ? id.GetInt32() : step.GetProperty("id").GetInt32()).ToArray();
        if (order.Length != input.Stops.Length) throw new ExternalUnavailable("A roteirização deixou paradas sem atendimento.");
        var meters = first.TryGetProperty("distance", out var distance) ? distance.GetDecimal() : 0m;
        return new RouteEstimate(order, Math.Round(meters / 1000, 1), (int)Math.Ceiling(first.GetProperty("duration").GetDouble() / 60), "openrouteservice");
    }

    private static async Task<JsonDocument> ParseAsync(HttpResponseMessage message, string driver, CancellationToken ct)
    {
        if (!message.IsSuccessStatusCode) throw new ExternalUnavailable($"{driver} está indisponível para os parâmetros informados.");
        return await JsonDocument.ParseAsync(await message.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
    }

    private void Authorize(string segment)
    {
        if (product.Slug != segment) throw new MissingRecord();
        access.Require(Permission.Operations);
    }

    private static void Coordinates(double lat, double lon)
    {
        if (!double.IsFinite(lat) || !double.IsFinite(lon) || lat is < -90 or >90 || lon is < -180 or >180)
            throw new InvalidData("Informe coordenadas válidas em graus decimais.");
    }
}

public sealed class ExternalUnavailable(string message) : Exception(message);
