using Tonni.Application;

namespace Tonni.Web;

internal static class WorkshopServiceCatalogApi
{
    internal static void MapWorkshopServiceCatalogApi(this WebApplication app)
    {
        var routes = app.MapGroup("/api/v1" + WorkshopServiceCatalog.Path).RequireAuthorization();
        routes.MapGet("", (WorkshopServiceCatalog catalog, string? q, string? situacao, int? pagina, CancellationToken ct) =>
            catalog.BrowseAsync(q, situacao, pagina ?? 1, ct));
        routes.MapGet("/{id:guid}", (WorkshopServiceCatalog catalog, Guid id, CancellationToken ct) => catalog.ReadAsync(id, ct));
        routes.MapPost("", async (WorkshopServiceCatalog catalog, WorkshopCatalogServiceInput input, HttpRequest request, CancellationToken ct) =>
        {
            var id = await catalog.SaveAsync(null, input, ct);
            return Results.Created($"{request.PathBase}/api/v1{WorkshopServiceCatalog.Path}/{id:D}", new { id });
        });
        routes.MapPut("/{id:guid}", async (WorkshopServiceCatalog catalog, Guid id, WorkshopCatalogServiceInput input, CancellationToken ct) =>
        {
            await catalog.SaveAsync(id, input, ct);
            return Results.NoContent();
        });
    }
}
