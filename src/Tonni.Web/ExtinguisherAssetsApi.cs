using Tonni.Application;

namespace Tonni.Web;

internal static class ExtinguisherAssetsApi
{
    private sealed record AssetState(int Version, bool Active);

    public static void MapExtinguisherAssetsApi(this WebApplication app)
    {
        var api = app.MapGroup("/api/v1/equipamentos").RequireAuthorization();
        api.MapGet("", (ExtinguisherAssets service, string? q, Guid? cliente, string? agente, bool? arquivados,
            int? page, int? size, CancellationToken ct) => service.ListAsync(q, cliente, agente, arquivados ?? false, page ?? 1, size ?? 25, ct));
        api.MapGet("/{id:guid}", (ExtinguisherAssets service, Guid id, CancellationToken ct) => service.DetailsAsync(id, ct));
        api.MapPost("", async (ExtinguisherAssets service, HttpRequest request, ExtinguisherAssetInput input, CancellationToken ct) =>
        {
            var id = await service.SaveAsync(null, input, ct);
            return Results.Created($"{request.PathBase}/api/v1/equipamentos/{id:D}", new { id });
        });
        api.MapPut("/{id:guid}", async (ExtinguisherAssets service, Guid id, ExtinguisherAssetInput input, CancellationToken ct) =>
        {
            await service.SaveAsync(id, input, ct);
            return Results.NoContent();
        });
        api.MapPost("/{id:guid}/situacao", async (ExtinguisherAssets service, Guid id, AssetState input, CancellationToken ct) =>
        {
            await service.SetActiveAsync(id, input.Active, input.Version, ct);
            return Results.NoContent();
        });
    }
}
