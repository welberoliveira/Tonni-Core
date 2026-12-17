using Tonni.Application;

namespace Tonni.Web;

internal static class SstTechnicalReportsApi
{
    private sealed record StatusInput(int Version, bool Active);

    public static void MapSstTechnicalReportsApi(this WebApplication app)
    {
        var api = app.MapGroup("/api/v1/laudos").RequireAuthorization();
        api.MapGet("", (SstTechnicalReports service, string? q, string? tipo, Guid? empregador, string? situacao, int? p,
            CancellationToken ct) => service.ListAsync(new(q, tipo, empregador, situacao), p ?? 1, ct));
        api.MapGet("/{id:guid}", (SstTechnicalReports service, Guid id, CancellationToken ct) => service.DetailAsync(id, ct));
        api.MapPost("", async (SstTechnicalReports service, HttpRequest request, CancellationToken ct) =>
        {
            var id = await SaveAsync(service, request, null, ct);
            return Results.Created($"{request.PathBase}/api/v1/laudos/{id:D}", new { id });
        }).Accepts<SstTechnicalInput>("application/json", "multipart/form-data");
        api.MapPut("/{id:guid}", async (SstTechnicalReports service, Guid id, HttpRequest request, CancellationToken ct) =>
        {
            await SaveAsync(service, request, id, ct);
            return Results.NoContent();
        }).Accepts<SstTechnicalInput>("application/json", "multipart/form-data");
        api.MapGet("/{id:guid}/previa", (SstTechnicalReports service, Guid id, CancellationToken ct) => service.PreviewAsync(id, ct));
        api.MapPost("/{id:guid}/publicar", async (SstTechnicalReports service, Guid id, SstTechnicalPublish input, CancellationToken ct) =>
            Results.Ok(new { revisao = await service.PublishAsync(id, input, ct) }));
        api.MapGet("/{id:guid}/arquivo", async (SstTechnicalReports service, Guid id, int? revisao, bool? word, CancellationToken ct) =>
        {
            var file = await service.ExportAsync(id, revisao, word == true, ct);
            return Results.File(file.Content, file.MediaType, file.Name);
        });
        api.MapPost("/{id:guid}/situacao", async (SstTechnicalReports service, Guid id, StatusInput input, CancellationToken ct) =>
        {
            await service.SetActiveAsync(id, input.Version, input.Active, ct);
            return Results.NoContent();
        });
    }

    private static Task<Guid> SaveAsync(SstTechnicalReports service, HttpRequest request, Guid? id, CancellationToken ct)
    {
        service.Require();
        return SstDocumentUpload.SaveAsync<SstTechnicalInput>(request, "do laudo", true, (input, cover, token) => service.SaveAsync(id, input, cover, token), ct);
    }
}
