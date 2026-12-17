using Tonni.Application;

namespace Tonni.Web;

internal static class WaterPublicOrdersApi
{
    private sealed record Availability(int Version, bool Active);
    private sealed record Acceptance(int Version, Guid Client, DateOnly Delivery);
    private sealed record Rejection(int Version, string? Reason);

    public static void MapWaterPublicOrdersApi(this WebApplication app)
    {
        var links = app.MapGroup("/api/v1/link-pedido").RequireAuthorization();
        links.MapGet("", (WaterPublicOrders orders, string? q, bool? arquivados, int? p, CancellationToken ct) =>
            orders.LinksAsync(q, arquivados == true, p ?? 1, ct));
        links.MapGet("/{id:guid}", (WaterPublicOrders orders, Guid id, CancellationToken ct) => orders.LinkAsync(id, ct));
        links.MapPost("", async (WaterPublicOrders orders, WaterPublicLinkInput input, HttpRequest request, CancellationToken ct) =>
        {
            var id = await orders.SaveLinkAsync(null, input, ct);
            return Results.Created($"{request.PathBase}/api/v1/link-pedido/{id:D}", new { id });
        });
        links.MapPut("/{id:guid}", async (WaterPublicOrders orders, Guid id, WaterPublicLinkInput input, CancellationToken ct) =>
        {
            await orders.SaveLinkAsync(id, input, ct);
            return Results.NoContent();
        });
        links.MapPost("/{id:guid}/disponibilidade", async (WaterPublicOrders orders, Guid id, Availability change, CancellationToken ct) =>
        {
            await orders.SetLinkActiveAsync(id, change.Version, change.Active, ct);
            return Results.NoContent();
        });
        links.MapGet("/solicitacoes", (WaterPublicOrders orders, string? q, string? situacao, Guid? vinculo, int? p, CancellationToken ct) =>
            orders.RequestsAsync(q, situacao, vinculo, p ?? 1, ct));
        links.MapGet("/solicitacoes/{id:guid}", (WaterPublicOrders orders, Guid id, CancellationToken ct) => orders.RequestAsync(id, ct));
        links.MapPost("/solicitacoes/{id:guid}/aceitar", async (WaterPublicOrders orders, Guid id, Acceptance input, CancellationToken ct) =>
            Results.Ok(new { id = await orders.AcceptAsync(id, input.Version, input.Client, input.Delivery, ct) }));
        links.MapPost("/solicitacoes/{id:guid}/recusar", async (WaterPublicOrders orders, Guid id, Rejection input, CancellationToken ct) =>
        {
            await orders.RejectAsync(id, input.Version, input.Reason, ct);
            return Results.NoContent();
        });
    }
}
