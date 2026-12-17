using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record ExtinguisherPlanInput(DateOnly? Day, string? BaseAddress, int Vehicles, string? Provider, string? Optimizer, Guid[]? Orders = null);
public sealed record ExtinguisherPlanStop(Guid OrderId, string Order, string Stage, string Client, string Address, DateOnly Due);
public sealed record ExtinguisherPlanVehicle(int Number, decimal Kilometres, int Minutes, IReadOnlyList<ExtinguisherPlanStop> Stops, string UseToken);
public sealed record ExtinguisherRoutePlan(string BaseAddress, string Source, bool Simulated, int VehiclesRequested, IReadOnlyList<ExtinguisherPlanVehicle> Vehicles);
public sealed record ExtinguisherPlanCandidates(IReadOnlyList<ExtinguisherPlanStop> Items, bool More);

public sealed class ExtinguisherRoutePlanning(TonniDb db, ExtinguisherRouting routing, WorkService work, Access access, AccessService audit, ExtinguisherGoogleRouting google,
    IDataProtectionProvider protection)
{
    public const string Path = "/rota-coleta/planejamento";
    public const string Simulation = "simulacao";
    public const string Google = "google";
    public const string Heuristic = "heuristico";
    public const string Provider = "provedor";
    public const int MaxVehicles = 10;
    public const int StopsPerVehicle = 24;
    private const int CandidatesLimit = MaxVehicles * StopsPerVehicle;
    private sealed record PlanningPoint(ExtinguisherRouteChoice Choice, ExtinguisherRoutePoint Point);
    private sealed record UsePlan(Guid Operation, Guid Actor, Guid Company, Guid Branch, DateOnly? Day, ExtinguisherRouteChoice[] Stops, decimal? Distance);

    public bool GoogleConfigured => google.Configured;

    public async Task<ExtinguisherPlanCandidates> CandidatesAsync(DateOnly? day, CancellationToken ct)
    {
        routing.Require(true);
        ValidateDay(day);
        var choices = await work.ExtinguisherRouteChoicesAsync(null, null, ct, due: day, limit: CandidatesLimit + 1);
        return new(choices.Take(CandidatesLimit).Select(Stop).ToArray(), choices.Count > CandidatesLimit);
    }

    public async Task<ExtinguisherRoutePlan> PreviewAsync(ExtinguisherPlanInput input, CancellationToken ct)
    {
        routing.Require(true);
        ValidateDay(input.Day);
        if (input.Vehicles is < 1 or > MaxVehicles) throw new InvalidData($"Informe entre 1 e {MaxVehicles} veículos.");
        if (input.Provider is not (Simulation or Google) || input.Optimizer is not (Heuristic or Provider))
            throw new InvalidData("Selecione um provedor e um otimizador para a rota.");
        var simulated = input.Provider == Simulation;
        if (simulated && input.Optimizer == Provider) throw new InvalidData("Use o otimizador heurístico no modo de simulação.");
        var baseAddress = CompanyService.Text(input.BaseAddress, "Endereço da base", 300);
        var capacity = input.Vehicles * StopsPerVehicle;
        var ids = (input.Orders ?? []).Distinct().ToArray();
        if (ids.Length > capacity || ids.Contains(Guid.Empty)) throw new InvalidData($"Selecione até {capacity} ordens para esta frota.");
        var choices = await work.ExtinguisherRouteChoicesAsync(null, null, ct, due: input.Day,
            selected: ids.Length > 0 ? ids : null, limit: CandidatesLimit + 1);
        if (ids.Length > 0 && ids.Length != choices.Count) throw new InvalidData("Algumas ordens saíram do recorte de coleta ou entrega. Atualize a lista.");
        if (choices.Count == 0) throw new InvalidData("Nenhuma ordem elegível para coleta ou entrega no recorte informado.");
        if (choices.Count > capacity) throw new InvalidData($"Há mais de {capacity} paradas neste recorte. Selecione as ordens da frota ou informe mais veículos.");
        if (choices.FirstOrDefault(row => string.IsNullOrWhiteSpace(row.Address) || row.Address.Trim().Length > 300) is { } invalid)
            throw new InvalidData($"Confira o endereço da ordem {RecordCode.Format(invalid.Number, RecordCode.OrderPrefix)} antes de planejar.");

        var origin = simulated ? SimulatedPoint(baseAddress) : await google.GeocodeAsync(baseAddress, "da base", ct);
        var locations = await LocationsAsync(choices, baseAddress, origin, simulated, ct);
        var points = choices.Select(choice => new PlanningPoint(choice, locations[choice.Address.Trim()]))
            .OrderBy(point => Angle(origin, point.Point)).ThenBy(point => Kilometres(origin, point.Point))
            .ThenBy(point => point.Choice.Number).ToArray();
        var used = Math.Min(input.Vehicles, points.Length);
        var result = new List<ExtinguisherPlanVehicle>(used);
        var index = 0;
        for (var vehicle = 0; vehicle < used; vehicle++)
        {
            var count = points.Length / used + (vehicle < points.Length % used ? 1 : 0);
            var sector = points.AsSpan(index, count).ToArray();
            index += count;
            var ordered = Nearest(origin, sector);
            var estimate = simulated ? SimulatedEstimate(origin, ordered)
                : await google.RouteAsync(origin, ordered.Select(item => item.Point).ToArray(), input.Optimizer == Provider, ct);
            var stops = estimate.Sequence.Select(position => ordered[position].Choice).ToArray();
            var use = new UsePlan(Guid.NewGuid(), access.User.Id, access.CompanyId, access.BranchId, input.Day, stops, simulated ? null : estimate.Kilometres);
            result.Add(new(vehicle + 1, estimate.Kilometres, estimate.Minutes, stops.Select(Stop).ToArray(),
                Protector().Protect(JsonSerializer.Serialize(use), TimeSpan.FromMinutes(30))));
        }
        audit.Log(access.BranchId, "oficina.rota_planejar", detail: $"{(simulated ? "Simulação local" : "Google Maps")} · {used} roteiro(s) · {points.Length} parada(s)");
        await db.SaveChangesAsync(ct);
        return new(baseAddress, simulated ? "Simulação local · heurístico" : input.Optimizer == Provider
            ? "Google Maps · ordem otimizada pelo provedor" : "Google Maps · ordem calculada pelo Tonni", simulated, input.Vehicles, result);
    }

    public async Task<ExtinguisherRouteInput> UseAsync(string? token, CancellationToken ct)
    {
        routing.Require(true);
        var plan = Open(token);
        if (plan.Actor != access.User.Id || plan.Company != access.CompanyId || plan.Branch != access.BranchId) throw new MissingRecord();
        var ids = plan.Stops.Select(row => row.OrderId).ToArray();
        var current = (await work.ExtinguisherRouteChoicesAsync(null, null, ct, due: plan.Day, selected: ids)).ToDictionary(row => row.OrderId);
        foreach (var stop in plan.Stops)
        {
            if (!current.TryGetValue(stop.OrderId, out var found) || stop != found)
                throw new ConcurrentEdit("As ordens ou seus endereços mudaram desde o planejamento. Gere outro roteiro.");
        }
        var lines = string.Join('\n', plan.Stops.Select(row => ExtinguisherRouting.StopLine(row.Stage,
            RecordCode.Format(row.Number, RecordCode.OrderPrefix), "", row.Address.ReplaceLineEndings(" "))));
        return new(plan.Operation, plan.Day ?? ClimateAgenda.LocalDay(DateTimeOffset.UtcNow), null,
            plan.Distance?.ToString("0.###", CultureInfo.InvariantCulture), lines);
    }

    private async Task<IReadOnlyDictionary<string, ExtinguisherRoutePoint>> LocationsAsync(IReadOnlyList<ExtinguisherRouteChoice> choices,
        string baseAddress, ExtinguisherRoutePoint origin, bool simulated, CancellationToken ct)
    {
        var unique = choices.GroupBy(row => row.Address.Trim(), StringComparer.OrdinalIgnoreCase)
            .Where(group => !string.Equals(group.Key, baseAddress, StringComparison.OrdinalIgnoreCase)).ToArray();
        var locations = new ConcurrentDictionary<string, ExtinguisherRoutePoint>(StringComparer.OrdinalIgnoreCase) { [baseAddress] = origin };
        if (simulated)
        {
            foreach (var group in unique) locations[group.Key] = SimulatedPoint(group.Key);
        }
        else
        {
            await Parallel.ForEachAsync(unique, new ParallelOptions { MaxDegreeOfParallelism = 8, CancellationToken = ct }, async (group, token) =>
            {
                var code = RecordCode.Format(group.First().Number, RecordCode.OrderPrefix);
                locations[group.Key] = await google.GeocodeAsync(group.Key, $"da ordem {code}", token);
            });
        }
        return locations;
    }

    private static ExtinguisherPlanStop Stop(ExtinguisherRouteChoice choice) => new(choice.OrderId,
        RecordCode.Format(choice.Number, RecordCode.OrderPrefix), ExtinguisherRouting.Kind(choice.Stage),
        choice.Client, choice.Address, DateOnly.FromDateTime(choice.Due.ToOffset(TimeSpan.FromHours(-3)).DateTime));

    private static PlanningPoint[] Nearest(ExtinguisherRoutePoint origin, PlanningPoint[] points)
    {
        var remaining = points.ToList();
        var ordered = new List<PlanningPoint>(points.Length);
        var current = origin;
        while (remaining.Count > 0)
        {
            var next = remaining.MinBy(row => Kilometres(row.Point, current))!;
            ordered.Add(next);
            current = next.Point;
            remaining.Remove(next);
        }
        return ordered.ToArray();
    }

    private static ExtinguisherRouteEstimate SimulatedEstimate(ExtinguisherRoutePoint origin, PlanningPoint[] points)
    {
        var previous = origin;
        double km = 0;
        foreach (var point in points)
        {
            km += Kilometres(previous, point.Point);
            previous = point.Point;
        }
        km += Kilometres(previous, origin);
        return new(Enumerable.Range(0, points.Length).ToArray(), (decimal)Math.Round(km, 3),
            (int)Math.Ceiling(km * 2));
    }

    private static ExtinguisherRoutePoint SimulatedPoint(string address)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(address.Trim().ToUpperInvariant()));
        return new(-19.92 + BinaryPrimitives.ReadUInt32LittleEndian(hash) / (double)uint.MaxValue * 0.2,
            -43.94 + BinaryPrimitives.ReadUInt32LittleEndian(hash.AsSpan(4)) / (double)uint.MaxValue * 0.2);
    }

    private static double Angle(ExtinguisherRoutePoint a, ExtinguisherRoutePoint b) =>
        Math.Atan2(b.Latitude - a.Latitude, (b.Longitude - a.Longitude) * Math.Cos(Radians(a.Latitude)));

    private static double Kilometres(ExtinguisherRoutePoint a, ExtinguisherRoutePoint b)
    {
        var h1 = Math.Sin(Radians(b.Latitude - a.Latitude) / 2);
        var h2 = Math.Sin(Radians(b.Longitude - a.Longitude) / 2);
        return 12_742 * Math.Asin(Math.Sqrt(Math.Clamp(h1 * h1 + h2 * h2 * Math.Cos(Radians(a.Latitude)) * Math.Cos(Radians(b.Latitude)), 0, 1)));
    }

    private static double Radians(double degrees) => degrees * Math.PI / 180;

    private static void ValidateDay(DateOnly? day)
    {
        if (day is { Year: < 2000 or > 2100 }) throw new InvalidData("Informe uma data válida para o recorte das ordens.");
    }

    private ITimeLimitedDataProtector Protector() => protection.CreateProtector("Tonni.Extintores.PlanejamentoDeRotas.v1").ToTimeLimitedDataProtector();

    private UsePlan Open(string? token)
    {
        const string invalid = "O planejamento expirou ou é inválido. Gere uma nova prévia.";
        if (string.IsNullOrWhiteSpace(token) || token.Length > 240_000) throw new InvalidData(invalid);
        try { return JsonSerializer.Deserialize<UsePlan>(Protector().Unprotect(token)) ?? throw new InvalidData(invalid); }
        catch (Exception error) when (error is CryptographicException or JsonException or FormatException) { throw new InvalidData(invalid); }
    }
}
