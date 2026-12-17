using Tonni.Application;

namespace Tonni.Web;

internal static class WorkshopCountingApi
{
    public static void MapWorkshopCountingApi(this WebApplication app)
    {
        var api = app.MapGroup("/api/v1/inventario").RequireAuthorization();
        api.MapGet("/movimentos", (WorkshopInventory stock, string? q, string? tipo, int? page, int? size, CancellationToken ct) =>
            stock.MovementsAsync(q, tipo, page ?? 1, size ?? 25, ct));
        api.MapGet("/contagens", (WorkshopCounting counting, string? q, int? page, int? size, CancellationToken ct) =>
            counting.ListAsync(q, page ?? 1, size ?? 25, ct));
        api.MapGet("/contagens/{id:guid}", (WorkshopCounting counting, Guid id, CancellationToken ct) => counting.GetAsync(id, ct));
        api.MapPost("/contagens/previa", (WorkshopCounting counting, WorkshopCountInput input, CancellationToken ct) =>
            counting.PreviewAsync(input.Items, ct, input.Category, input.Brand));
        api.MapPost("/contagens", async (WorkshopCounting counting, WorkshopCountInput input, HttpRequest request, CancellationToken ct) =>
        {
            var result = await counting.CommitAsync(input, ct);
            return result.Repeated ? Results.Ok(result) : Results.Created($"{request.PathBase}/api/v1/inventario/contagens/{result.Id:D}", result);
        });
    }
}
