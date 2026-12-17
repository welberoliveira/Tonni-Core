using Tonni.Application;

namespace Tonni.Web;

internal static class RentalAmendmentsApi
{
    private sealed record VersionInput(int Version);
    private sealed record ArchiveInput(int Version, bool Archived);

    internal static void MapRentalAmendmentsApi(this WebApplication app)
    {
        var group = app.MapGroup("/api/v1/prorrogacoes").RequireAuthorization();
        group.MapGet("", (RentalAmendments service, Guid? contrato, string? q, string? situacao, int? p, CancellationToken ct) =>
            service.ListAsync(contrato, q, situacao, p ?? 1, ct));
        group.MapGet("/contratos", (RentalAmendments service, CancellationToken ct) => service.EligibleAsync(null, ct));
        group.MapGet("/{id:guid}", (RentalAmendments service, Guid id, CancellationToken ct) => service.ReadAsync(id, ct));
        group.MapPost("/previa", (RentalAmendments service, RentalAmendmentInput input, CancellationToken ct) => service.PreviewDraftAsync(input, ct));
        group.MapGet("/{id:guid}/previa", (RentalAmendments service, Guid id, CancellationToken ct) => service.PreviewSavedAsync(id, ct));
        group.MapPost("", async (RentalAmendments service, RentalAmendmentInput input, HttpRequest request, CancellationToken ct) =>
        {
            var id = await service.SaveAsync(null, input, ct);
            return Results.Created($"{request.PathBase}/api/v1/prorrogacoes/{id:D}", new { id });
        });
        group.MapPut("/{id:guid}", async (RentalAmendments service, Guid id, RentalAmendmentInput input, CancellationToken ct) =>
        {
            await service.SaveAsync(id, input, ct);
            return Results.NoContent();
        });
        group.MapPost("/{id:guid}/confirmacao", async (RentalAmendments service, Guid id, VersionInput input, CancellationToken ct) =>
        {
            await service.ApplyAsync(id, input.Version, ct);
            return Results.NoContent();
        });
        group.MapPut("/{id:guid}/arquivamento", async (RentalAmendments service, Guid id, ArchiveInput input, CancellationToken ct) =>
        {
            await service.SetArchivedAsync(id, input.Version, input.Archived, ct);
            return Results.NoContent();
        });
    }
}
