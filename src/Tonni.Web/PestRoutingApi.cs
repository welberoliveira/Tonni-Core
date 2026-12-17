using Tonni.Application;

namespace Tonni.Web;

internal static class PestRoutingApi
{
    public static void MapPestRoutingApi(this WebApplication app)
    {
        var resources = app.MapGroup("/api/v1/veiculos").RequireAuthorization();
        resources.MapGet("", (PestRouting service, string? q, string? tipo, bool? arquivados, bool? disponiveis, int? page,
            CancellationToken ct) => service.ResourceListAsync(q, tipo, arquivados == true, disponiveis == true, page ?? 1, ct));
        resources.MapGet("/{id:guid}", (PestRouting service, Guid id, CancellationToken ct) => service.ResourceAsync(id, ct));
        resources.MapPost("", async (PestRouting service, PestResourceInput input, HttpRequest request, CancellationToken ct) =>
        {
            var id = await service.SaveResourceAsync(null, input, ct);
            return Results.Created($"{request.PathBase}/api/v1/veiculos/{id:D}", new { id });
        });
        resources.MapPut("/{id:guid}", async (PestRouting service, Guid id, PestResourceInput input, CancellationToken ct) =>
        {
            await service.SaveResourceAsync(id, input, ct);
            return Results.NoContent();
        });
        resources.MapPost("/{id:guid}/situacao", async (PestRouting service, Guid id, PestActivation input, CancellationToken ct) =>
        {
            await service.SetResourceActiveAsync(id, input, ct);
            return Results.NoContent();
        });

        var routes = app.MapGroup("/api/v1/rotas").RequireAuthorization();
        routes.MapGet("", (PestRouting service, DateOnly? data, Guid? equipe, string? situacao, string? q, int? page, CancellationToken ct) =>
            service.RouteListAsync(data, equipe, situacao, q, page ?? 1, ct));
        routes.MapGet("/{id:guid}", (PestRouting service, Guid id, CancellationToken ct) => service.RouteAsync(id, ct));
        routes.MapGet("/visitas", (PestRouting service, DateOnly data, Guid? roteiro, CancellationToken ct) => service.VisitsForDayAsync(data, roteiro, ct));
        routes.MapPost("/previa", (PestRouting service, Guid? roteiro, PestRouteInput input, CancellationToken ct) => service.PreviewAsync(roteiro, input, ct));
        routes.MapPost("", async (PestRouting service, PestRouteInput input, HttpRequest request, CancellationToken ct) =>
        {
            var id = await service.SaveRouteAsync(null, input, ct);
            return Results.Created($"{request.PathBase}/api/v1/rotas/{id:D}", new { id });
        });
        routes.MapPut("/{id:guid}", async (PestRouting service, Guid id, PestRouteInput input, CancellationToken ct) =>
        {
            await service.SaveRouteAsync(id, input, ct);
            return Results.NoContent();
        });
        routes.MapPost("/{id:guid}/cancelar", async (PestRouting service, Guid id, PestRouteChange input, CancellationToken ct) =>
        {
            await service.ChangeRouteAsync(id, true, input, ct);
            return Results.NoContent();
        });
        routes.MapPost("/{id:guid}/concluir", async (PestRouting service, Guid id, PestRouteChange input, CancellationToken ct) =>
        {
            await service.ChangeRouteAsync(id, false, input, ct);
            return Results.NoContent();
        });
    }
}
