using Tonni.Application;

namespace Tonni.Web;

internal static class SecurityReportDeliveryApi
{
    public static void MapSecurityReportDeliveryApi(this WebApplication app)
    {
        var settings = app.MapGroup("/api/v1" + SecurityReportDeliveries.SettingsPath).RequireAuthorization();
        settings.MapGet("", (SecurityReportDeliveries service, CancellationToken ct) => service.SettingsAsync(ct));
        settings.MapPut("", async (SecurityReportDeliveries service, SecurityReportDeliveryPolicy input, CancellationToken ct) =>
        {
            await service.ChangeSettingsAsync(input, ct);
            return Results.NoContent();
        });

        const string route = "/api/v1/ordens/{id:guid}/documentos/{documento:guid}/entregas";
        var deliveries = app.MapGroup(route).RequireAuthorization();
        deliveries.MapGet("", (SecurityReportDeliveries service, Guid id, Guid documento, int? p, CancellationToken ct) =>
            service.PanelAsync(id, documento, p ?? 1, ct));
        deliveries.MapPost("/previa", (SecurityReportDeliveries service, Guid id, Guid documento, SecurityReportDeliveryInput input, CancellationToken ct) =>
            service.PreviewAsync(id, documento, input, ct));
        deliveries.MapPost("", async (SecurityReportDeliveries service, Guid id, Guid documento, SecurityReportDeliveryInput input,
            HttpRequest request, CancellationToken ct) =>
        {
            var delivery = await service.ConfirmAsync(id, documento, input, ct);
            var path = $"{request.PathBase}/api/v1/ordens/{id:D}/documentos/{documento:D}/entregas";
            return input.Channel == SecurityReportDeliveries.Email ? Results.Accepted(path, new { id = delivery }) : Results.Created(path, new { id = delivery });
        });
        deliveries.MapPost("/{entrega:guid}/revogar", async (SecurityReportDeliveries service, Guid id, Guid documento, Guid entrega, CancellationToken ct) =>
        {
            await service.RevokeAsync(id, documento, entrega, ct);
            return Results.NoContent();
        });
    }
}
