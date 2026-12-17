using Tonni.Application;

namespace Tonni.Web;

internal static class ClimateCostCentersApi
{
    private sealed record ActiveInput(int Version, bool Active);

    internal static void MapClimateCostCentersApi(this WebApplication app)
    {
        var api = app.MapGroup("/api/v1" + ClimateCostCenters.Path).RequireAuthorization();
        api.MapGet("", (ClimateCostCenters centers, DateOnly? inicio, DateOnly? fim, Guid? centro, int? p, CancellationToken ct) =>
            centers.ReportAsync(new(inicio, fim, centro, p ?? 1), false, ct));
        api.MapGet("/{id:guid}", (ClimateCostCenters centers, Guid id, CancellationToken ct) => centers.ReadAsync(id, ct));
        api.MapPost("", async (ClimateCostCenters centers, ClimateCostCenterInput input, HttpRequest request, CancellationToken ct) =>
        {
            var id = await centers.SaveAsync(null, input, ct);
            return Results.Created($"{request.PathBase}/api/v1{ClimateCostCenters.Path}/{id:D}", new { id });
        });
        api.MapPut("/{id:guid}", async (ClimateCostCenters centers, Guid id, ClimateCostCenterInput input, CancellationToken ct) =>
        {
            await centers.SaveAsync(id, input, ct);
            return Results.NoContent();
        });
        api.MapPost("/{id:guid}/situacao", async (ClimateCostCenters centers, Guid id, ActiveInput input, CancellationToken ct) =>
        {
            await centers.SetActiveAsync(id, input.Version, input.Active, ct);
            return Results.NoContent();
        });
    }
}
