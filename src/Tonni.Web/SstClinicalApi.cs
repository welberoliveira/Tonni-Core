using Tonni.Application;

namespace Tonni.Web;

internal static class SstClinicalApi
{
    public static void MapSstClinicalApi(this WebApplication app)
    {
        var api = app.MapGroup("/api/v1/permissoes-clinicas").RequireAuthorization();
        api.MapGet("", async (SstClinicalAuthorizations service, string? q, string? situacao, int? page, CancellationToken ct) =>
        {
            var entries = await service.ListAsync(q, situacao, page ?? 1, ct);
            return new { rows = entries.Take(SstClinicalAuthorizations.PageSize), hasNext = entries.Count > SstClinicalAuthorizations.PageSize };
        });
        api.MapGet("/{id:guid}", (SstClinicalAuthorizations service, Guid id, CancellationToken ct) => service.ReadAsync(id, ct));
        api.MapPost("/previa", (SstClinicalAuthorizations service, SstClinicalInput input, CancellationToken ct) => service.PreviewAsync(null, input, ct));
        api.MapPost("/{id:guid}/previa", (SstClinicalAuthorizations service, Guid id, SstClinicalInput input, CancellationToken ct) => service.PreviewAsync(id, input, ct));
        api.MapPost("", async (SstClinicalAuthorizations service, SstClinicalConfirmation input, HttpRequest request, CancellationToken ct) =>
        {
            var id = await service.ApproveAsync(null, input, ct);
            return Results.Created($"{request.PathBase}/api/v1/permissoes-clinicas/{id:D}", new { id });
        });
        api.MapPost("/{id:guid}/confirmar", async (SstClinicalAuthorizations service, Guid id, SstClinicalConfirmation input, CancellationToken ct) =>
        {
            await service.ApproveAsync(id, input, ct);
            return Results.NoContent();
        });
        api.MapPost("/{id:guid}/revogar", async (SstClinicalAuthorizations service, Guid id, SstClinicalRevocation input, CancellationToken ct) =>
        {
            await service.RevokeAsync(id, input, ct);
            return Results.NoContent();
        });
    }
}
