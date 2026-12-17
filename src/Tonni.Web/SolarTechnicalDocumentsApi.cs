using Tonni.Application;

namespace Tonni.Web;

internal static class SolarTechnicalDocumentsApi
{
    private sealed record ChangeInput(int Version, string? Action);

    internal static void MapSolarTechnicalDocumentsApi(this WebApplication app)
    {
        var defaults = app.MapGroup("/api/v1" + SolarEngineering.HandoverTermSettingsPath).RequireAuthorization();
        defaults.MapGet("", (SolarEngineering service, CancellationToken ct) => service.HandoverTermSettingsAsync(ct));
        defaults.MapGet("/modelos", (SolarEngineering service, CancellationToken ct) => service.HandoverTermTemplatesAsync(ct));
        defaults.MapPut("", async (SolarEngineering service, SolarHandoverTermDefaults input, CancellationToken ct) =>
        {
            await service.SaveHandoverTermSettingsAsync(input, ct);
            return Results.NoContent();
        });

        var documents = app.MapGroup("/api/v1/documentos-tecnicos").RequireAuthorization();
        documents.MapGet("", (SolarEngineering service, Guid? projeto, string? q, string? tipo, string? situacao, int? p, CancellationToken ct) =>
            service.ListTechnicalDocumentsAsync(projeto, q, tipo, situacao, p ?? 1, ct));
        documents.MapGet("/{id:guid}", (SolarEngineering service, Guid id, CancellationToken ct) => service.ReadTechnicalDocumentAsync(id, ct));
        documents.MapPost("/previa", (HttpRequest request, SolarEngineering service, CancellationToken ct) => PreviewAsync(request, service, null, ct))
            .Accepts<SolarTechnicalInput>("application/json", "multipart/form-data");
        documents.MapPost("/{id:guid}/previa", (HttpRequest request, SolarEngineering service, Guid id, CancellationToken ct) => PreviewAsync(request, service, id, ct))
            .Accepts<SolarTechnicalInput>("application/json", "multipart/form-data");
        documents.MapPost("", async (HttpRequest request, SolarEngineering service, CancellationToken ct) =>
        {
            var (input, attachment) = await SolarSalesApi.ReadAsync<SolarTechnicalInput>(request, ct);
            var id = await service.SaveTechnicalDocumentAsync(null, input, attachment, ct);
            return Results.Created($"{request.PathBase}/api/v1/documentos-tecnicos/{id:D}", new { id });
        }).Accepts<SolarTechnicalInput>("application/json", "multipart/form-data");
        documents.MapPut("/{id:guid}", async (HttpRequest request, SolarEngineering service, Guid id, CancellationToken ct) =>
        {
            var (input, attachment) = await SolarSalesApi.ReadAsync<SolarTechnicalInput>(request, ct);
            await service.SaveTechnicalDocumentAsync(id, input, attachment, ct);
            return Results.NoContent();
        }).Accepts<SolarTechnicalInput>("application/json", "multipart/form-data");
        documents.MapPost("/{id:guid}/situacao", async (SolarEngineering service, Guid id, ChangeInput input, CancellationToken ct) =>
        {
            await service.ChangeTechnicalDocumentAsync(id, input.Version, input.Action, ct);
            return Results.NoContent();
        });
        documents.MapPost("/{id:guid}/procuracao/assinar", async (SolarEngineering service, Guid id, SolarMandateConfirmation input, CancellationToken ct) =>
        {
            await service.SignMandateAsync(id, input, ct);
            return Results.NoContent();
        });
        documents.MapGet("/{id:guid}/procuracao/comprovante", async (HttpResponse response, SolarEngineering service, Guid id, CancellationToken ct) =>
        {
            var file = await service.MandateReceiptAsync(id, ct);
            response.Headers.CacheControl = "private, no-store";
            response.Headers.XContentTypeOptions = "nosniff";
            return Results.File(file.Content, file.Media, file.Name);
        });
        documents.MapGet("/{id:guid}/arquivo", async (HttpResponse response, SolarEngineering service, Guid id, bool? visualizar, CancellationToken ct) =>
        {
            var inline = visualizar == true;
            var file = await service.TechnicalDocumentFileAsync(id, inline, ct);
            response.Headers.CacheControl = "private, no-store";
            response.Headers.XContentTypeOptions = "nosniff";
            if (inline) response.Headers.ContentSecurityPolicy = "sandbox";
            return Results.File(file.Content, file.Media, inline ? null : file.Name);
        });
    }

    private static async Task<SolarTechnicalPreview> PreviewAsync(HttpRequest request, SolarEngineering service, Guid? id, CancellationToken ct)
    {
        var (input, attachment) = await SolarSalesApi.ReadAsync<SolarTechnicalInput>(request, ct);
        return await service.PreviewTechnicalDocumentAsync(id, input, attachment, ct);
    }
}
