using Tonni.Application;

namespace Tonni.Web;

internal static class ClimateProcedureApi
{
    private sealed record State(int Version, bool Active);

    internal static void MapClimateProcedureApi(this WebApplication app)
    {
        var api = app.MapGroup("/api/v1/procedimentos").RequireAuthorization();
        api.MapGet("", (ClimateProcedures service, string? q, string? tipo, bool? arquivados, int? page, int? size, CancellationToken ct) =>
            service.ListAsync(q, tipo, arquivados ?? false, page ?? 1, size ?? 30, ct));
        api.MapGet("/{id:guid}", (ClimateProcedures service, Guid id, int? revisao, CancellationToken ct) => service.GetAsync(id, revisao, ct));
        api.MapGet("/{id:guid}/revisoes", (ClimateProcedures service, Guid id, CancellationToken ct) => service.HistoryAsync(id, ct));
        api.MapPost("", async (ClimateProcedures service, ClimateProcedureInput input, HttpRequest request, CancellationToken ct) =>
        {
            var id = await service.SaveAsync(null, input, ct);
            return Results.Created($"{request.PathBase}/api/v1/procedimentos/{id:D}", new { id });
        });
        api.MapPut("/{id:guid}", async (ClimateProcedures service, Guid id, ClimateProcedureInput input, CancellationToken ct) =>
        {
            await service.SaveAsync(id, input, ct);
            return Results.NoContent();
        });
        api.MapPost("/{id:guid}/situacao", async (ClimateProcedures service, Guid id, State input, CancellationToken ct) =>
        {
            await service.SetActiveAsync(id, input.Version, input.Active, ct);
            return Results.NoContent();
        });
    }
}
