using Tonni.Application;

namespace Tonni.Web;

internal static class SolarCommercialApi
{
    private sealed record ChangeInput(int Version, string Action);

    internal static void MapSolarCommercialApi(this WebApplication app)
    {
        var materials = app.MapGroup("/api/v1/marketing").RequireAuthorization();
        materials.MapGet("", (SolarEngineering service, string? q, string? tipo, string? situacao, int? p, CancellationToken ct) =>
            service.ListCommercialAsync(q, tipo, situacao, p ?? 1, ct));
        materials.MapGet("/{id:guid}", (SolarEngineering service, Guid id, CancellationToken ct) => service.ReadCommercialAsync(id, ct));
        materials.MapPost("/previa", (SolarEngineering service, SolarCommercialInput input) =>
        {
            service.Require(manage: true);
            return SolarEngineering.PreviewCommercial(input);
        });
        materials.MapPost("", async (SolarEngineering service, SolarCommercialInput input, HttpRequest request, CancellationToken ct) =>
        {
            var id = await service.SaveCommercialAsync(null, input, ct);
            return Results.Created($"{request.PathBase}/api/v1/marketing/{id:D}", new { id });
        });
        materials.MapPut("/{id:guid}", async (SolarEngineering service, Guid id, SolarCommercialInput input, CancellationToken ct) =>
        {
            await service.SaveCommercialAsync(id, input, ct);
            return Results.NoContent();
        });
        materials.MapPost("/{id:guid}/situacao", async (SolarEngineering service, Guid id, ChangeInput input, CancellationToken ct) =>
        {
            await service.ChangeCommercialAsync(id, input.Version, input.Action, ct);
            return Results.NoContent();
        });
    }
}
