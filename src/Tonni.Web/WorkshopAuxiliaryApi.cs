using Tonni.Application;

namespace Tonni.Web;

internal static class WorkshopAuxiliaryApi
{
    public static void MapWorkshopAuxiliaryApi(this WebApplication app)
    {
        var api = app.MapGroup("/api/v1" + WorkshopAuxiliaries.Path).RequireAuthorization();
        api.MapGet("", (WorkshopAuxiliaries service) => service.Available());
        api.MapGet("/{tipo}", (WorkshopAuxiliaries service, string tipo, string? q, bool? arquivados, int? p, CancellationToken ct) =>
            service.BrowseAsync(tipo, q, arquivados == true, p ?? 1, ct));
        api.MapGet("/{tipo}/{id:guid}", (WorkshopAuxiliaries service, string tipo, Guid id, CancellationToken ct) =>
            service.ReadAsync(tipo, id, ct));
        api.MapPost("/{tipo}", async (WorkshopAuxiliaries service, string tipo, WorkshopAuxiliaryInput input, HttpRequest request, CancellationToken ct) =>
        {
            var id = await service.SaveAsync(tipo, null, input, ct);
            return Results.Created($"{request.PathBase}/api/v1{WorkshopAuxiliaries.Path}/{tipo}/{id:D}", new { id });
        });
        api.MapPut("/{tipo}/{id:guid}", async (WorkshopAuxiliaries service, string tipo, Guid id, WorkshopAuxiliaryInput input, CancellationToken ct) =>
        {
            await service.SaveAsync(tipo, id, input, ct);
            return Results.NoContent();
        });
        api.MapPost("/{tipo}/{id:guid}/situacao", async (WorkshopAuxiliaries service, string tipo, Guid id, AuxiliaryStatus input, CancellationToken ct) =>
        {
            await service.SetActiveAsync(tipo, id, input.Active, input.Version, ct);
            return Results.NoContent();
        });
    }

    private sealed record AuxiliaryStatus(bool Active, int Version);
}
