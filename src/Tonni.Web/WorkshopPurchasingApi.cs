using Tonni.Application;
using Tonni.Modules;

namespace Tonni.Web;

internal static class WorkshopPurchasingApi
{
    private sealed record SupplierStatus(bool Active, int Version);
    private sealed record PurchaseCancellation(int Version, string? Reason);

    public static void MapWorkshopSuppliersApi(this WebApplication app)
    {
        var suppliers = app.MapGroup("/api/v1/fornecedores").RequireAuthorization();
        suppliers.MapGet("", (WorkshopSuppliers service, string? q, bool? arquivados, int? page, int? size, CancellationToken ct) =>
            service.ListAsync(q, arquivados ?? false, page ?? 1, size ?? 25, ct));
        if (app.Services.GetRequiredService<Product>().Slug == "locacao")
            suppliers.MapGet("/resumo", (WorkshopSuppliers service, string? q, string? situacao, int? page, int? size, CancellationToken ct) =>
                service.RentalDirectoryAsync(q, situacao, page ?? 1, size ?? 25, ct));
        suppliers.MapGet("/{id:guid}", (WorkshopSuppliers service, Guid id, CancellationToken ct) => service.GetAsync(id, ct));
        suppliers.MapPost("", async (WorkshopSuppliers service, WorkshopSupplierInput input, HttpRequest request, CancellationToken ct) =>
        {
            var id = await service.SaveAsync(null, input, ct);
            return Results.Created($"{request.PathBase}/api/v1/fornecedores/{id:D}", new { id });
        });
        suppliers.MapPut("/{id:guid}", async (WorkshopSuppliers service, Guid id, WorkshopSupplierInput input, CancellationToken ct) =>
        {
            await service.SaveAsync(id, input, ct);
            return Results.NoContent();
        });
        suppliers.MapPost("/{id:guid}/situacao", async (WorkshopSuppliers service, Guid id, SupplierStatus input, CancellationToken ct) =>
        {
            await service.SetActiveAsync(id, input.Active, input.Version, ct);
            return Results.NoContent();
        });
    }

    public static void MapWorkshopPurchasingApi(this WebApplication app)
    {
        app.MapWorkshopSuppliersApi();
        var purchases = app.MapGroup("/api/v1/compras").RequireAuthorization();
        purchases.MapGet("", (WorkshopPurchasing service, string? q, string? situacao, Guid? fornecedor, DateOnly? inicio, DateOnly? fim,
            int? page, int? size, CancellationToken ct) => service.ListAsync(q, situacao, fornecedor, inicio, fim, page ?? 1, size ?? 25, ct));
        purchases.MapGet("/{id:guid}", (WorkshopPurchasing service, Guid id, CancellationToken ct) => service.GetAsync(id, ct));
        purchases.MapPost("", async (WorkshopPurchasing service, WorkshopPurchaseInput input, HttpRequest request, CancellationToken ct) =>
        {
            var id = await service.SaveAsync(null, input, ct);
            return Results.Created($"{request.PathBase}/api/v1/compras/{id:D}", new { id });
        });
        purchases.MapPut("/{id:guid}", async (WorkshopPurchasing service, Guid id, WorkshopPurchaseInput input, CancellationToken ct) =>
        {
            await service.SaveAsync(id, input, ct);
            return Results.NoContent();
        });
        purchases.MapPost("/{id:guid}/cancelar", async (WorkshopPurchasing service, Guid id, PurchaseCancellation input, CancellationToken ct) =>
        {
            await service.CancelAsync(id, input.Version, input.Reason, ct);
            return Results.NoContent();
        });
        purchases.MapPost("/{id:guid}/recebimentos/previa", (WorkshopPurchasing service, Guid id, WorkshopReceiptInput input, CancellationToken ct) =>
            service.PreviewAsync(id, input, ct));
        purchases.MapPost("/{id:guid}/recebimentos", async (WorkshopPurchasing service, Guid id, WorkshopReceiptInput input, HttpRequest request, CancellationToken ct) =>
        {
            var result = await service.ReceiveAsync(id, input, ct);
            return result.Repeated ? Results.Ok(result) : Results.Created($"{request.PathBase}/api/v1/compras/{id:D}", result);
        });
    }
}
