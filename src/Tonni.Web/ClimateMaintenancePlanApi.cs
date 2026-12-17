using Tonni.Application;

namespace Tonni.Web;

internal static class ClimateMaintenancePlanApi
{
    private sealed record StatusInput(int Version, bool Active);

    internal static void MapClimateMaintenancePlanApi(this WebApplication app)
    {
        var api = app.MapGroup("/api/v1" + ClimateMaintenancePlans.Path).RequireAuthorization();
        api.MapGet("", (ClimateMaintenancePlans service, string? q, string? situacao, Guid? tipo, Guid? equipamento, int? p,
            int? tamanho, CancellationToken ct) => service.ListAsync(new(q, situacao, tipo, p ?? 1, tamanho ?? 25, equipamento), ct));
        api.MapGet("/{id:guid}", (ClimateMaintenancePlans service, Guid id, int? revisao, CancellationToken ct) =>
            service.GetAsync(id, revisao, ct));
        api.MapGet("/{id:guid}/revisoes", (ClimateMaintenancePlans service, Guid id, CancellationToken ct) => service.HistoryAsync(id, ct));
        api.MapGet("/sugestao/{equipamento:guid}", async (ClimateMaintenancePlans service, Guid equipamento, CancellationToken ct) =>
            await service.SuggestedAsync(equipamento, ct) is { } plan ? Results.Ok(plan) : Results.NoContent());
        api.MapPost("", async (ClimateMaintenancePlans service, ClimateMaintenanceInput input, HttpRequest request, CancellationToken ct) =>
        {
            var id = await service.SaveAsync(null, input, ct);
            return Results.Created($"{request.PathBase}/api/v1{ClimateMaintenancePlans.Path}/{id:D}", new { id });
        });
        api.MapPut("/{id:guid}", async (ClimateMaintenancePlans service, Guid id, ClimateMaintenanceInput input, CancellationToken ct) =>
        {
            await service.SaveAsync(id, input, ct);
            return Results.NoContent();
        });
        api.MapGet("/{id:guid}/aplicacoes", (ClimateMaintenancePlans service, Guid id, Guid? equipamento, CancellationToken ct) =>
            service.AssignmentsAsync(id, equipamento, ct));
        api.MapPost("/{id:guid}/aplicacoes", async (ClimateMaintenancePlans service, Guid id, ClimateMaintenanceApplyInput input, HttpRequest request, CancellationToken ct) =>
        {
            var application = await service.ApplyAsync(id, input, ct);
            return Results.Created($"{request.PathBase}/api/v1{ClimateMaintenancePlans.Path}/{id:D}/aplicacoes", new { id = application });
        });
        var meter = app.MapGroup("/api/v1/equipamentos/{equipamento:guid}/horimetro").RequireAuthorization();
        meter.MapGet("", (ClimateMaintenancePlans service, Guid equipamento, CancellationToken ct) => service.MeterAsync(equipamento, ct));
        meter.MapPost("", async (ClimateMaintenancePlans service, Guid equipamento, ClimateMeterInput input, HttpRequest request, CancellationToken ct) =>
        {
            var reading = await service.ReadMeterAsync(equipamento, input, ct);
            return Results.Created($"{request.PathBase}/api/v1/equipamentos/{equipamento:D}/horimetro", new { id = reading });
        });
        api.MapPost("/{id:guid}/situacao", async (ClimateMaintenancePlans service, Guid id, StatusInput input, CancellationToken ct) =>
        {
            await service.SetActiveAsync(id, input.Version, input.Active, ct);
            return Results.NoContent();
        });
    }
}
