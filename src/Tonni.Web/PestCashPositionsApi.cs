using Tonni.Application;

namespace Tonni.Web;

internal static class PestCashPositionsApi
{
    internal static void MapPestCashPositionsApi(this WebApplication app)
    {
        var api = app.MapGroup("/api/v1" + PestCashPositions.Path).RequireAuthorization();
        api.MapGet("", (PestCashPositions positions, bool? arquivados, int? p, CancellationToken ct) =>
            positions.ListAsync(arquivados == true, p ?? 1, ct));
        api.MapGet("/{id:guid}", (PestCashPositions positions, Guid id, CancellationToken ct) => positions.ReadAsync(id, ct));
        api.MapPost("", async (PestCashPositions positions, PestCashPositionInput input, HttpRequest request, CancellationToken ct) =>
        {
            var id = await positions.SaveAsync(null, input, ct);
            return Results.Created(request.PathBase + "/api/v1" + PestCashPositions.Path + $"/{id:D}", new { id });
        });
        api.MapPut("/{id:guid}", async (PestCashPositions positions, Guid id, PestCashPositionInput input, CancellationToken ct) =>
        {
            await positions.SaveAsync(id, input, ct);
            return Results.NoContent();
        });
        api.MapPost("/{id:guid}/situacao", async (PestCashPositions positions, Guid id, Change input, CancellationToken ct) =>
        {
            await positions.SetActiveAsync(id, input.Version, input.Active, ct);
            return Results.NoContent();
        });
    }

    private sealed record Change(int Version, bool Active);
}
