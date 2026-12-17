using Tonni.Application;

namespace Tonni.Web;

internal static class PestInventoryApi
{
    private sealed record ApplicationInput(Guid Order, string? Lot, string? Point, string? Quantity, string? Day);

    public static void MapPestInventoryApi(this WebApplication app)
    {
        var lots = app.MapGroup("/api/v1/produtos/lotes").RequireAuthorization();
        lots.MapGet("", (PestInventory service, string? q, Guid? produto, string? deposito, bool? arquivados, bool? vencidos, int? page,
            CancellationToken ct) => service.ListAsync(q, produto, deposito, arquivados == true, vencidos == true, page ?? 1, ct));
        lots.MapGet("/{id:guid}", (PestInventory service, Guid id, int? page, CancellationToken ct) => service.DetailAsync(id, page ?? 1, ct));
        lots.MapPost("", async (PestInventory service, PestLotInput input, HttpRequest request, CancellationToken ct) =>
        {
            var id = await service.SaveAsync(null, input, ct);
            return Results.Created($"{request.PathBase}/api/v1/produtos/lotes/{id:D}", new { id });
        });
        lots.MapPut("/{id:guid}", async (PestInventory service, Guid id, PestLotInput input, CancellationToken ct) =>
        {
            await service.SaveAsync(id, input, ct);
            return Results.NoContent();
        });
        lots.MapPost("/{id:guid}/situacao", async (PestInventory service, Guid id, PestActivation input, CancellationToken ct) =>
        {
            await service.SetActiveAsync(id, input, ct);
            return Results.NoContent();
        });
        lots.MapPost("/{id:guid}/movimentos/previa", (PestInventory service, Guid id, PestMoveInput input, CancellationToken ct) =>
            service.PreviewMoveAsync(id, input, ct));
        lots.MapPost("/{id:guid}/movimentos", async (PestInventory service, Guid id, PestMoveInput input, CancellationToken ct) =>
            new { id = await service.MoveAsync(id, input, ct) });
        lots.MapPost("/previa-aplicacao", (PestInventory service, ApplicationInput input, CancellationToken ct) =>
            service.PreviewApplicationAsync(input.Order, input.Lot, input.Point, input.Quantity, input.Day, ct));
        var purchases = lots.MapGroup("/{id:guid}/compras");
        purchases.MapPost("/previa", (PestInventory service, Guid id, PestPurchaseInput input, CancellationToken ct) =>
            service.PreviewPurchaseAsync(id, input, ct));
        purchases.MapPost("", async (PestInventory service, Guid id, PestPurchaseInput input, HttpRequest request, CancellationToken ct) =>
        {
            var purchase = await service.ReceivePurchaseAsync(id, input, ct);
            return Results.Created($"{request.PathBase}/api/v1/produtos/lotes/{id:D}/compras/{purchase:D}", new { id = purchase });
        });
        purchases.MapGet("/{purchase:guid}", (PestInventory service, Guid id, Guid purchase, CancellationToken ct) =>
            service.PurchaseAsync(id, purchase, ct));
        purchases.MapPost("/{purchase:guid}/estornar", async (PestInventory service, Guid id, Guid purchase, PestPurchaseReversal input, CancellationToken ct) =>
            new { id = await service.ReversePurchaseAsync(id, purchase, input, ct) });
        lots.MapPost("/{id:guid}/arquivos", async (PestInventory service, Guid id, int version, Guid operation, HttpRequest request, CancellationToken ct) =>
        {
            service.Require(true);
            if (!request.HasFormContentType) throw new Tonni.Application.InvalidData("Envie um único arquivo.");
            var form = await request.ReadFormAsync(ct);
            if (form.Files.Count != 1) throw new Tonni.Application.InvalidData("Envie um único arquivo.");
            var file = form.Files[0];
            await using var content = file.OpenReadStream();
            var saved = await service.AttachAsync(id, version, operation, new(file.FileName, content, file.Length), ct);
            return Results.Created($"{request.PathBase}/api/v1/produtos/lotes/{id:D}/arquivos/{saved:D}", new { id = saved });
        });
        lots.MapGet("/{id:guid}/arquivos/{file:guid}", async (PestInventory service, Guid id, Guid file, CancellationToken ct) =>
        {
            var document = await service.DownloadAsync(id, file, ct);
            return Results.File(document.Bytes, document.Media, document.Name);
        });
    }
}
