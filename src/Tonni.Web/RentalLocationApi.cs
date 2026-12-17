using Tonni.Application;

namespace Tonni.Web;

internal static class RentalLocationApi
{
    private sealed record LocationStatus(int Version, bool Active);

    internal static void MapRentalLocationApi(this WebApplication app)
    {
        const string path = "/api/v1" + RentalLocations.Path;
        var group = app.MapGroup(path).RequireAuthorization();
        group.MapGet("", (RentalLocations locations, string? q, bool? arquivados, int? p, int? tamanho, CancellationToken ct) =>
            locations.ListAsync(q, arquivados ?? false, p ?? 1, tamanho ?? 25, ct));
        group.MapGet("/{id:guid}", (RentalLocations locations, Guid id, CancellationToken ct) => locations.ReadAsync(id, ct));
        group.MapPost("", async (RentalLocations locations, RentalLocationInput input, HttpRequest request, CancellationToken ct) =>
        {
            var id = await locations.SaveAsync(null, input, ct);
            return Results.Created($"{request.PathBase}{path}/{id:D}", new { id });
        });
        group.MapPut("/{id:guid}", async (RentalLocations locations, Guid id, RentalLocationInput input, CancellationToken ct) =>
        {
            await locations.SaveAsync(id, input, ct);
            return Results.NoContent();
        });
        group.MapPut("/{id:guid}/situacao", async (RentalLocations locations, Guid id, LocationStatus input, CancellationToken ct) =>
        {
            await locations.SetActiveAsync(id, input.Version, input.Active, ct);
            return Results.NoContent();
        });
    }
}
