using Tonni.Application;

namespace Tonni.Web;

internal static class WaterDeliveryApi
{
    private sealed record SeparationInput(int Version, int Quantity, string? Separator);
    private sealed record DispatchInput(int Version, string? Confirmation = null, string? Reason = null);
    private sealed record OptimizeInput(WaterRouteInput? Data, double Latitude, double Longitude);

    public static void MapWaterDeliveryApi(this WebApplication app)
    {
        var separation = app.MapGroup("/api/v1/separacao").RequireAuthorization();
        separation.MapGet("", (WorkService work, string? situacao, string? q, int? p, CancellationToken ct) =>
            work.WaterSeparationQueueAsync(situacao, q, p ?? 1, ct));
        separation.MapPost("/{id:guid}/previa", (WorkService work, Guid id, SeparationInput input, CancellationToken ct) =>
            work.PreviewWaterSeparationAsync(id, input.Version, input.Quantity, input.Separator, ct));
        var routes = app.MapGroup("/api/v1/rotas").RequireAuthorization();
        routes.MapGet("", (WaterDeliveryRouting plan, DateOnly? data, string? situacao, string? q, int? p, CancellationToken ct) =>
            plan.ListAsync(data, situacao, q, p ?? 1, ct));
        routes.MapGet("/{id:guid}", (WaterDeliveryRouting plan, Guid id, CancellationToken ct) => plan.DetailAsync(id, ct));
        routes.MapGet("/pedidos", (WaterDeliveryRouting plan, Guid? rota, CancellationToken ct) => plan.ChoicesAsync(rota, ct));
        routes.MapGet("/tentativas/{parada:guid}", (WaterDeliveryRouting plan, Guid parada, CancellationToken ct) => plan.RetryChoiceAsync(parada, ct));
        routes.MapPost("/previa", (WaterDeliveryRouting plan, WaterRouteInput input, CancellationToken ct) => plan.PreviewAsync(null, input, ct));
        routes.MapPost("/{id:guid}/previa", (WaterDeliveryRouting plan, Guid id, WaterRouteInput input, CancellationToken ct) => plan.PreviewAsync(id, input, ct));
        routes.MapPost("/otimizar", (WaterDeliveryRouting plan, Guid? rota, OptimizeInput input, CancellationToken ct) =>
            plan.OptimizeAsync(rota, input.Data ?? throw new InvalidData("Informe os dados da rota."), input.Latitude, input.Longitude, ct));
        routes.MapPost("", async (WaterDeliveryRouting plan, WaterRouteInput input, HttpRequest request, CancellationToken ct) =>
        {
            var id = await plan.SaveAsync(null, input, ct);
            return Results.Created($"{request.PathBase}/api/v1/rotas/{id:D}", new { id });
        });
        routes.MapPut("/{id:guid}", async (WaterDeliveryRouting plan, Guid id, WaterRouteInput input, CancellationToken ct) =>
        {
            await plan.SaveAsync(id, input, ct);
            return Results.NoContent();
        });
        routes.MapPost("/{id:guid}/previa-despacho", (WaterDeliveryRouting plan, Guid id, DispatchInput input, CancellationToken ct) =>
            plan.PreviewDispatchAsync(id, input.Version, ct));
        routes.MapPost("/{id:guid}/despachar", async (WaterDeliveryRouting plan, Guid id, DispatchInput input, CancellationToken ct) =>
        {
            await plan.DispatchAsync(id, input.Version, input.Confirmation, ct);
            return Results.NoContent();
        });
        routes.MapPost("/{id:guid}/cancelar", async (WaterDeliveryRouting plan, Guid id, DispatchInput input, CancellationToken ct) =>
        {
            await plan.CancelAsync(id, input.Version, input.Reason, ct);
            return Results.NoContent();
        });
        routes.MapPost("/{id:guid}/paradas/{parada:guid}/nao-entregue", async (WaterDeliveryRouting plan, Guid id, Guid parada,
            WaterDeliveryFailureInput input, CancellationToken ct) =>
        {
            await plan.RegisterFailureAsync(id, parada, input, ct);
            return Results.NoContent();
        });
        routes.MapPost("/{id:guid}/concluir", async (WaterDeliveryRouting plan, Guid id, DispatchInput input, CancellationToken ct) =>
        {
            await plan.CompleteAsync(id, input.Version, ct);
            return Results.NoContent();
        });
    }
}
