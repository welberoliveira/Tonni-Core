using Tonni.Application;

namespace Tonni.Web;

internal static class WorkshopCarrierApi
{
    public static void MapWorkshopCarrierApi(this WebApplication app)
    {
        var api = app.MapGroup("/api/v1" + WorkshopCarriers.Path).RequireAuthorization();
        api.MapGet("", (WorkshopCarriers service, string? q, string? situacao, int? p, CancellationToken ct) =>
            service.BrowseAsync(q, situacao, p ?? 1, ct));
        api.MapGet("/{id:guid}", (WorkshopCarriers service, Guid id, CancellationToken ct) => service.GetAsync(id, ct));
        api.MapPost("", async (WorkshopCarriers service, WorkshopCarrierInput input, HttpRequest request, CancellationToken ct) =>
        {
            var id = await service.SaveAsync(null, input, ct);
            return Results.Created($"{request.PathBase}{WorkshopCarriers.Path}/{id:D}", new { id });
        });
        api.MapPut("/{id:guid}", async (WorkshopCarriers service, Guid id, WorkshopCarrierInput input, CancellationToken ct) =>
        {
            await service.SaveAsync(id, input, ct);
            return Results.NoContent();
        });
        api.MapPost("/{id:guid}/situacao", async (WorkshopCarriers service, Guid id, CarrierStatus input, CancellationToken ct) =>
        {
            await service.SetActiveAsync(id, input.Version, input.Active, ct);
            return Results.NoContent();
        });
    }

    private sealed record CarrierStatus(int Version, bool Active);
}
