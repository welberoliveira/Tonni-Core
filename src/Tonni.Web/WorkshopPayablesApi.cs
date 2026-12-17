using Tonni.Application;

namespace Tonni.Web;

internal static class WorkshopPayablesApi
{
    private sealed record AccountChange(int Version, string? Reason);
    private sealed record DreClassification(int Version, string? DreLine);

    public static void MapWorkshopPayablesApi(this WebApplication app, bool rental = false)
    {
        var api = app.MapGroup("/api/v1/contas-a-pagar").RequireAuthorization();
        api.MapGet("", (WorkshopPayables service, string? q, string? situacao, DateOnly? inicio, DateOnly? fim, int? page, int? size, CancellationToken ct) =>
            service.ListAsync(q, situacao, inicio, fim, page ?? 1, size ?? 25, false, ct));
        api.MapGet("/{id:guid}", (WorkshopPayables service, Guid id, CancellationToken ct) => service.GetAsync(id, ct));
        api.MapGet("/compra/{id:guid}", (WorkshopPayables service, Guid id, CancellationToken ct) => service.PurchaseSourceAsync(id, ct));
        api.MapPost("", async (WorkshopPayables service, PayableInput input, HttpRequest request, CancellationToken ct) =>
        {
            var id = await service.SaveAsync(null, input, ct);
            return Results.Created($"{request.PathBase}/api/v1/contas-a-pagar/{id:D}", new { id });
        });
        api.MapPut("/{id:guid}", async (WorkshopPayables service, Guid id, PayableInput input, CancellationToken ct) =>
        {
            await service.SaveAsync(id, input, ct);
            return Results.NoContent();
        });
        if (rental)
            api.MapPut("/{id:guid}/classificacao-dre", async (WorkshopPayables service, Guid id, DreClassification input, CancellationToken ct) =>
            {
                await service.ClassifyDreAsync(id, input.Version, input.DreLine, ct);
                return Results.NoContent();
            });
        api.MapPost("/{id:guid}/cancelar", async (WorkshopPayables service, Guid id, AccountChange input, CancellationToken ct) =>
        {
            await service.CancelAsync(id, input.Version, input.Reason, ct);
            return Results.NoContent();
        });
        api.MapPost("/{id:guid}/restaurar", async (WorkshopPayables service, Guid id, AccountChange input, CancellationToken ct) =>
        {
            await service.RestoreAsync(id, input.Version, ct);
            return Results.NoContent();
        });
        api.MapPost("/{id:guid}/parcelas/{number:int}/pagamentos", async (WorkshopPayables service, Guid id, int number, PayablePaymentInput input,
            HttpRequest request, CancellationToken ct) =>
        {
            var result = await service.PayAsync(id, number, input, ct);
            return result.Repeated ? Results.Ok(result) : Results.Created($"{request.PathBase}/api/v1/contas-a-pagar/{id:D}", result);
        });
        api.MapPost("/{id:guid}/pagamentos/{payment:guid}/estornar", async (WorkshopPayables service, Guid id, Guid payment, PayableReversalInput input,
            HttpRequest request, CancellationToken ct) =>
        {
            var result = await service.ReverseAsync(id, payment, input, ct);
            return result.Repeated ? Results.Ok(result) : Results.Created($"{request.PathBase}/api/v1/contas-a-pagar/{id:D}", result);
        });
    }
}
