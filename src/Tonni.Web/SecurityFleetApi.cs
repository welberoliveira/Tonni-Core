using Tonni.Application;

namespace Tonni.Web;

internal static class SecurityFleetApi
{
    private sealed record VehicleState(bool Active, int Version);

    public static void MapSecurityFleetApi(this WebApplication app)
    {
        var api = app.MapGroup("/api/v1").RequireAuthorization();
        var fleet = api.MapGroup(SecurityFleet.Path);
        fleet.MapGet("", (SecurityFleet service, string? q, bool? arquivados, int? p, CancellationToken ct) =>
            service.DirectoryAsync(q, arquivados == true, p ?? 1, ct));
        fleet.MapGet("/configuracao", (SecurityFleet service, CancellationToken ct) => service.StateAsync(ct));
        fleet.MapPut("/configuracao", async (SecurityFleet service, SecurityFleetConfiguration input, CancellationToken ct) =>
        {
            await service.SetEnabledAsync(input, ct);
            return Results.NoContent();
        });
        fleet.MapGet("/{id:guid}", (SecurityFleet service, Guid id, DateOnly? inicio, DateOnly? fim, int? p, CancellationToken ct) =>
            service.HistoryAsync(id, inicio, fim, p ?? 1, ct));
        fleet.MapPost("/veiculos", async (SecurityFleet service, SecurityFleetVehicleInput input, HttpRequest request, CancellationToken ct) =>
        {
            var id = await service.SaveVehicleAsync(null, input, ct);
            return Results.Created($"{request.PathBase}/api/v1/frota/{id:D}", new { id });
        });
        fleet.MapPut("/veiculos/{id:guid}", async (SecurityFleet service, Guid id, SecurityFleetVehicleInput input, CancellationToken ct) =>
        {
            await service.SaveVehicleAsync(id, input, ct);
            return Results.NoContent();
        });
        fleet.MapPost("/veiculos/{id:guid}/situacao", async (SecurityFleet service, Guid id, VehicleState input, CancellationToken ct) =>
        {
            await service.SetActiveAsync(id, input.Active, input.Version, ct);
            return Results.NoContent();
        });
        fleet.MapGet("/usos/opcoes", (SecurityFleet service, Guid? ordem, CancellationToken ct) => service.UseChoicesAsync(ordem, ct));
        fleet.MapGet("/usos/{id:guid}", (SecurityFleet service, Guid id, CancellationToken ct) => service.UseAsync(id, ct));
        fleet.MapPost("/usos", async (SecurityFleet service, SecurityFleetUseInput input, HttpRequest request, CancellationToken ct) =>
        {
            var id = await service.SaveUseAsync(null, input, ct);
            return Results.Created($"{request.PathBase}/api/v1/frota/usos/{id:D}", new { id });
        });
        fleet.MapPut("/usos/{id:guid}", async (SecurityFleet service, Guid id, SecurityFleetUseInput input, CancellationToken ct) =>
        {
            await service.SaveUseAsync(id, input, ct);
            return Results.NoContent();
        });
        fleet.MapPost("/usos/{id:guid}/encerrar", async (SecurityFleet service, Guid id, SecurityFleetUseClose input, CancellationToken ct) =>
        {
            await service.CloseUseAsync(id, input, ct);
            return Results.NoContent();
        });
        fleet.MapPost("/usos/{id:guid}/cancelar", async (SecurityFleet service, Guid id, SecurityFleetVoid input, CancellationToken ct) =>
        {
            await service.CancelUseAsync(id, input, ct);
            return Results.NoContent();
        });
        fleet.MapGet("/registros/{id:guid}", (SecurityFleet service, Guid id, CancellationToken ct) => service.ServiceAsync(id, ct));
        fleet.MapPost("/registros", async (SecurityFleet service, SecurityFleetServiceInput input, HttpRequest request, CancellationToken ct) =>
        {
            var id = await service.SaveServiceAsync(null, input, ct);
            return Results.Created($"{request.PathBase}/api/v1/frota/registros/{id:D}", new { id });
        });
        fleet.MapPut("/registros/{id:guid}", async (SecurityFleet service, Guid id, SecurityFleetServiceInput input, CancellationToken ct) =>
        {
            await service.SaveServiceAsync(id, input, ct);
            return Results.NoContent();
        });
        fleet.MapPost("/registros/{id:guid}/concluir-revisao", async (SecurityFleet service, Guid id, SecurityFleetReviewClose input, CancellationToken ct) =>
        {
            await service.CompleteReviewAsync(id, input, ct);
            return Results.NoContent();
        });
        fleet.MapPost("/registros/{id:guid}/cancelar", async (SecurityFleet service, Guid id, SecurityFleetVoid input, CancellationToken ct) =>
        {
            await service.CancelServiceAsync(id, input, ct);
            return Results.NoContent();
        });
        api.MapGet("/ordens/{id:guid}/deslocamentos-frota", (SecurityFleet service, Guid id, CancellationToken ct) => service.OrderAsync(id, ct));
    }
}
