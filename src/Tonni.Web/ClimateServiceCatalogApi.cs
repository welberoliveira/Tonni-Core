using Tonni.Application;

namespace Tonni.Web;

internal static class ClimateServiceCatalogApi
{
    public static void MapClimateServiceCatalogApi(this WebApplication app)
    {
        var api = app.MapGroup("/api/v1" + ClimateServiceCatalog.Path).RequireAuthorization();
        api.MapGet("", (ClimateServiceCatalog service, string? q, string? situacao, int? p, int? tamanho, CancellationToken ct) =>
            service.DirectoryAsync(q, situacao, p ?? 1, tamanho ?? 30, ct));
        api.MapGet("/{id:guid}", (ClimateServiceCatalog service, Guid id, CancellationToken ct) => service.ReadAsync(id, ct));
        api.MapPost("", async (HttpRequest request, ClimateServiceCatalog service, ClimateServiceCatalogInput input, CancellationToken ct) =>
        {
            var id = await service.SaveAsync(null, input, ct);
            return Results.Created($"{request.PathBase}/api/v1{ClimateServiceCatalog.Path}/{id:D}", new { id });
        });
        api.MapPut("/{id:guid}", async (ClimateServiceCatalog service, Guid id, ClimateServiceCatalogInput input, CancellationToken ct) =>
        {
            await service.SaveAsync(id, input, ct);
            return Results.NoContent();
        });
    }
}
