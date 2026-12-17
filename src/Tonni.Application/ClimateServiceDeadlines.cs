using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record ClimateServiceDeadline(string? Priority, int? ArrivalHours, int? ResolutionHours);

public sealed record ClimateOrderTiming(string Priority, int Revision, DateTimeOffset? ArrivalDue, DateTimeOffset? ArrivedAt,
    DateTimeOffset? ResolutionDue, DateTimeOffset? ResolvedAt,
    [property: System.Text.Json.Serialization.JsonIgnore] bool ClosedOrArchived,
    [property: System.Text.Json.Serialization.JsonIgnore] DateTimeOffset Now)
{
    public string ArrivalStatus => Status(ArrivalDue, ArrivedAt, ResolvedAt.HasValue || ClosedOrArchived);
    public string ResolutionStatus => Status(ResolutionDue, ResolvedAt, ClosedOrArchived);
    public bool CanRegisterArrival => ArrivedAt is null && ResolvedAt is null && !ClosedOrArchived;

    private string Status(DateTimeOffset? due, DateTimeOffset? recorded, bool stopped) => (due, recorded, stopped) switch
    {
        (null, _, _) => "Sem meta",
        ({ } target, { } done, _) => done <= target ? "Cumprido" : "Fora do prazo",
        (_, null, true) => "Sem registro",
        ({ } target, null, false) => Now > target ? "Em atraso" : "Em aberto"
    };

    public static string Stamp(DateTimeOffset? timestamp) => timestamp is { } time
        ? $"{ClimateAgenda.LocalDay(time):dd/MM/yyyy} às {ClimateAgenda.LocalTime(time):HH\\:mm}" : "—";

    internal static ClimateOrderTiming? From(WorkOrder order, DateTimeOffset now) => order.ClimateTimingPriority is { } priority
        ? new(priority, order.ClimateEvidenceVersion ?? 0, order.ClimateArrivalDue, order.ClimateArrivedAt,
            order.ClimateResolutionDue, order.ClimateResolvedAt, order.Closed.HasValue || order.Archived, now)
        : null;
}

public static class ClimateServiceDeadlines
{
    public const int MaxHours = 8760;
    public const string DefaultPriority = "Normal";

    internal static ClimateServiceDeadline[] Read(string? rules) =>
        rules is null ? [] : JsonSerializer.Deserialize<ClimateServiceDeadline[]>(rules) ?? [];

    public static ClimateServiceDeadline[] Rows(IReadOnlyList<ClimateServiceDeadline>? saved) =>
        ClimateOrderIntake.Priorities.Select(priority => saved?.FirstOrDefault(row => row.Priority == priority)
            ?? new ClimateServiceDeadline(priority, null, null)).ToArray();

    internal static string? Normalize(ClimateServiceDeadline[] input)
    {
        if (input.Length > ClimateOrderIntake.Priorities.Count ||
            input.Any(row => row is null || !ClimateOrderIntake.Priorities.Contains(row.Priority) ||
                row.ArrivalHours is < 1 or > MaxHours || row.ResolutionHours is < 1 or > MaxHours ||
                row.ArrivalHours > row.ResolutionHours) ||
            input.Select(row => row.Priority).Distinct(StringComparer.Ordinal).Count() != input.Length)
            throw new InvalidData("Informe um prazo por prioridade, de 1 a 8.760 horas. Quando usar as duas metas, a chegada deve ocorrer até a resolução.");
        var configured = Rows(input).Where(row => row.ArrivalHours.HasValue || row.ResolutionHours.HasValue).ToArray();
        return configured.Length > 0 ? JsonSerializer.Serialize(configured) : null;
    }

    internal static void SetPriority(WorkOrder order, string priority)
    {
        if (order.ClimateDeadlineRules is null || order.ClimateArrivedAt.HasValue || order.ClimateResolvedAt.HasValue) return;
        var rule = Read(order.ClimateDeadlineRules).FirstOrDefault(row => row.Priority == priority);
        order.ClimateTimingPriority = priority;
        order.ClimateArrivalDue = rule?.ArrivalHours is int arrival ? order.Created.AddHours(arrival) : null;
        order.ClimateResolutionDue = rule?.ResolutionHours is int resolution ? order.Created.AddHours(resolution) : null;
    }
}

public sealed partial class WorkService
{
    public async Task<DateTimeOffset> RecordClimateArrivalAsync(Guid id, int version, CancellationToken ct)
    {
        if (product.Slug != "climatizacao") throw new MissingRecord();
        RequireWorkPermission(ClimatePermissions.OrdersEdit);
        if (!await DbScope.LockActiveBranchAsync(db, access.CompanyId, access.BranchId, ct)) throw new MissingRecord();

        var order = await Visible().SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
        if (order.ClimateTimingPriority is null) throw new InvalidData("Esta ordem não possui prazos de atendimento configurados.");
        if (order.ClimateArrivedAt is { } existing) return existing;
        if (order.Version != version) throw new ConcurrentEdit();
        if (order.Archived || order.Closed.HasValue || order.ClimateResolvedAt.HasValue)
            throw new InvalidData("O atendimento deve estar aberto para registrar a chegada.");
        if (await ClimateServiceVisits.IsLinkedAsync(db, order, historical: false, ct))
            throw new InvalidData("Registre a chegada na visita conjunta desta ordem.");

        var now = DateTimeOffset.UtcNow;
        var arrived = now.AddTicks(-(now.Ticks % 10));
        order.ClimateArrivedAt = arrived;
        order.Version++;
        security.Log(order.Id, "clima.ordem_chegada");
        await SaveOperationAsync(ct);
        return arrived;
    }
}
