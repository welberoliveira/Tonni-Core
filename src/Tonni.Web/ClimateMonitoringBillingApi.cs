using Tonni.Application;

namespace Tonni.Web;

internal static class ClimateMonitoringBillingApi
{
    private sealed record VersionInput(int Version);

    internal static void MapClimateMonitoringBillingApi(this WebApplication app)
    {
        var routes = app.MapGroup("/api/v1" + ClimateMonitoringBilling.Path).RequireAuthorization();
        routes.MapGet("", (ClimateMonitoringBilling service, string? q, int? pagina, CancellationToken ct) =>
            service.ListAsync(q, pagina ?? 1, ct));
        routes.MapGet("/opcoes", (ClimateMonitoringBilling service, Guid? cliente, Guid? atual, CancellationToken ct) =>
            service.OptionsAsync(cliente, atual, ct));
        routes.MapGet("/{id:guid}", (ClimateMonitoringBilling service, Guid id, CancellationToken ct) => service.DetailAsync(id, ct));
        routes.MapPost("", async (ClimateMonitoringBilling service, ClimateMonitoringBillingInput input, HttpRequest request, CancellationToken ct) =>
        {
            var id = await service.SaveAsync(null, input, ct);
            return Results.Created($"{request.PathBase}/api/v1{ClimateMonitoringBilling.Path}/{id:D}", new { id });
        });
        routes.MapPut("/{id:guid}", async (ClimateMonitoringBilling service, Guid id, ClimateMonitoringBillingInput input, CancellationToken ct) =>
        {
            await service.SaveAsync(id, input, ct);
            return Results.NoContent();
        });
        routes.MapPost("/{id:guid}/encerrar", async (ClimateMonitoringBilling service, Guid id, VersionInput input, CancellationToken ct) =>
        {
            await service.CloseAsync(id, input.Version, ct);
            return Results.NoContent();
        });
    }
}
