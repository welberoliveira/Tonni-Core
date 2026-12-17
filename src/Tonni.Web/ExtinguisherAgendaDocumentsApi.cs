using Tonni.Application;

namespace Tonni.Web;

internal static class ExtinguisherAgendaDocumentsApi
{
    internal static void MapExtinguisherAgendaDocumentsApi(this WebApplication app)
    {
        var documents = app.MapGroup("/api/v1/agenda/{id:guid}" + ExtinguisherAgendaDocuments.Suffix).RequireAuthorization();
        documents.MapGet("", (ExtinguisherAgendaDocuments service, Guid id, CancellationToken ct) => service.ReadAsync(id, ct));
        documents.MapGet("/pdf", async (ExtinguisherAgendaDocuments service, Guid id, CancellationToken ct) =>
        {
            var pdf = await service.PdfAsync(id, ct);
            return Results.File(pdf.Content, "application/pdf", pdf.Name);
        });
        documents.MapPost("/email", async (ExtinguisherAgendaDocuments service, Guid id, ExtinguisherAgendaContactInput input,
            HttpRequest request, CancellationToken ct) =>
        {
            var dispatch = await service.QueueEmailAsync(id, input, ct);
            return Results.Accepted($"{request.PathBase}/api/v1/agenda/{id:D}/documento", new { id = dispatch });
        });
        documents.MapPost("/whatsapp", (ExtinguisherAgendaDocuments service, Guid id, ExtinguisherAgendaContactInput input,
            CancellationToken ct) => service.WhatsAppAsync(id, input, ct));
    }
}
