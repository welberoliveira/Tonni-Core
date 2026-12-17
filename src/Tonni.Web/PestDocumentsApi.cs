using Tonni.Application;

namespace Tonni.Web;

internal static class PestDocumentsApi
{
    private sealed record RegisterInput(int Version);

    public static void MapPestDocumentsApi(this WebApplication app)
    {
        var api = app.MapGroup("/api/v1/laudos").RequireAuthorization();
        api.MapGet("", (PestDocuments service, string? q, string? tipo, string? situacao, string? origem, Guid? ordem, DateOnly? inicio,
            DateOnly? fim, int? page, CancellationToken ct) => service.ListAsync(new(q, tipo, situacao, origem, ordem, inicio, fim), page ?? 1, ct));
        api.MapGet("/{id:guid}", (PestDocuments service, Guid id, CancellationToken ct) => service.DetailAsync(id, ct));
        api.MapGet("/origens/{ordem:guid}", (PestDocuments service, Guid ordem, CancellationToken ct) => service.SourceAsync(ordem, ct));
        api.MapPost("", async (PestDocuments service, PestDocumentInput input, HttpRequest request, CancellationToken ct) =>
        {
            var id = await service.SaveAsync(null, input, ct);
            return Results.Created($"{request.PathBase}/api/v1/laudos/{id:D}", new { id });
        });
        api.MapPut("/{id:guid}", async (PestDocuments service, Guid id, PestDocumentInput input, CancellationToken ct) =>
        {
            await service.SaveAsync(id, input, ct);
            return Results.NoContent();
        });
        api.MapPost("/{id:guid}/registrar", async (PestDocuments service, Guid id, RegisterInput input, CancellationToken ct) =>
            Results.Ok(new { id = await service.RegisterAsync(id, input.Version, ct) }));
        api.MapPost("/{id:guid}/situacao", async (PestDocuments service, Guid id, PestActivation input, CancellationToken ct) =>
        {
            await service.SetActiveAsync(id, input, ct);
            return Results.NoContent();
        });
        api.MapGet("/{id:guid}/previa", async (PestDocuments service, Guid id, HttpResponse response, CancellationToken ct) =>
        {
            var file = await service.PreviewAsync(id, ct);
            response.Headers.ContentDisposition = "inline";
            response.Headers.ContentSecurityPolicy = "sandbox";
            response.Headers.XContentTypeOptions = "nosniff";
            return Results.File(file.Bytes, file.Media);
        });
        api.MapGet("/{id:guid}/arquivos/{file:guid?}", async (PestDocuments service, Guid id, Guid? file, HttpResponse response, CancellationToken ct) =>
        {
            var download = await service.DownloadAsync(id, file, ct);
            response.Headers.XContentTypeOptions = "nosniff";
            return Results.File(download.Bytes, download.Media, download.Name);
        });
        api.MapPost("/{id:guid}/arquivos", async (PestDocuments service, Guid id, int version, Guid operation, HttpRequest request, CancellationToken ct) =>
        {
            service.Require(true);
            if (!request.HasFormContentType) throw new InvalidData("Envie um único arquivo.");
            var form = await request.ReadFormAsync(ct);
            if (form.Files.Count != 1) throw new InvalidData("Envie um único arquivo.");
            var file = form.Files[0];
            await using var stream = file.OpenReadStream();
            var saved = await service.AttachAsync(id, version, operation, new(file.FileName, stream, file.Length), ct);
            return Results.Created($"{request.PathBase}/api/v1/laudos/{id:D}/arquivos/{saved:D}", new { id = saved });
        });
    }
}
