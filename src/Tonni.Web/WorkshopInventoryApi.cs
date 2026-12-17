using Tonni.Application;

namespace Tonni.Web;

internal static class WorkshopInventoryApi
{
    private sealed record StockStatus(bool Active, int Version);

    public static void MapWorkshopInventoryApi(this WebApplication app)
    {
        var api = app.MapGroup("/api/v1/estoque").RequireAuthorization();
        api.MapGet("", (WorkshopInventory stock, string? q, string? categoria, bool? arquivados, int? page, int? size, string? marca, CancellationToken ct) =>
            stock.ListAsync(q, categoria, arquivados ?? false, page ?? 1, size ?? 25, ct, marca));
        api.MapGet("/controle", (WorkshopInventory stock, string? q, string? categoria, string? marca, string? tipo,
            string? quantidade, string? ordenar, bool? arquivados, int? page, int? size, CancellationToken ct) =>
            stock.ControlAsync(new(q, categoria, marca, tipo, quantidade, ordenar, arquivados == true, page ?? 1, size ?? 25), ct));
        api.MapGet("/marcas", (WorkshopInventory stock, bool? arquivados, CancellationToken ct) => stock.BrandsAsync(arquivados ?? false, ct));
        api.MapGet("/{id:guid}", (WorkshopInventory stock, Guid id, CancellationToken ct) => stock.GetAsync(id, ct));
        api.MapGet("/{id:guid}/previsao", (WorkshopInventory stock, Guid id, int? entradas, int? saidas, CancellationToken ct) =>
            stock.ForecastAsync(id, entradas ?? 1, saidas ?? 1, ct));
        api.MapGet("/{id:guid}/movimentos", (WorkshopInventory stock, Guid id, int? page, int? size, CancellationToken ct) =>
            stock.HistoryAsync(id, page ?? 1, size ?? 25, ct));
        api.MapPost("", async (WorkshopInventory stock, WorkshopMaterialInput input, HttpRequest request, CancellationToken ct) =>
        {
            var id = await stock.SaveAsync(null, input, ct);
            return Results.Created($"{request.PathBase}/api/v1/estoque/{id:D}", new { id });
        });
        api.MapPut("/{id:guid}", async (WorkshopInventory stock, Guid id, WorkshopMaterialInput input, CancellationToken ct) =>
        {
            await stock.SaveAsync(id, input, ct);
            return Results.NoContent();
        });
        api.MapPost("/{id:guid}/movimentos", async (WorkshopInventory stock, Guid id, WorkshopStockInput input, CancellationToken ct) =>
            Results.Ok(new { id = await stock.MoveAsync(id, input, ct) }));
        api.MapPost("/{id:guid}/situacao", async (WorkshopInventory stock, Guid id, StockStatus input, CancellationToken ct) =>
        {
            await stock.SetActiveAsync(id, input.Active, input.Version, ct);
            return Results.NoContent();
        });
    }
}
