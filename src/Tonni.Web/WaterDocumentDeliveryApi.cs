using Tonni.Application;

namespace Tonni.Web;

internal static class WaterDocumentDeliveryApi
{
    public static void MapWaterDocumentDeliveryApi(this WebApplication app)
    {
        app.MapGet("/api/v1/ordens/agenda", (WaterOrderAgenda agenda, HttpRequest request, int? p, bool? arquivados, CancellationToken ct) =>
            agenda.ReadAsync(WaterAgendaLinks.Filter(request, arquivados ?? false, p ?? 1), ct)).RequireAuthorization();
        app.MapGet("/api/v1/ordens/{id:guid}/ficha-os", async (WaterOrderAgenda agenda, HttpContext context, Guid id, CancellationToken ct) =>
        {
            var document = await agenda.DocumentAsync(id, ct);
            context.Response.Headers.CacheControl = "private, no-store";
            return Results.File(document.Content, "application/pdf", document.Name);
        }).RequireAuthorization();
        var api = app.MapGroup("/api/v1" + WaterDocumentDeliveries.Path + "/{tipo}/{id:guid}").RequireAuthorization();
        api.MapGet("", (WaterDocumentDeliveries documents, string tipo, Guid id, int? p, CancellationToken ct) => documents.PanelAsync(tipo, id, ct, p ?? 1));
        api.MapPost("", async (WaterDocumentDeliveries documents, string tipo, Guid id, WaterDocumentDeliveryInput input,
            HttpRequest request, CancellationToken ct) =>
            Results.Accepted($"{request.PathBase}/api/v1{WaterDocumentDeliveries.Path}/{tipo}/{id:D}",
                new { id = await documents.QueueAsync(tipo, id, input, ct) }));
        api.MapPost("/{envio:guid}/revogar", async (WaterDocumentDeliveries documents, string tipo, Guid id, Guid envio, CancellationToken ct) =>
        {
            await documents.RevokeAsync(tipo, id, envio, ct);
            return Results.NoContent();
        });
    }
}
