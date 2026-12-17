using Tonni.Application;

namespace Tonni.Web;

internal static class StageDocumentsApi
{
    private sealed record Change(Guid? Revision, int Version);

    public static void MapStageDocumentsApi(this WebApplication app)
    {
        var api = app.MapGroup("/api/v1").RequireAuthorization();
        api.MapGet("/configuracao/emissao", (StageDocuments documents, CancellationToken ct) => documents.SettingsAsync(ct));
        api.MapPut("/configuracao/emissao/{kind}", async (StageDocuments documents, string kind, Change change, CancellationToken ct) =>
        {
            await documents.ConfigureAsync(kind, change.Revision, change.Version, ct);
            return Results.NoContent();
        });
        var orders = api.MapGroup("/ordens/{id:guid}/documentos");
        orders.MapGet("", (StageDocuments documents, Guid id, string? etapa, CancellationToken ct) => documents.ReadAsync(id, etapa, ct));
        orders.MapPost("", async (StageDocuments documents, Guid id, StageDocumentInput input, HttpContext http, CancellationToken ct) =>
        {
            var result = await documents.IssueAsync(id, input, ct);
            return result.Repeated ? Results.Ok(result) : Results.Created($"{http.Request.PathBase}/api/v1/ordens/{id:D}/documentos/{result.Id:D}/pdf", result);
        });
        orders.MapGet("/previa", async (StageDocuments documents, Guid id, string kind, Guid source, HttpContext http, CancellationToken ct) =>
        {
            var content = await documents.PreviewAsync(id, new(kind, source), ct);
            http.Response.Headers.ContentDisposition = "inline";
            http.Response.Headers.XContentTypeOptions = "nosniff";
            return Results.File(content, "application/pdf");
        });
        orders.MapGet("/{document:guid}/pdf", async (StageDocuments documents, Guid id, Guid document, HttpContext http, CancellationToken ct) =>
        {
            var result = await documents.DownloadAsync(id, document, ct);
            http.Response.Headers.XContentTypeOptions = "nosniff";
            return Results.File(result.Content, "application/pdf", result.Name);
        });
    }
}
