using Tonni.Application;

namespace Tonni.Web;

internal static class ClimateSiteMaintenanceApi
{
    internal static void MapClimateSiteMaintenanceApi(this WebApplication app)
    {
        var portfolio = app.MapGroup("/api/v1" + ClimateSiteMaintenance.PortfolioPath).RequireAuthorization();
        portfolio.MapGet("", (ClimateSiteMaintenance service, string? q, string? situacao, int? pagina, CancellationToken ct) =>
            service.PortfolioAsync(q, situacao, pagina ?? 1, ct));
        portfolio.MapGet("/locais", (ClimateSiteMaintenance service, string? q, int? pagina, CancellationToken ct) =>
            service.IssuancePlacesAsync(q, pagina ?? 1, ct));

        var routes = app.MapGroup("/api/v1/locais/{place:guid}" + ClimateSiteMaintenance.Suffix).RequireAuthorization();
        routes.MapGet("", (ClimateSiteMaintenance service, Guid place, int? pagina, CancellationToken ct) =>
            service.ReadAsync(place, pagina ?? 1, ct));
        routes.MapPost("/previa", (ClimateSiteMaintenance service, Guid place, ClimateSiteMaintenanceInput document, CancellationToken ct) =>
            service.PreviewAsync(place, document, ct));
        routes.MapPost("/emissoes", async (ClimateSiteMaintenance service, Guid place, ClimateSiteMaintenanceConfirmation input,
            HttpRequest request, CancellationToken ct) =>
        {
            var id = await service.IssueAsync(place, input, ct);
            return Results.Created($"{request.PathBase}/api/v1/locais/{place:D}{ClimateSiteMaintenance.Suffix}/emissoes/{id:D}/pdf", new { id });
        });
        routes.MapPost("/emissoes/{id:guid}/revogar", async (ClimateSiteMaintenance service, Guid place, Guid id,
            ClimateSiteMaintenanceRevocation input, CancellationToken ct) =>
        {
            await service.RevokeAsync(place, id, input.Reason, ct);
            return Results.NoContent();
        });
        routes.MapGet("/emissoes/{id:guid}/pdf", async (ClimateSiteMaintenance service, Guid place, Guid id, CancellationToken ct) =>
        {
            var file = await service.DownloadAsync(place, id, ct);
            return Results.File(file.Content, "application/pdf", file.Name);
        });
    }
}
