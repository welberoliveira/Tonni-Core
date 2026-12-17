using Tonni.Application;

namespace Tonni.Web;

internal static class ClimateAgendaApi
{
    private sealed record CancelVisit(int Version);

    public static void MapClimateAgendaApi(this WebApplication app)
    {
        var api = app.MapGroup("/api/v1/agenda").RequireAuthorization();
        api.MapGet("", (ClimateAgenda agenda, DateOnly? inicio, DateOnly? fim, Guid? tecnico, string? status, string? q, int? page, CancellationToken ct) =>
        {
            var start = inicio ?? ClimateAgenda.LocalDay(DateTimeOffset.UtcNow);
            if (start.Year is < 2000 or > 2100) throw new InvalidData("Informe uma data inicial válida.");
            return agenda.ListAsync(start, fim ?? start.AddDays(30), tecnico, status, q, page ?? 1, ct);
        });
        api.MapGet("/{id:guid}", (ClimateAgenda agenda, Guid id, CancellationToken ct) => agenda.GetAsync(id, ct));
        api.MapPost("", async (ClimateAgenda agenda, ClimateVisitInput input, HttpRequest request, CancellationToken ct) =>
        {
            var id = await agenda.SaveAsync(null, input, ct);
            return Results.Created($"{request.PathBase}/api/v1/agenda/{id:D}", new { id });
        });
        api.MapPut("/{id:guid}", async (ClimateAgenda agenda, Guid id, ClimateVisitInput input, CancellationToken ct) =>
        {
            await agenda.SaveAsync(id, input, ct);
            return Results.NoContent();
        });
        api.MapPost("/{id:guid}/cancelar", async (ClimateAgenda agenda, Guid id, CancelVisit action, CancellationToken ct) =>
        {
            await agenda.CancelAsync(id, action.Version, ct);
            return Results.NoContent();
        });
    }
}
