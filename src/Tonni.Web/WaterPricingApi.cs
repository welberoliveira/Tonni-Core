using Tonni.Application;

namespace Tonni.Web;

public sealed record WaterRatePreviewInput(WaterPriceInput? Rate, string? Mode, int Quantity);
public sealed record WaterPriceActivation(bool Active, int Version);
public sealed record WaterOrderPreviewInput(int Version, Dictionary<string, string?>? Values);

internal static class WaterPricingApi
{
    public static void MapWaterPricingApi(this WebApplication app)
    {
        var api = app.MapGroup("/api/v1/precos").RequireAuthorization();
        api.MapGet("", (WaterPricing pricing, string? q, Guid? produto, string? situacao, int? p, CancellationToken ct) =>
            pricing.ListAsync(q, produto, situacao, p ?? 1, ct));
        api.MapGet("/{id:guid}", (WaterPricing pricing, Guid id, CancellationToken ct) => pricing.DetailAsync(id, ct));
        api.MapPost("", async (WaterPricing pricing, WaterPriceInput input, HttpRequest request, CancellationToken ct) =>
        {
            var id = await pricing.SaveAsync(null, input, ct);
            return Results.Created($"{request.PathBase}/api/v1/precos/{id:D}", new { id });
        });
        api.MapPut("/{id:guid}", async (WaterPricing pricing, Guid id, WaterPriceInput input, CancellationToken ct) =>
        {
            await pricing.SaveAsync(id, input, ct);
            return Results.NoContent();
        });
        api.MapPost("/{id:guid}/situacao", async (WaterPricing pricing, Guid id, WaterPriceActivation input, CancellationToken ct) =>
        {
            await pricing.SetActiveAsync(id, input.Active, input.Version, ct);
            return Results.NoContent();
        });
        api.MapPost("/previa", (WaterPricing pricing, WaterRatePreviewInput input, CancellationToken ct) =>
            pricing.PreviewAsync(null, input.Rate ?? throw new InvalidData("Informe a tabela de preços."), input.Mode, input.Quantity, ct));
        api.MapPost("/{id:guid}/previa", (WaterPricing pricing, Guid id, WaterRatePreviewInput input, CancellationToken ct) =>
            pricing.PreviewAsync(id, input.Rate ?? throw new InvalidData("Informe a tabela de preços."), input.Mode, input.Quantity, ct));
        api.MapGet("/pedido/{ordem:guid}", (WorkService work, Guid ordem, CancellationToken ct) => work.WaterOrderContextAsync(ordem, ct));
        api.MapPost("/pedido/{ordem:guid}/previa", (WorkService work, Guid ordem, WaterOrderPreviewInput input, CancellationToken ct) =>
            work.PreviewWaterOrderAsync(ordem, input.Version, input.Values, ct));
    }
}
