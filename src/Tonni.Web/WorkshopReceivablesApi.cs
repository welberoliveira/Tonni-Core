using Tonni.Application;

namespace Tonni.Web;

internal static class WorkshopReceivablesApi
{
    private sealed record AccountChange(int Version, string? Reason);
    private sealed record OrderReceiptPreviewInput(int Version, Dictionary<string, string?> Values);

    public static void MapWorkshopReceivablesApi(this WebApplication app, bool pest = false, bool water = false, bool security = false, bool rental = false, bool sst = false)
    {
        var api = app.MapGroup("/api/v1/contas-a-receber").RequireAuthorization();
        api.MapGet("", (WorkshopReceivables service, string? q, string? situacao, DateOnly? inicio, DateOnly? fim, int? page, int? size,
            string? categoria, Guid? cliente, string? origem, bool? emissao, string? ordem, CancellationToken ct) =>
            service.ListAsync(q, situacao, inicio, fim, page ?? 1, size ?? 25, false, ct, category: categoria, client: cliente,
                workshop: service.IsWorkshop ? new(origem, emissao == true) : null, rentalSort: rental ? ordem : null));
        api.MapGet("/parcelas", (WorkshopReceivables service, string? q, string? situacao, DateOnly? inicio, DateOnly? fim, int? page, int? size,
            string? categoria, Guid? cliente, string? origem, bool? emissao, string? ordem, CancellationToken ct) =>
            service.ListAsync(q, situacao, inicio, fim, page ?? 1, size ?? 25, false, ct, byPart: true, category: categoria, client: cliente,
                workshop: service.IsWorkshop ? new(origem, emissao == true) : null, rentalSort: rental ? ordem : null));
        if (rental)
            api.MapGet("/resumo", (WorkshopReceivables service, string? q, Guid? cliente, string? mes, CancellationToken ct) =>
                service.RentalPortfolioAsync(q, cliente, RentalReceivableOrder.Month(mes, WorkshopPayables.Today), ct));
        if (pest)
            api.MapGet("/contratos", (WorkshopReceivables service, CancellationToken ct) => service.PestContractsAsync(ct));
        if (pest || rental)
            api.MapGet("/inadimplencia", async (WorkshopReceivables service, string? q, string? categoria, DateOnly? inicio, DateOnly? fim, int? page,
                CancellationToken ct) => new
            {
                bands = await service.AgingAsync(q, categoria, inicio, fim, ct),
                items = await service.ListAsync(q, WorkshopPayables.Overdue, inicio, fim, page ?? 1, 25, false, ct, byPart: true, category: categoria)
            });
        if (water || rental)
            api.MapGet("/clientes/{id:guid}", (WorkshopReceivables service, Guid id, CancellationToken ct) => service.ClientBalanceAsync(id, ct));
        if (water)
            api.MapPost("/ordem/{id:guid}/previa", (WorkService work, Guid id, OrderReceiptPreviewInput input, CancellationToken ct) =>
                work.PreviewWaterReceiptAsync(id, input.Version, input.Values ?? throw new InvalidData("Informe os dados do recebimento."), ct));
        if (rental)
            api.MapPost("/ordem/{id:guid}/previa", (WorkService work, Guid id, OrderReceiptPreviewInput input, CancellationToken ct) =>
                work.PreviewRentalSettlementAsync(id, input.Version, input.Values ?? throw new InvalidData("Informe os dados do acerto."), ct));
        if (security)
        {
            api.MapGet("/origens", (WorkshopReceivables service, CancellationToken ct) => service.SecuritySourcesAsync(ct));
            api.MapGet("/unidades", (WorkshopReceivables service, CancellationToken ct) => service.SecuritySitesAsync(ct));
            api.MapPost("/previa", (WorkshopReceivables service, ReceivableInput input, CancellationToken ct) => service.PreviewSecurityChargeAsync(null, input, ct));
            api.MapPost("/{id:guid}/previa", (WorkshopReceivables service, Guid id, ReceivableInput input, CancellationToken ct) => service.PreviewSecurityChargeAsync(id, input, ct));
        }
        if (pest || water || security || rental || sst)
            api.MapPost("/{id:guid}/baixas/previa", (WorkshopReceivables service, Guid id, ReceivablePaymentInput input, CancellationToken ct) =>
                service.PreviewPaymentAsync(id, input, ct));
        api.MapGet("/{id:guid}", (WorkshopReceivables service, Guid id, CancellationToken ct) => service.GetAsync(id, ct));
        api.MapPost("", async (WorkshopReceivables service, ReceivableInput input, HttpRequest request, CancellationToken ct) =>
        {
            var id = await service.SaveAsync(null, input, ct);
            return Results.Created($"{request.PathBase}/api/v1/contas-a-receber/{id:D}", new { id });
        });
        api.MapPut("/{id:guid}", async (WorkshopReceivables service, Guid id, ReceivableInput input, CancellationToken ct) =>
        {
            await service.SaveAsync(id, input, ct);
            return Results.NoContent();
        });
        if (!security && !sst)
            api.MapPost("/ordem/{id:guid}", async (WorkshopReceivables service, Guid id, CancellationToken ct) =>
                Results.Ok(new { id = await service.RegisterLegacyOrderAsync(id, ct) }));
        api.MapPost("/{id:guid}/parcelas/previa", (WorkshopReceivables service, Guid id, ReceivableScheduleInput input, CancellationToken ct) =>
            service.PreviewScheduleAsync(id, input, ct));
        api.MapPut("/{id:guid}/parcelas", async (WorkshopReceivables service, Guid id, ReceivableScheduleInput input, CancellationToken ct) =>
        {
            await service.SetScheduleAsync(id, input, ct);
            return Results.NoContent();
        });
        api.MapPost("/{id:guid}/cancelar", async (WorkshopReceivables service, Guid id, AccountChange input, CancellationToken ct) =>
        {
            await service.SetCancelledAsync(id, input.Version, true, input.Reason, ct);
            return Results.NoContent();
        });
        api.MapPost("/{id:guid}/restaurar", async (WorkshopReceivables service, Guid id, AccountChange input, CancellationToken ct) =>
        {
            await service.SetCancelledAsync(id, input.Version, false, null, ct);
            return Results.NoContent();
        });
        api.MapPost("/{id:guid}/baixas", async (WorkshopReceivables service, Guid id, ReceivablePaymentInput input, HttpRequest request, CancellationToken ct) =>
        {
            var result = await service.ReceiveAsync(id, input, ct);
            return result.Repeated ? Results.Ok(result) : Results.Created($"{request.PathBase}/api/v1/contas-a-receber/{id:D}", result);
        });
        api.MapPost("/{id:guid}/baixas/{payment:guid}/estornar", async (WorkshopReceivables service, Guid id, Guid payment, PayableReversalInput input,
            HttpRequest request, CancellationToken ct) =>
        {
            var result = await service.ReverseAsync(id, payment, input, ct);
            return result.Repeated ? Results.Ok(result) : Results.Created($"{request.PathBase}/api/v1/contas-a-receber/{id:D}", result);
        });
        api.MapGet("/{id:guid}/baixas/{payment:guid}/recibo", async (WorkshopReceivables service, Guid id, Guid payment, HttpResponse response, CancellationToken ct) =>
        {
            var receipt = await service.ReceiptAsync(id, payment, ct);
            response.Headers.CacheControl = "no-store";
            response.Headers["X-Tonni-Recibo-Estornado"] = receipt.Reversed ? "true" : "false";
            return Results.File(receipt.Content, "application/pdf", receipt.Name);
        });
    }
}
