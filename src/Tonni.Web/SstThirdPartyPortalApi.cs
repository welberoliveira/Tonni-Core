using System.Text.Json;
using Tonni.Application;

namespace Tonni.Web;

internal static class SstThirdPartyPortalApi
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    internal static void MapSstThirdPartyPortalApi(this WebApplication app)
    {
        var api = app.MapGroup("/api/v1" + SstThirdPartyAccess.Path).RequireAuthorization();
        api.MapGet("", (SstThirdPartyPortal portal, CancellationToken ct) => portal.CompanyAsync(ct));
        api.MapGet("/opcoes", (SstThirdPartyPortal portal, CancellationToken ct) => portal.OptionsAsync(ct));
        api.MapGet("/trabalhadores", (SstThirdPartyPortal portal, string? q, int? p, CancellationToken ct) => portal.WorkersAsync(q, p ?? 1, ct));
        api.MapGet("/trabalhadores/{id:guid}", (SstThirdPartyPortal portal, Guid id, CancellationToken ct) => portal.WorkerAsync(id, ct));
        api.MapPost("/trabalhadores", async (SstThirdPartyPortal portal, SstPortalWorkerInput input, HttpRequest request, CancellationToken ct) =>
        {
            var id = await portal.SaveWorkerAsync(null, input, ct);
            return Results.Created($"{request.PathBase}/api/v1{SstThirdPartyAccess.Path}/trabalhadores/{id:D}", new { id });
        });
        api.MapPut("/trabalhadores/{id:guid}", async (SstThirdPartyPortal portal, Guid id, SstPortalWorkerInput input, CancellationToken ct) =>
        {
            await portal.SaveWorkerAsync(id, input, ct);
            return Results.NoContent();
        });
        api.MapGet("/documentos", (SstThirdPartyPortal portal, Guid? trabalhador, int? p, CancellationToken ct) =>
            portal.DocumentsAsync(trabalhador, p ?? 1, ct));
        api.MapGet("/documentos/{id:guid}", (SstThirdPartyPortal portal, Guid id, CancellationToken ct) => portal.DocumentAsync(id, ct));
        api.MapPost("/documentos", async (SstThirdPartyPortal portal, HttpRequest request, CancellationToken ct) =>
        {
            var id = await SaveAsync(portal, request, null, ct);
            return Results.Created($"{request.PathBase}/api/v1{SstThirdPartyAccess.Path}/documentos/{id:D}", new { id });
        });
        api.MapPut("/documentos/{id:guid}", async (SstThirdPartyPortal portal, HttpRequest request, Guid id, CancellationToken ct) =>
        {
            await SaveAsync(portal, request, id, ct);
            return Results.NoContent();
        });
        api.MapGet("/documentos/{id:guid}/revisoes/{revision:int}/arquivo", async (SstThirdPartyPortal portal, Guid id, int revision,
            bool? previa, HttpResponse response, CancellationToken ct) =>
        {
            var file = await portal.FileAsync(id, revision, previa == true, ct);
            return previa == true ? Results.File(file.Bytes, SstArchiveApi.PreviewType(response, file))
                : Results.File(file.Bytes, file.MediaType, file.Name);
        });
    }

    private static async Task<Guid> SaveAsync(SstThirdPartyPortal portal, HttpRequest request, Guid? id, CancellationToken ct)
    {
        if (!request.HasFormContentType) throw new InvalidData("Envie os dados em um formulário com o anexo.");
        var form = await request.ReadFormAsync(ct);
        if (form["dados"].Count != 1 || form["dados"][0] is not { Length: > 0 and <= 4096 } json || form.Files.Count > 1)
            throw new InvalidData("Confira os dados e o arquivo.");
        SstPortalDocumentInput input;
        try { input = JsonSerializer.Deserialize<SstPortalDocumentInput>(json, Json) ?? throw new JsonException(); }
        catch (JsonException) { throw new InvalidData("Confira os dados do documento."); }
        var file = form.Files.GetFile("arquivo");
        if (file is null && form.Files.Count > 0) throw new InvalidData("Use o campo arquivo.");
        await using var stream = file?.OpenReadStream();
        return await portal.SaveDocumentAsync(id, input, file is not null && stream is not null ? new Upload(file.FileName, stream, file.Length) : null, ct);
    }
}
