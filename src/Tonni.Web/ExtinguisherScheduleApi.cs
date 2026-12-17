using Tonni.Application;

namespace Tonni.Web;

internal static class ExtinguisherScheduleApi
{
    private sealed record ScheduleVersion(int Version);
    private sealed record VisitConfirmation(int AppointmentVersion, int ConfirmationVersion, bool Confirmed);
    private sealed record GroupVisits(int Version, Guid[] Visits);
    private sealed record GroupArchive(int Version, bool Archived);

    public static void MapExtinguisherScheduleApi(this WebApplication app)
    {
        var api = app.MapGroup("/api/v1/agenda").RequireAuthorization();
        api.MapGet("", (ExtinguisherSchedule agenda, DateOnly? inicio, DateOnly? fim, string? tipo, string? situacao, string? q,
            int? page, int? size, Guid? tecnico, CancellationToken ct) =>
        {
            var from = inicio ?? ExtinguisherAgendaModelDate.Today;
            return agenda.ListAsync(from, fim ?? ExtinguisherAgendaModelDate.End(from), tipo, situacao, q, page ?? 1, size ?? 25, ct, tecnico);
        });
        MapVisitGroups(api.MapGroup("/grupos"));
        api.MapPost("/{id:guid}/confirmacao", async (ExtinguisherSchedule agenda, Guid id, VisitConfirmation input, CancellationToken ct) =>
        {
            await agenda.ConfirmVisitAsync(id, input.AppointmentVersion, input.ConfirmationVersion, input.Confirmed, ct);
            return Results.NoContent();
        });
        api.MapGet("/{id:guid}", (ExtinguisherSchedule agenda, Guid id, CancellationToken ct) => agenda.GetAsync(id, ct));
        api.MapPost("", async (ExtinguisherSchedule agenda, ExtinguisherAppointmentInput input, HttpRequest request, CancellationToken ct) =>
        {
            var id = await agenda.SaveAsync(null, input, ct);
            return Results.Created($"{request.PathBase}/api/v1/agenda/{id:D}", new { id });
        });
        api.MapPut("/{id:guid}", async (ExtinguisherSchedule agenda, Guid id, ExtinguisherAppointmentInput input, CancellationToken ct) =>
        {
            await agenda.SaveAsync(id, input, ct);
            return Results.NoContent();
        });
        api.MapPost("/{id:guid}/cancelar", async (ExtinguisherSchedule agenda, Guid id, ScheduleVersion input, CancellationToken ct) =>
        {
            await agenda.CancelAsync(id, input.Version, ct);
            return Results.NoContent();
        });
        api.MapPost("/{id:guid}/ordem", async (ExtinguisherSchedule agenda, Guid id, ScheduleVersion input, CancellationToken ct) =>
            Results.Ok(new { orderId = await agenda.OpenOrderAsync(id, input.Version, ct) }));
    }

    private static void MapVisitGroups(RouteGroupBuilder groups)
    {
        groups.MapGet("", (ExtinguisherSchedule agenda, DateOnly? inicio, DateOnly? fim, string? q, Guid? tecnico,
            bool? arquivados, int? page, CancellationToken ct) =>
        {
            var from = inicio ?? ExtinguisherAgendaModelDate.Today;
            return agenda.ListGroupsAsync(from, fim ?? ExtinguisherAgendaModelDate.End(from), q, tecnico, arquivados ?? false, page ?? 1, ct);
        });
        groups.MapGet("/{id:guid}", (ExtinguisherSchedule agenda, Guid id, CancellationToken ct) => agenda.GetGroupAsync(id, ct));
        groups.MapGet("/{id:guid}/disponiveis", (ExtinguisherSchedule agenda, Guid id, int? page, CancellationToken ct) =>
            agenda.GroupChoicesAsync(id, page ?? 1, ct));
        groups.MapPost("", async (ExtinguisherSchedule agenda, ExtinguisherVisitGroupInput input, HttpRequest request, CancellationToken ct) =>
        {
            var id = await agenda.SaveGroupAsync(null, input, ct);
            return Results.Created($"{request.PathBase}/api/v1/agenda/grupos/{id:D}", new { id });
        });
        groups.MapPut("/{id:guid}", async (ExtinguisherSchedule agenda, Guid id, ExtinguisherVisitGroupInput input, CancellationToken ct) =>
        {
            await agenda.SaveGroupAsync(id, input, ct);
            return Results.NoContent();
        });
        groups.MapPost("/{id:guid}/visitas", async (ExtinguisherSchedule agenda, Guid id, GroupVisits input, CancellationToken ct) =>
        {
            await agenda.AddGroupVisitsAsync(id, input.Version, input.Visits, ct);
            return Results.NoContent();
        });
        groups.MapPost("/{id:guid}/visitas/{visit:guid}/retirar", async (ExtinguisherSchedule agenda, Guid id, Guid visit,
            ScheduleVersion input, CancellationToken ct) =>
        {
            await agenda.RemoveGroupVisitAsync(id, visit, input.Version, ct);
            return Results.NoContent();
        });
        groups.MapPost("/{id:guid}/arquivamento", async (ExtinguisherSchedule agenda, Guid id, GroupArchive input, CancellationToken ct) =>
        {
            await agenda.ArchiveGroupAsync(id, input.Version, input.Archived, ct);
            return Results.NoContent();
        });
    }
}

internal static class ExtinguisherAgendaModelDate
{
    internal static DateOnly Today => DateOnly.ParseExact(Ui.DateOnlyLocal(DateTimeOffset.UtcNow), "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
    internal static DateOnly End(DateOnly start) => start.AddDays(Math.Min(30, DateOnly.MaxValue.DayNumber - start.DayNumber));
}
