using Tonni.Application;

namespace Tonni.Web;

internal static class SolarConnectionsApi
{
    internal static void MapSolarConnectionsApi(this WebApplication app)
    {
        var connections = app.MapGroup("/api/v1/homologacao").RequireAuthorization();
        connections.MapGet("", (SolarEngineering service, Guid? projeto, string? q, string? situacao, int? p, CancellationToken ct) =>
            service.ListConnectionsAsync(projeto, q, situacao, p ?? 1, ct));
        connections.MapGet("/{id:guid}", (SolarEngineering service, Guid id, CancellationToken ct) => service.ReadConnectionAsync(id, ct));
        connections.MapPost("/previa", (HttpRequest request, SolarEngineering service, CancellationToken ct) => PreviewAsync(request, service, null, null, ct))
            .Accepts<SolarConnectionInput>("application/json", "multipart/form-data");
        connections.MapPost("/{id:guid}/previa", (HttpRequest request, SolarEngineering service, Guid id, string? acao, CancellationToken ct) =>
            PreviewAsync(request, service, id, acao, ct)).Accepts<SolarConnectionInput>("application/json", "multipart/form-data");
        connections.MapPost("", async (HttpRequest request, SolarEngineering service, CancellationToken ct) =>
        {
            var (input, file) = await SolarSalesApi.ReadAsync<SolarConnectionInput>(request, ct);
            var id = await service.SaveConnectionAsync(null, input, file, ct);
            return Results.Created($"{request.PathBase}/api/v1/homologacao/{id:D}", new { id });
        }).Accepts<SolarConnectionInput>("application/json", "multipart/form-data");
        connections.MapPut("/{id:guid}", async (HttpRequest request, SolarEngineering service, Guid id, CancellationToken ct) =>
        {
            var (input, file) = await SolarSalesApi.ReadAsync<SolarConnectionInput>(request, ct);
            await service.SaveConnectionAsync(id, input, file, ct);
            return Results.NoContent();
        }).Accepts<SolarConnectionInput>("application/json", "multipart/form-data");
        connections.MapPost("/{id:guid}/eventos/{acao}", async (HttpRequest request, SolarEngineering service, Guid id, string acao, CancellationToken ct) =>
        {
            var (input, file) = await SolarSalesApi.ReadAsync<SolarConnectionInput>(request, ct);
            var evt = await service.MoveConnectionAsync(id, input, acao, file, ct);
            return Results.Ok(new { id = evt });
        }).Accepts<SolarConnectionInput>("application/json", "multipart/form-data");
        connections.MapGet("/{id:guid}/comprovante/{evento:guid?}", async (HttpResponse response, SolarEngineering service, Guid id, Guid? evento, CancellationToken ct) =>
        {
            var proof = await service.ConnectionFileAsync(id, evento, ct);
            response.Headers.CacheControl = "private, no-store";
            return Results.File(proof.Content, proof.Media, proof.Name);
        });
    }

    private static async Task<SolarConnectionPreview> PreviewAsync(HttpRequest request, SolarEngineering service, Guid? id, string? action, CancellationToken ct)
    {
        var (input, file) = await SolarSalesApi.ReadAsync<SolarConnectionInput>(request, ct);
        return await service.PreviewConnectionAsync(id, input, action, file, ct);
    }
}
