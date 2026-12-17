using Tonni.Application;

namespace Tonni.Web;

internal static class WorkshopCertificateApi
{
    private sealed record VersionInput(int Version);

    internal static void MapWorkshopCertificateApi(this WebApplication app)
    {
        var api = app.MapGroup("/api/v1/certificados-cliente").RequireAuthorization();
        api.MapGet("", (WorkshopCertificateLinks links, string? q, string? situacao, int? page, CancellationToken ct) =>
            links.ListAsync(q, situacao, page ?? 1, ct));
        api.MapGet("/emissoes", (WorkshopCertificateLinks links, CancellationToken ct) => links.ChoicesAsync(null, ct));
        api.MapGet("/{id:guid}", (WorkshopCertificateLinks links, Guid id, CancellationToken ct) => links.ReadAsync(id, ct));
        api.MapPost("", async (WorkshopCertificateLinks links, WorkshopCertificateInput input, HttpRequest request, CancellationToken ct) =>
        {
            var id = await links.SaveAsync(null, input, ct);
            return Results.Created($"{request.PathBase}/api/v1/certificados-cliente/{id:D}", new { id });
        });
        api.MapPut("/{id:guid}", async (WorkshopCertificateLinks links, Guid id, WorkshopCertificateInput input, CancellationToken ct) =>
        {
            await links.SaveAsync(id, input, ct);
            return Results.NoContent();
        });
        api.MapPost("/{id:guid}/endereco", async (WorkshopCertificateLinks links, ProductSession session, Guid id, CancellationToken ct) =>
            new { Address = Address(session, await links.AddressCodeAsync(id, ct)) });
        api.MapPost("/{id:guid}/revogar", async (WorkshopCertificateLinks links, Guid id, VersionInput input, CancellationToken ct) =>
        {
            await links.SetRevokedAsync(id, input.Version, ct);
            return Results.NoContent();
        });
        api.MapPost("/{id:guid}/novo-codigo", async (WorkshopCertificateLinks links, Guid id, VersionInput input, CancellationToken ct) =>
        {
            await links.RotateAsync(id, input.Version, ct);
            return Results.NoContent();
        });
        api.MapGet("/{id:guid}/envios", (WorkshopCertificateLinks links, Guid id, CancellationToken ct) => links.DeliveriesAsync(id, ct));
        api.MapPost("/{id:guid}/envios", async (WorkshopCertificateLinks links, Guid id, WorkshopCertificateDeliveryInput input, HttpRequest request, CancellationToken ct) =>
        {
            var delivery = await links.QueueDeliveryAsync(id, input, ct);
            return Results.Accepted($"{request.PathBase}/api/v1/certificados-cliente/{id:D}/envios", new { id = delivery });
        });
    }

    internal static string Address(ProductSession session, string key) =>
        WorkshopCertificateLinks.PublicAddress(session.PublicOrigin!, session.Product, key);
}
