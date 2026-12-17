using Tonni.Application;

namespace Tonni.Web;

internal static class WaterInventoryApi
{
    private sealed record StateInput(bool Active, int Version);
    private sealed record CancelInput(int Version, string? Reason);

    public static void MapWaterInventoryApi(this WebApplication app)
    {
        var stock = app.MapGroup("/api/v1/estoque").RequireAuthorization();
        stock.MapGet("", (WaterInventory inventory, Guid? produto, Guid? ordem, Guid? compra, string? tipo,
            DateOnly? inicio, DateOnly? fim, string? q, int? p, CancellationToken ct) =>
            inventory.ListAsync(new(produto, ordem, compra, null, tipo, inicio, fim, q), p ?? 1, ct));
        stock.MapGet("/saldos", (WaterInventory inventory, bool? inativos, CancellationToken ct) => inventory.ProductsAsync(inativos != true, ct));
        stock.MapGet("/{id:guid}", (WaterInventory inventory, Guid id, CancellationToken ct) => inventory.GetAsync(id, ct));
        stock.MapPost("/ajustes/previa", (WaterInventory inventory, WaterAdjustmentInput input, CancellationToken ct) => inventory.PreviewAsync(input, ct));
        stock.MapPost("/ajustes", async (WaterInventory inventory, WaterAdjustmentInput input, HttpRequest request, CancellationToken ct) =>
        {
            var id = await inventory.AdjustAsync(input, ct);
            return Results.Created($"{request.PathBase}/api/v1/estoque/{id:D}", new { id });
        });

        var buying = app.MapGroup("/api/v1/compras").RequireAuthorization();
        buying.MapGet("", (WaterPurchasing purchasing, Guid? fornecedor, Guid? produto, string? situacao, string? q, int? p, CancellationToken ct) =>
            purchasing.ListPurchasesAsync(fornecedor, produto, situacao, q, p ?? 1, ct));
        buying.MapGet("/{id:guid}", (WaterPurchasing purchasing, Guid id, CancellationToken ct) => purchasing.PurchaseAsync(id, ct));
        buying.MapPost("", async (WaterPurchasing purchasing, WaterPurchaseInput input, HttpRequest request, CancellationToken ct) =>
        {
            var id = await purchasing.SavePurchaseAsync(null, input, ct);
            return Results.Created($"{request.PathBase}/api/v1/compras/{id:D}", new { id });
        });
        buying.MapPut("/{id:guid}", async (WaterPurchasing purchasing, Guid id, WaterPurchaseInput input, CancellationToken ct) =>
        {
            await purchasing.SavePurchaseAsync(id, input, ct);
            return Results.NoContent();
        });
        buying.MapPost("/{id:guid}/receber/previa", (WaterPurchasing purchasing, Guid id, WaterReceiptInput input, CancellationToken ct) =>
            purchasing.PreviewReceiptAsync(id, input, ct));
        buying.MapPost("/{id:guid}/receber", async (WaterPurchasing purchasing, Guid id, WaterReceiptInput input, CancellationToken ct) =>
            new { movement = await purchasing.ReceiveAsync(id, input, ct) });
        buying.MapPost("/{id:guid}/cancelar", async (WaterPurchasing purchasing, Guid id, CancelInput input, CancellationToken ct) =>
        {
            await purchasing.CancelAsync(id, input.Version, input.Reason, ct);
            return Results.NoContent();
        });

        var suppliers = buying.MapGroup("/fornecedores");
        suppliers.MapGet("", (WaterPurchasing purchasing, string? q, bool? arquivados, int? p, CancellationToken ct) =>
            purchasing.ListSuppliersAsync(q, arquivados ?? false, p ?? 1, ct));
        suppliers.MapGet("/{id:guid}", (WaterPurchasing purchasing, Guid id, CancellationToken ct) => purchasing.SupplierAsync(id, ct));
        suppliers.MapPost("", async (WaterPurchasing purchasing, WaterSupplierInput input, HttpRequest request, CancellationToken ct) =>
        {
            var id = await purchasing.SaveSupplierAsync(null, input, ct);
            return Results.Created($"{request.PathBase}/api/v1/compras/fornecedores/{id:D}", new { id });
        });
        suppliers.MapPut("/{id:guid}", async (WaterPurchasing purchasing, Guid id, WaterSupplierInput input, CancellationToken ct) =>
        {
            await purchasing.SaveSupplierAsync(id, input, ct);
            return Results.NoContent();
        });
        suppliers.MapPost("/{id:guid}/situacao", async (WaterPurchasing purchasing, Guid id, StateInput input, CancellationToken ct) =>
        {
            await purchasing.SetSupplierActiveAsync(id, input.Active, input.Version, ct);
            return Results.NoContent();
        });
    }
}
