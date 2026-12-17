using Tonni.Application;

namespace Tonni.Web;

internal static class DocumentTemplatesApi
{
    public static void MapDocumentTemplatesApi(this WebApplication app)
    {
        var api = app.MapGroup("/api/v1").RequireAuthorization();
        var models = api.MapGroup("/modelos");
        models.MapGet("", (DocumentTemplates documents, string? q, bool? arquivados, int? page, int? size, CancellationToken ct) =>
        {
            var count = Math.Clamp(size ?? 25, 1, 100);
            return documents.ListAsync(q, arquivados == true, (Math.Clamp(page ?? 1, 1, 10000) - 1) * count, count, ct);
        });
        models.MapGet("/{id:guid}", (DocumentTemplates documents, Guid id, int? revisao, CancellationToken ct) => documents.GetAsync(id, revisao, ct));
        models.MapPost("", async (DocumentTemplates documents, DocumentInput input, bool? publicar, HttpRequest request, CancellationToken ct) =>
        {
            var id = await documents.SaveAsync(null, input, publicar == true, ct);
            return Results.Created($"{request.PathBase}/api/v1/modelos/{id}", new { id });
        });
        models.MapPut("/{id:guid}", async (DocumentTemplates documents, Guid id, DocumentInput input, bool? publicar, CancellationToken ct) =>
        {
            await documents.SaveAsync(id, input, publicar == true, ct);
            return Results.NoContent();
        });
        models.MapPost("/{id:guid}/situacao", async (DocumentTemplates documents, Guid id, DocumentState input, CancellationToken ct) =>
        {
            await documents.SetActiveAsync(id, input.Active, input.Version, ct);
            return Results.NoContent();
        });
        models.MapPost("/previa", (DocumentTemplates documents, DocumentInput input) =>
            Results.File(documents.PreviewPdf(documents.Preview(input)), "application/pdf", "previa-modelo.pdf"));
        api.MapGet("/ordens/{id:guid}/documento", async (OrderDocuments documents, Guid id, CancellationToken ct) =>
        {
            var result = await documents.CreateAsync(id, ct);
            return Results.File(result.Content, "application/pdf", result.Name);
        });
    }

    internal sealed record DocumentState(bool Active, int Version);
}
