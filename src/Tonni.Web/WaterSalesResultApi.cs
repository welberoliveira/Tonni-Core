using Tonni.Application;

namespace Tonni.Web;

internal static class WaterSalesResultApi
{
    public static void MapWaterSalesResultApi(this WebApplication app)
    {
        var api = app.MapGroup("/api/v1").RequireAuthorization();
        api.MapGet(WaterSalesResults.Path, (WaterSalesResults result, DateOnly? inicio, DateOnly? fim, CancellationToken ct) =>
            result.ReadAsync(inicio, fim, true, ct));
        api.MapGet(WaterStockCosts.Path, (WaterStockCosts costs, string? q, bool? pendentes, int? p, CancellationToken ct) =>
            costs.ReadAsync(q, pendentes ?? true, p ?? 1, ct));
        api.MapGet(WaterStockCosts.Path + "/{id:guid}", (WaterStockCosts costs, Guid id, CancellationToken ct) =>
            costs.EntryAsync(id, ct));
        api.MapPut(WaterStockCosts.Path + "/{id:guid}", async (WaterStockCosts costs, Guid id, WaterCostInput input, CancellationToken ct) =>
        {
            await costs.SaveAsync(id, input, ct);
            return Results.NoContent();
        });
    }
}
