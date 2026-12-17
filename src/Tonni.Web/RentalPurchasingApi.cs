using Tonni.Application;

namespace Tonni.Web;

internal static class RentalPurchasingApi
{
    private sealed record Change(int Version, string? Reason);

    public static void MapRentalPurchasingApi(this WebApplication app)
    {
        var api = app.MapGroup("/api/v1/compras").RequireAuthorization();
        api.MapGet("", (RentalPurchasing service, string? q, string? situacao, Guid? fornecedor, DateOnly? inicio, DateOnly? fim, int? page, int? size,
            CancellationToken ct) => service.ListAsync(q, situacao, fornecedor, inicio, fim, page ?? 1, size ?? 25, ct));
        api.MapGet("/resumo", (RentalPurchasing service, string? q, string? situacao, Guid? fornecedor, DateOnly? inicio, DateOnly? fim, int? page, int? size,
            CancellationToken ct) => service.DirectoryAsync(q, situacao, fornecedor, inicio, fim, page ?? 1, size ?? 25, ct));
        api.MapGet("/{id:guid}", (RentalPurchasing service, Guid id, CancellationToken ct) => service.GetAsync(id, ct));
        api.MapPost("/previa", (RentalPurchasing service, Guid? id, RentalPurchaseInput input, CancellationToken ct) => service.PreviewDraftAsync(id, input, ct));
        api.MapPost("", async (RentalPurchasing service, RentalPurchaseInput input, HttpRequest request, CancellationToken ct) =>
        {
            var id = await service.SaveAsync(null, input, ct);
            return Results.Created($"{request.PathBase}/api/v1/compras/{id:D}", new { id });
        });
        api.MapPut("/{id:guid}", async (RentalPurchasing service, Guid id, RentalPurchaseInput input, CancellationToken ct) =>
        {
            await service.SaveAsync(id, input, ct);
            return Results.NoContent();
        });
        api.MapPost("/{id:guid}/confirmar", async (RentalPurchasing service, Guid id, Change input, CancellationToken ct) =>
        {
            await service.ConfirmAsync(id, input.Version, ct);
            return Results.NoContent();
        });
        api.MapPost("/{id:guid}/encerrar", async (RentalPurchasing service, Guid id, Change input, CancellationToken ct) =>
        {
            await service.StopAsync(id, input.Version, input.Reason, ct);
            return Results.NoContent();
        });
        api.MapPost("/{id:guid}/itens/{item:guid}/receber/previa",
            (RentalPurchasing service, Guid id, Guid item, RentalPurchaseReceiptInput input, CancellationToken ct) => service.PreviewReceiptAsync(id, item, input, ct));
        api.MapPost("/{id:guid}/itens/{item:guid}/receber", async (RentalPurchasing service, Guid id, Guid item, RentalPurchaseReceiptInput input,
            HttpRequest request, CancellationToken ct) =>
        {
            var result = await service.ReceiveAsync(id, item, input, ct);
            return result.Repeated ? Results.Ok(result) : Results.Created($"{request.PathBase}/api/v1/compras/{id:D}", result);
        });
    }
}
