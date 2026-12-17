using Tonni.Application;

namespace Tonni.Web;

internal static class ExtinguisherRoutesApi
{
    private sealed record RouteChange(int Version, string? Reason);
    private sealed record UsePlan(string? Roteiro);

    public static void MapExtinguisherRoutesApi(this WebApplication app)
    {
        var api = app.MapGroup("/api/v1/rota-coleta").RequireAuthorization();
        api.MapGet("/planejamento", (ExtinguisherRoutePlanning planning, DateOnly? data, HttpResponse response, CancellationToken ct) =>
        {
            response.Headers.CacheControl = "no-store";
            return planning.CandidatesAsync(data, ct);
        });
        api.MapPost("/planejamento/previa", (ExtinguisherRoutePlanning planning, ExtinguisherPlanInput input, HttpResponse response, CancellationToken ct) =>
        {
            response.Headers.CacheControl = "no-store";
            return planning.PreviewAsync(input, ct);
        });
        api.MapPost("/planejamento/usar", (ExtinguisherRoutePlanning planning, UsePlan input, HttpResponse response, CancellationToken ct) =>
        {
            response.Headers.CacheControl = "no-store";
            return planning.UseAsync(input.Roteiro, ct);
        });
        api.MapGet("", (ExtinguisherRouting routing, DateOnly? data, string? situacao, string? q, int? pagina, Guid? transportadora, CancellationToken ct) =>
            routing.ListAsync(data, situacao, q, pagina ?? 1, ct, transportadora));
        api.MapGet("/{id:guid}", (ExtinguisherRouting routing, Guid id, CancellationToken ct) => routing.DetailAsync(id, ct));
        api.MapPost("", async (ExtinguisherRouting routing, ExtinguisherRouteInput input, HttpRequest request, CancellationToken ct) =>
        {
            var id = await routing.SaveAsync(null, input, ct);
            return Results.Created($"{request.PathBase}/api/v1/rota-coleta/{id:D}", new { id });
        });
        api.MapPut("/{id:guid}", async (ExtinguisherRouting routing, Guid id, ExtinguisherRouteInput input, CancellationToken ct) =>
        {
            await routing.SaveAsync(id, input, ct);
            return Results.NoContent();
        });
        api.MapPost("/{id:guid}/despachar", async (ExtinguisherRouting routing, Guid id, RouteChange input, CancellationToken ct) =>
        {
            await routing.DispatchAsync(id, input.Version, ct);
            return Results.NoContent();
        });
        api.MapPost("/{id:guid}/concluir", async (ExtinguisherRouting routing, Guid id, RouteChange input, CancellationToken ct) =>
        {
            await routing.CompleteAsync(id, input.Version, ct);
            return Results.NoContent();
        });
        api.MapPost("/{id:guid}/cancelar", async (ExtinguisherRouting routing, Guid id, RouteChange input, CancellationToken ct) =>
        {
            await routing.CancelAsync(id, input.Version, input.Reason, ct);
            return Results.NoContent();
        });
    }
}
