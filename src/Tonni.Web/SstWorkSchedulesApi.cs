using Tonni.Application;

namespace Tonni.Web;

internal static class SstWorkSchedulesApi
{
    private sealed record ScheduleStatus(int Version, bool Archived);

    public static void MapSstWorkSchedulesApi(this WebApplication app)
    {
        var api = app.MapGroup("/api/v1/atestados/jornadas").RequireAuthorization();
        api.MapGet("", async (SstWorkSchedules service, string? q, Guid? unidade, bool? arquivados, int? p, CancellationToken ct) =>
        {
            var page = await service.ListAsync(q, unidade, arquivados == true, p ?? 1, ct);
            return new { page.Rows, page.HasNext };
        });
        api.MapGet("/{id:guid}", (SstWorkSchedules service, Guid id, CancellationToken ct) => service.ReadAsync(id, ct));
        api.MapPost("", async (SstWorkSchedules service, SstWorkScheduleInput input, HttpRequest request, CancellationToken ct) =>
        {
            var id = await service.SaveAsync(null, input, ct);
            return Results.Created($"{request.PathBase}/api/v1/atestados/jornadas/{id:D}", new { id });
        });
        api.MapPut("/{id:guid}", async (SstWorkSchedules service, Guid id, SstWorkScheduleInput input, CancellationToken ct) =>
        {
            await service.SaveAsync(id, input, ct);
            return Results.NoContent();
        });
        api.MapPost("/{id:guid}/situacao", async (SstWorkSchedules service, Guid id, ScheduleStatus status, CancellationToken ct) =>
        {
            await service.SetArchivedAsync(id, status.Version, status.Archived, ct);
            return Results.NoContent();
        });
    }
}
