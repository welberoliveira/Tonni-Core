using Tonni.Application;

namespace Tonni.Web;

internal static class ClimateServiceVisitApi
{
    private sealed record VisitVersion(int Version);

    public static void MapClimateServiceVisitApi(this WebApplication app)
    {
        var api = app.MapGroup("/api/v1" + ClimateServiceVisits.Path).RequireAuthorization();
        api.MapGet("", (ClimateServiceVisits service, string? situacao, string? q, int? p, int? tamanho, CancellationToken ct) =>
            service.ListAsync(new(situacao, q, p ?? 1, tamanho ?? ClimateServiceVisits.DefaultSize), ct));
        api.MapGet("/opcoes", (ClimateServiceVisits service, Guid? visita, CancellationToken ct) => service.OptionsAsync(visita, ct));
        api.MapGet("/{id:guid}", (ClimateServiceVisits service, Guid id, CancellationToken ct) => service.DetailAsync(id, ct));
        api.MapPost("", async (ClimateServiceVisits service, ClimateServiceVisitInput input, HttpRequest request, CancellationToken ct) =>
        {
            var id = await service.SaveAsync(null, input, ct);
            return Results.Created($"{request.PathBase}/api/v1{ClimateServiceVisits.Path}/{id:D}", new { id });
        });
        api.MapPut("/{id:guid}", async (ClimateServiceVisits service, Guid id, ClimateServiceVisitInput input, CancellationToken ct) =>
        {
            await service.SaveAsync(id, input, ct);
            return Results.NoContent();
        });
        api.MapPost("/{id:guid}/chegada", async (ClimateServiceVisits service, Guid id, VisitVersion input, CancellationToken ct) =>
        {
            await service.ArriveAsync(id, input.Version, ct);
            return Results.NoContent();
        });
        api.MapPost("/{id:guid}/cancelar", async (ClimateServiceVisits service, Guid id, VisitVersion input, CancellationToken ct) =>
        {
            await service.CancelAsync(id, input.Version, ct);
            return Results.NoContent();
        });
        api.MapPost("/{id:guid}/concluir", async (ClimateServiceVisits service, Guid id, ClimateServiceVisitFinish input, CancellationToken ct) =>
        {
            await service.FinishAsync(id, input, ct);
            return Results.NoContent();
        });
        api.MapGet("/{id:guid}/relatorio", async (ClimateServiceVisits service, Guid id, CancellationToken ct) =>
        {
            var report = await service.DownloadAsync(id, ct);
            return Results.File(report.Content, "application/pdf", report.Name);
        });
    }
}
