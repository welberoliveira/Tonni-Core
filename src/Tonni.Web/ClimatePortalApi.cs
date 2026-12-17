using Tonni.Application;

namespace Tonni.Web;

internal static class ClimatePortalApi
{
    private sealed record VersionInput(int Version);

    internal static void MapClimatePortalApi(this WebApplication app)
    {
        var api = app.MapGroup("/api/v1/portal-cliente").RequireAuthorization();
        api.MapGet("", (ClimatePortal service, string? q, string? situacao, Guid? cliente, Guid? local, int? page, CancellationToken ct) =>
            service.ListAsync(q, situacao, cliente, local, page ?? 1, ct));
        api.MapGet("/{id:guid}", (ClimatePortal service, Guid id, CancellationToken ct) => service.ReadAsync(id, ct));
        api.MapGet("/locais", (ClimatePortal service, Guid cliente, CancellationToken ct) => service.PlacesAsync(cliente, ct));
        api.MapGet("/documentos", (ClimatePortal service, Guid cliente, Guid local, string? q, CancellationToken ct) =>
            service.DocumentsAsync(cliente, local, q, null, null, ct));
        api.MapPost("/previa", (ClimatePortal service, ClimatePortalInput input, CancellationToken ct) => service.PreviewAsync(null, input, ct));
        api.MapPost("", async (ClimatePortal service, ClimatePortalInput input, HttpRequest request, CancellationToken ct) =>
        {
            var result = (await service.SaveAsync(null, input, ct))!;
            return Results.Created($"{request.PathBase}/api/v1/portal-cliente/{result.Id:D}", new
            { result.Id, Address = $"{request.PathBase}{ClimatePortal.PublicPath}#acesso={result.Secret}" });
        });
        api.MapPut("/{id:guid}", async (ClimatePortal service, Guid id, ClimatePortalInput input, CancellationToken ct) =>
        {
            await service.SaveAsync(id, input, ct);
            return Results.NoContent();
        });
        api.MapPost("/{id:guid}/renovar", async (ClimatePortal service, Guid id, VersionInput input, HttpRequest request, CancellationToken ct) =>
        {
            var result = await service.RotateAsync(id, input.Version, ct);
            return new { result.Id, Address = $"{request.PathBase}{ClimatePortal.PublicPath}#acesso={result.Secret}" };
        });
        api.MapPost("/{id:guid}/revogar", async (ClimatePortal service, Guid id, VersionInput input, CancellationToken ct) =>
        {
            await service.RevokeAsync(id, input.Version, ct);
            return Results.NoContent();
        });
    }
}
