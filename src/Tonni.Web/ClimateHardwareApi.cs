using Tonni.Application;

namespace Tonni.Web;

internal static class ClimateHardwareApi
{
    private sealed record Cancellation(int Version);

    internal static void MapClimateHardwareApi(this WebApplication app)
    {
        var routes = app.MapGroup("/api/v1" + ClimateHardwareOrders.Shop).RequireAuthorization();
        routes.AddEndpointFilter(async (context, next) =>
        {
            context.HttpContext.Response.Headers.CacheControl = "no-store";
            return await next(context);
        });
        routes.MapGet("", (ClimateHardwareOrders shop, string? q, int? p, CancellationToken ct) => shop.CatalogAsync(q, p ?? 1, ct));
        routes.MapGet("/pedidos", (ClimateHardwareOrders shop, string? q, string? situacao, int? p, int? tamanho, CancellationToken ct) =>
            shop.ListAsync(q, situacao, p ?? 1, tamanho ?? 25, ct));
        routes.MapGet("/pedidos/{id:guid}", (ClimateHardwareOrders shop, Guid id, CancellationToken ct) => shop.GetAsync(id, ct));
        routes.MapPost("/pedidos", async (ClimateHardwareOrders shop, HttpRequest request, ClimateHardwareInput input, CancellationToken ct) =>
        {
            var id = await shop.SaveAsync(null, input, ct);
            return Results.Created($"{request.PathBase}/api/v1{ClimateHardwareOrders.Orders}/{id:D}", new { id });
        });
        routes.MapPut("/pedidos/{id:guid}", async (ClimateHardwareOrders shop, Guid id, ClimateHardwareInput input, CancellationToken ct) =>
        {
            await shop.SaveAsync(id, input, ct);
            return Results.NoContent();
        });
        routes.MapPost("/pedidos/{id:guid}/cancelar", async (ClimateHardwareOrders shop, Guid id, Cancellation input, CancellationToken ct) =>
        {
            await shop.CancelAsync(id, input.Version, ct);
            return Results.NoContent();
        });
    }
}
