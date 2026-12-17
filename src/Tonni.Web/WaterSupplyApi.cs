using Tonni.Application;

namespace Tonni.Web;

internal static class WaterSupplyApi
{
    public sealed record PublishSupply(int Version);
    public sealed record CloseSupply(int Version, string? Reason);
    public sealed record IssueSupplyCharge(DateOnly Period);

    public static void MapWaterSupplyApi(this WebApplication app)
    {
        var contracts = app.MapGroup("/api/v1/contratos").RequireAuthorization();
        contracts.MapGet("", (WaterSupplyContracts service, string? q, Guid? cliente, string? situacao, int? p, CancellationToken ct) =>
            service.ListAsync(q, cliente, situacao, p ?? 1, ct));
        contracts.MapGet("/{id:guid}", (WaterSupplyContracts service, Guid id, CancellationToken ct) => service.GetAsync(id, ct));
        contracts.MapGet("/{id:guid}/orcamentos", (WaterSupplyContracts service, Guid id, int? p, CancellationToken ct) =>
            service.QuotesAsync(id, p ?? 1, ct));
        contracts.MapPost("/{id:guid}/orcamentos", async (WaterSupplyContracts service, Guid id, WaterSupplyQuoteInput input,
            HttpRequest request, CancellationToken ct) =>
        {
            var quote = await service.IssueQuoteAsync(id, input, ct);
            return Results.Created($"{request.PathBase}/api/v1/contratos/{id:D}/orcamentos/{quote:D}/documento", new { id = quote });
        });
        contracts.MapGet("/{id:guid}/orcamentos/{quote:guid}/documento", async (WaterSupplyContracts service, Guid id, Guid quote,
            HttpResponse response, CancellationToken ct) =>
        {
            var file = await service.QuoteDocumentAsync(id, quote, ct);
            response.Headers.CacheControl = "no-store";
            return Results.File(file.Content, "application/pdf", file.Name);
        });
        contracts.MapGet("/{id:guid}/pedidos", (WaterSupplyContracts service, Guid id, int? p, CancellationToken ct) => service.OrdersAsync(id, p ?? 1, ct));
        contracts.MapGet("/{id:guid}/cobrancas", (WaterSupplyBilling billing, Guid id, int? p, CancellationToken ct) => billing.GetAsync(id, p ?? 1, ct));
        contracts.MapPost("/{id:guid}/cobrancas/configuracao", async (WaterSupplyBilling billing, Guid id, WaterSupplyBillingInput input, CancellationToken ct) =>
        {
            await billing.ConfigureAsync(id, input, ct);
            return Results.NoContent();
        });
        contracts.MapPost("/{id:guid}/cobrancas", async (WaterSupplyBilling billing, Guid id, IssueSupplyCharge input, CancellationToken ct) =>
            Results.Ok(new { id = await billing.IssueAsync(id, input.Period, ct) }));
        contracts.MapPost("/previa", (WaterSupplyContracts service, WaterSupplyInput input, CancellationToken ct) => service.PreviewAsync(input, ct));
        contracts.MapPost("", async (WaterSupplyContracts service, WaterSupplyInput input, HttpRequest request, CancellationToken ct) =>
        {
            var id = await service.SaveAsync(null, input, ct);
            return Results.Created($"{request.PathBase}/api/v1/contratos/{id:D}", new { id });
        });
        contracts.MapPut("/{id:guid}", async (WaterSupplyContracts service, Guid id, WaterSupplyInput input, CancellationToken ct) =>
        {
            await service.SaveAsync(id, input, ct);
            return Results.NoContent();
        });
        contracts.MapPost("/{id:guid}/ativar", async (WaterSupplyContracts service, Guid id, PublishSupply input, CancellationToken ct) =>
        {
            await service.PublishAsync(id, input.Version, ct);
            return Results.NoContent();
        });
        contracts.MapPost("/{id:guid}/encerrar", async (WaterSupplyContracts service, Guid id, CloseSupply input, CancellationToken ct) =>
        {
            await service.CloseAsync(id, input.Version, input.Reason, ct);
            return Results.NoContent();
        });
        contracts.MapGet("/{id:guid}/documento", async (WaterSupplyContracts service, Guid id, HttpResponse response, CancellationToken ct) =>
        {
            var file = await service.DocumentAsync(id, ct);
            response.Headers.CacheControl = "no-store";
            return Results.File(file.Content, "application/pdf", file.Name);
        });
    }
}
