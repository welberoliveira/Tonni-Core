using Tonni.Application;

namespace Tonni.Web;

internal static class RentalAvailabilityApi
{
    private sealed record StateInput(int Version, string Action, string? Result);

    internal static void MapRentalAvailabilityApi(this WebApplication app)
    {
        app.MapGet("/api/v1/disponibilidade", (RentalAvailability service, Guid? filial, string? equipamento, DateOnly? inicio,
            DateOnly? fim, int? quantidade, int? p, CancellationToken ct) => service.ReadAsync(new(filial, equipamento, inicio, fim, quantidade ?? 1, p ?? 1), ct))
            .RequireAuthorization();
        var maintenance = app.MapGroup("/api/v1/manutencao").RequireAuthorization();
        maintenance.MapGet("", (RentalMaintenanceService service, Guid? equipamento, string? q, string? situacao, int? p, Guid? vistoria,
            DateOnly? inicio, DateOnly? fim, CancellationToken ct) => service.ListAsync(new(equipamento, q, situacao, p ?? 1, vistoria, inicio, fim), ct));
        maintenance.MapGet("/resumo", (RentalMaintenanceService service, Guid? equipamento, string? q, string? situacao, int? p, Guid? vistoria,
            DateOnly? inicio, DateOnly? fim, CancellationToken ct) => service.DirectoryAsync(new(equipamento, q, situacao, p ?? 1, vistoria, inicio, fim), ct));
        maintenance.MapGet("/{id:guid}", (RentalMaintenanceService service, Guid id, CancellationToken ct) => service.ReadAsync(id, ct));
        maintenance.MapGet("/{id:guid}/previa-liberacao", (RentalMaintenanceService service, Guid id, CancellationToken ct) => service.PreviewReleaseAsync(id, ct));
        maintenance.MapPost("", async (RentalMaintenanceService service, RentalMaintenanceInput input, HttpRequest request, CancellationToken ct) =>
        {
            var id = await service.SaveAsync(null, input, ct);
            return Results.Created($"{request.PathBase}/api/v1/manutencao/{id:D}", new { id });
        });
        maintenance.MapPut("/{id:guid}", async (RentalMaintenanceService service, Guid id, RentalMaintenanceInput input, CancellationToken ct) =>
        {
            await service.SaveAsync(id, input, ct);
            return Results.NoContent();
        });
        maintenance.MapPost("/{id:guid}/situacao", async (RentalMaintenanceService service, Guid id, StateInput input, CancellationToken ct) =>
        {
            await service.ChangeAsync(id, input.Version, input.Action, input.Result, ct);
            return Results.NoContent();
        });
    }
}
